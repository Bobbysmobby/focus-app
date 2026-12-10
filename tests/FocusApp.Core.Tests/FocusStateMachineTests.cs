using FocusApp.Core.Policy;
using FocusApp.Core.State;

namespace FocusApp.Core.Tests;

public class FocusStateMachineTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 1, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Initial_state_is_grayscale_and_its_text_has_no_host()
    {
        var machine = NewMachine();

        Assert.Equal(DesiredColor.Grayscale, machine.State.Color);
        Assert.Equal(DecisionReason.FailSafeInitial, machine.State.Reason);
        machine.OnForeground(Window("chrome", @"C:\Chrome\chrome.exe"), new PolicyDocument(), Start);
        machine.OnChromeLocation(ChromeLocation.Known("secret.example"), new PolicyDocument(), Start);
        Assert.Equal("secret.example", machine.State.Host);
        Assert.DoesNotContain("secret", machine.State.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Switching_to_a_colour_app_applies_once_and_a_second_window_does_not()
    {
        var policy = PolicyWith(app: ("notepad.exe", AppCategory.FullColor));
        var machine = NewMachine();

        var first = machine.OnForeground(Window("notepad", @"C:\Windows\notepad.exe"), policy, Start);
        var second = machine.OnForeground(Window("notepad", @"C:\Windows\notepad.exe", "Notepad"), policy, Start.AddSeconds(1));

        Assert.True(first.ColorChanged);
        Assert.Equal(DesiredColor.FullColor, machine.State.Color);
        Assert.False(second.ColorChanged);
        Assert.False(second.StateChanged);
    }

    [Fact]
    public void Transient_windows_keep_the_previous_app()
    {
        var policy = PolicyWith(app: ("notepad.exe", AppCategory.FullColor));
        var machine = NewMachine();
        machine.OnForeground(Window("notepad", @"C:\Windows\notepad.exe"), policy, Start);

        var step = machine.OnForeground(new ForegroundSnapshot
        {
            ProcessName = "StartMenuExperienceHost",
            WindowClass = "Windows.UI.Core.CoreWindow",
        }, policy, Start.AddSeconds(1));

        Assert.False(step.StateChanged);
        Assert.Equal("notepad", machine.State.ProcessName);
        Assert.Equal(DesiredColor.FullColor, machine.State.Color);
    }

    [Fact]
    public void Own_windows_are_ignored()
    {
        var machine = NewMachine();
        var step = machine.OnForeground(new ForegroundSnapshot
        {
            ProcessName = "Focus",
            IsOwnProcess = true,
        }, new PolicyDocument(), Start);

        Assert.False(step.StateChanged);
        Assert.Equal(DecisionReason.FailSafeInitial, machine.State.Reason);
    }

    [Fact]
    public void Chord_starts_a_reveal_and_a_second_press_does_not_extend_it()
    {
        var machine = NewMachine(TimeSpan.FromSeconds(15));
        var policy = new PolicyDocument();
        machine.OnForeground(Window("code"), policy, Start);

        var started = machine.OnRevealChord(policy, Start);
        var ends = machine.State.RevealEndsAt;
        var again = machine.OnRevealChord(policy, Start.AddSeconds(5));
        var early = machine.OnTime(policy, Start.AddSeconds(14.9));

        Assert.True(started.ColorChanged);
        Assert.Equal(Start.AddSeconds(15), ends);
        Assert.False(again.StateChanged);
        Assert.Equal(ends, machine.State.RevealEndsAt);
        Assert.True(machine.State.RevealActive);
        Assert.False(early.StateChanged);
    }

    [Fact]
    public void Reveal_can_be_used_again_as_soon_as_it_ends()
    {
        var machine = NewMachine();
        var policy = new PolicyDocument();
        machine.OnForeground(Window("code"), policy, Start);
        machine.OnRevealChord(policy, Start);

        var ended = machine.OnTime(policy, Start.AddSeconds(15));
        var restarted = machine.OnRevealChord(policy, Start.AddSeconds(15));

        Assert.True(ended.ColorChanged);
        Assert.Equal(DesiredColor.Grayscale, ended.State.Color);
        Assert.False(ended.State.RevealActive);
        Assert.True(restarted.ColorChanged);
        Assert.True(machine.State.RevealActive);
        Assert.Equal(Start.AddSeconds(30), machine.State.RevealEndsAt);
    }

    [Fact]
    public void Ending_a_reveal_returns_to_the_app_that_is_in_front_now()
    {
        var policy = PolicyWith(app: ("notepad.exe", AppCategory.FullColor));
        var machine = NewMachine();
        machine.OnForeground(Window("code"), policy, Start);
        machine.OnRevealChord(policy, Start);
        machine.OnForeground(Window("notepad", @"C:\Windows\notepad.exe"), policy, Start.AddSeconds(4));

        Assert.Equal(DesiredColor.FullColor, machine.State.Color);
        Assert.Equal(DecisionReason.RevealActive, machine.State.Reason);

        var ended = machine.OnTime(policy, Start.AddSeconds(15));

        Assert.False(ended.ColorChanged);
        Assert.Equal(DecisionReason.AppFullColor, machine.State.Reason);
        Assert.Equal("notepad", machine.State.ProcessName);
    }

    [Fact]
    public void Chrome_stays_gray_until_a_host_is_known_and_keeps_it_when_the_same_window_returns()
    {
        var policy = PolicyWith(site: ("docs.google.com", AppCategory.FullColor));
        var machine = NewMachine();
        var chrome = Window("chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe");

        var arrived = machine.OnForeground(chrome, policy, Start);
        Assert.Equal(DecisionReason.BrowserUrlUnreadable, machine.State.Reason);
        Assert.True(arrived.StateChanged);
        Assert.False(arrived.ColorChanged);

        var known = machine.OnChromeLocation(ChromeLocation.Known("docs.google.com"), policy, Start.AddMilliseconds(200));
        Assert.True(known.ColorChanged);
        Assert.Equal(DesiredColor.FullColor, machine.State.Color);
        Assert.Equal("docs.google.com", machine.State.Host);

        machine.OnForeground(Window("notepad"), policy, Start.AddSeconds(1));
        Assert.Null(machine.State.Host);

        machine.OnForeground(chrome, policy, Start.AddSeconds(2));
        Assert.Null(machine.State.Host);
        Assert.Equal(DecisionReason.BrowserUrlUnreadable, machine.State.Reason);
    }

    [Fact]
    public void Returning_to_the_same_chrome_process_does_not_drop_the_host()
    {
        var policy = PolicyWith(site: ("docs.google.com", AppCategory.FullColor));
        var machine = NewMachine();
        var chrome = Window("chrome", @"C:\Chrome\chrome.exe");
        machine.OnForeground(chrome, policy, Start);
        machine.OnChromeLocation(ChromeLocation.Known("docs.google.com"), policy, Start);

        var back = machine.OnForeground(chrome, policy, Start.AddSeconds(2));

        Assert.False(back.ColorChanged);
        Assert.Equal("docs.google.com", machine.State.Host);
        Assert.Equal(DecisionReason.BrowserSiteFullColor, machine.State.Reason);
    }

    [Fact]
    public void Editing_the_address_bar_does_not_change_colour()
    {
        var policy = PolicyWith(site: ("docs.google.com", AppCategory.FullColor));
        var machine = NewMachine();
        machine.OnForeground(Window("chrome", @"C:\Chrome\chrome.exe"), policy, Start);
        machine.OnChromeLocation(ChromeLocation.Known("docs.google.com"), policy, Start);

        var editing = machine.OnChromeLocation(ChromeLocation.Editing(), policy, Start.AddSeconds(1));

        Assert.False(editing.StateChanged);
        Assert.Equal(DesiredColor.FullColor, machine.State.Color);
        Assert.Equal("docs.google.com", machine.State.Host);
    }

    [Fact]
    public void An_unreadable_address_drops_back_to_gray_unless_a_reveal_is_running()
    {
        var machine = NewMachine();
        var policy = new PolicyDocument();
        machine.OnForeground(Window("chrome", @"C:\Chrome\chrome.exe"), policy, Start);
        machine.OnChromeLocation(ChromeLocation.Known("docs.google.com"), policy, Start);
        machine.OnRevealChord(policy, Start.AddSeconds(1));

        var during = machine.OnChromeLocation(ChromeLocation.Unreadable(), policy, Start.AddSeconds(2));
        Assert.Equal(DecisionReason.RevealActive, during.State.Reason);
        Assert.Equal(DesiredColor.FullColor, machine.State.Color);
        Assert.Null(machine.State.Host);

        machine.OnTime(policy, Start.AddSeconds(16));
        Assert.Equal(DecisionReason.BrowserUrlUnreadable, machine.State.Reason);
        Assert.Equal(DesiredColor.Grayscale, machine.State.Color);
    }

    [Fact]
    public void A_stale_chrome_event_does_not_affect_another_app()
    {
        var machine = NewMachine();
        var policy = PolicyWith(site: ("docs.google.com", AppCategory.FullColor));
        machine.OnForeground(Window("notepad"), policy, Start);

        var stale = machine.OnChromeLocation(ChromeLocation.Known("docs.google.com"), policy, Start.AddSeconds(1));

        Assert.False(stale.StateChanged);
        Assert.Equal(DecisionReason.DefaultGrayscale, machine.State.Reason);
        Assert.Null(machine.State.Host);
    }

    [Fact]
    public void Policy_changes_recompute_without_waiting_for_a_new_window()
    {
        var machine = NewMachine();
        var policy = new PolicyDocument();
        machine.OnForeground(Window("notepad", @"C:\Windows\notepad.exe"), policy, Start);
        PolicyEdits.TryAddApp(policy, "notepad.exe", AppCategory.FullColor, out _);

        var step = machine.OnPolicyChanged(policy, Start.AddSeconds(1));

        Assert.True(step.ColorChanged);
        Assert.Equal(DecisionReason.AppFullColor, machine.State.Reason);
    }

    [Fact]
    public void One_hour_flag_keeps_colour_after_the_reveal_ends()
    {
        var machine = NewMachine();
        var policy = new PolicyDocument();
        machine.OnForeground(Window("code"), policy, Start);
        machine.OnRevealChord(policy, Start);
        machine.OneHourColourActive = true;

        var ended = machine.OnTime(policy, Start.AddSeconds(15));

        Assert.False(ended.ColorChanged);
        Assert.Equal(DecisionReason.OneHourColourActive, machine.State.Reason);
        Assert.False(machine.State.RevealActive);
    }

    [Fact]
    public void Custom_duration_is_honoured()
    {
        var machine = NewMachine(TimeSpan.FromSeconds(8));
        var policy = new PolicyDocument();
        machine.OnRevealChord(policy, Start);

        Assert.Equal(Start.AddSeconds(8), machine.State.RevealEndsAt);
        Assert.Throws<ArgumentOutOfRangeException>(() => NewMachine(TimeSpan.Zero));
    }

    private static FocusStateMachine NewMachine(TimeSpan? duration = null) =>
        new(new PolicyEngine(), duration ?? TimeSpan.FromSeconds(15));

    private static ForegroundSnapshot Window(string name, string? path = null, string? cls = null) => new()
    {
        ProcessName = name,
        ProcessPath = path,
        WindowClass = cls ?? "Notepad",
    };

    private static PolicyDocument PolicyWith(
        (string Key, AppCategory Category)? app = null,
        (string Domain, AppCategory Category)? site = null)
    {
        var policy = new PolicyDocument();
        if (app is { } appRule)
        {
            PolicyEdits.TryAddApp(policy, appRule.Key, appRule.Category, out _);
        }

        if (site is { } siteRule)
        {
            PolicyEdits.TryAddSite(policy, siteRule.Domain, siteRule.Category, out _);
        }

        return policy;
    }
}
