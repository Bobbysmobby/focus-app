using System.Text.Json;
using FocusApp.Core.Policy;
using FocusApp.Core.Unlock;

namespace FocusApp.Core.Tests;

public class UnlockTests
{
    [Fact]
    public void A_forward_clock_does_not_finish_the_wait()
    {
        var clock = new UnlockClock();
        clock.Observe(1_000, 1_700_000_000);
        clock.Observe(1_100, 1_700_000_000 + UnlockClock.WaitSeconds);

        Assert.Equal(100, clock.MonotonicElapsed);
        Assert.Equal(100, clock.TrustedNetworkSeconds);
        Assert.False(clock.IsDue(UnlockClock.WaitSeconds));
    }

    [Fact]
    public void The_wait_finishes_only_when_both_clocks_agree()
    {
        var clock = new UnlockClock();
        var mono = 0L;
        var network = 1_700_000_000L;
        clock.Observe(mono, network);
        for (var step = 0; step < 24; step++)
        {
            mono += 3600;
            network += 3600;
            clock.Observe(mono, network);
        }

        Assert.True(clock.IsDue(UnlockClock.WaitSeconds));
        Assert.Equal(0, clock.RemainingSeconds(UnlockClock.WaitSeconds));
    }

    [Fact]
    public void Monotonic_time_alone_does_not_finish_the_wait()
    {
        var clock = new UnlockClock();
        clock.Observe(0, 1_700_000_000);
        clock.Observe(UnlockClock.WaitSeconds, 1_700_000_000 + 60);

        Assert.Equal(60, clock.TrustedNetworkSeconds);
        Assert.False(clock.IsDue(UnlockClock.WaitSeconds));
        Assert.True(clock.NeedsTimeCheck);
    }

    [Fact]
    public void A_reboot_does_not_count_the_time_the_pc_was_off()
    {
        var clock = new UnlockClock();
        clock.Observe(10, 1_700_000_000);
        clock.Observe(5_000, 1_700_005_000);
        clock.Observe(20, 1_700_005_000 + UnlockClock.WaitSeconds);

        Assert.Equal(4_990, clock.MonotonicElapsed);
        Assert.Equal(4_990, clock.TrustedNetworkSeconds);
        Assert.False(clock.IsDue(UnlockClock.WaitSeconds));
    }

    [Fact]
    public void Turning_the_clock_back_does_not_speed_the_wait()
    {
        var clock = new UnlockClock();
        clock.Observe(0, 1_700_000_000);
        clock.Observe(500, 1_700_000_500);
        var trusted = clock.TrustedNetworkSeconds;
        clock.Observe(1_000, 1_700_000_100);

        Assert.Equal(trusted, clock.TrustedNetworkSeconds);
        Assert.Equal(1_000, clock.MonotonicElapsed);
    }

    [Fact]
    public void Blocking_is_instant_and_allowing_colour_waits()
    {
        var current = new PolicyDocument();
        var proposed = PolicyDocument.Normalize(current);
        proposed.Apps.Add(new AppRule { Key = "exe:notes.exe", Category = AppCategory.Blocked, DisplayName = "Notes" });
        proposed.Apps.Add(new AppRule { Key = "exe:game.exe", Category = AppCategory.FullColor, DisplayName = "Game" });
        proposed.UseFamilyDns = false;
        proposed.GrayscaleEnabled = false;

        var enforced = Loosening.WithTightening(current, proposed);
        var waiting = Loosening.Find(enforced, proposed);

        Assert.Contains(enforced.Apps, app => app.Key == "exe:notes.exe" && app.Category == AppCategory.Blocked);
        Assert.DoesNotContain(enforced.Apps, app => app.Key == "exe:game.exe");
        Assert.True(enforced.GrayscaleEnabled);
        Assert.True(enforced.UseFamilyDns);
        Assert.Contains(waiting, change => change.Id == "grayscale");
        Assert.Contains(waiting, change => change.Id == "family");
        Assert.Contains(waiting, change => change.Kind == "app" && change.Key == "exe:game.exe");
    }

    [Fact]
    public void Unblocking_waits_and_removing_colour_is_instant()
    {
        var current = new PolicyDocument
        {
            Apps =
            {
                new AppRule { Key = "exe:notes.exe", Category = AppCategory.Blocked, DisplayName = "Notes" },
                new AppRule { Key = "exe:game.exe", Category = AppCategory.FullColor, DisplayName = "Game" },
            },
            Sites =
            {
                new SiteRule { Domain = "example.com", Category = AppCategory.Blocked },
            },
        };
        var proposed = PolicyDocument.Normalize(current);
        proposed.Apps.RemoveAll(app => app.Key == "exe:notes.exe");
        proposed.Apps.RemoveAll(app => app.Key == "exe:game.exe");
        proposed.Sites.Clear();

        var enforced = Loosening.WithTightening(current, proposed);
        var waiting = Loosening.Find(enforced, proposed);

        Assert.Contains(enforced.Apps, app => app.Key == "exe:notes.exe");
        Assert.DoesNotContain(enforced.Apps, app => app.Key == "exe:game.exe");
        Assert.Contains(enforced.Sites, site => site.Domain == "example.com");
        Assert.Contains(waiting, change => change.Kind == "removeApp");
        Assert.Contains(waiting, change => change.Kind == "removeSite");
    }

    [Fact]
    public void A_finished_wait_applies_the_change_and_a_newer_block_wins()
    {
        var policy = new PolicyDocument();
        var colour = new UnlockChange
        {
            Id = "app:exe:game.exe:FullColor",
            Kind = "app",
            Key = "exe:game.exe",
            Category = AppCategory.FullColor,
            Summary = "Allow Game in colour",
        };
        Assert.True(Loosening.Apply(policy, colour));
        Assert.Contains(policy.Apps, app => app.Category == AppCategory.FullColor);

        var blocked = PolicyDocument.Normalize(policy);
        blocked.Apps[0].Category = AppCategory.Blocked;
        var enforced = Loosening.WithTightening(policy, blocked);

        Assert.Equal(AppCategory.Blocked, enforced.Apps[0].Category);
        Assert.DoesNotContain(Loosening.Find(enforced, blocked), change => change.Kind == "app");
    }

    [Fact]
    public void Turning_protection_back_on_does_not_need_a_wait()
    {
        var current = new PolicyDocument { GrayscaleEnabled = false, BlockingEnabled = false, UseFamilyDns = false };
        var proposed = new PolicyDocument { GrayscaleEnabled = true, BlockingEnabled = true, UseFamilyDns = true };

        var enforced = Loosening.WithTightening(current, proposed);

        Assert.True(enforced.GrayscaleEnabled);
        Assert.True(enforced.BlockingEnabled);
        Assert.True(enforced.UseFamilyDns);
        Assert.Empty(Loosening.Find(enforced, proposed));
    }

    [Fact]
    public void An_old_policy_file_keeps_protection_on()
    {
        var document = JsonSerializer.Deserialize<PolicyDocument>("""{"schemaVersion":1}""", PolicyJson.Options);

        Assert.NotNull(document);
        var normalized = PolicyDocument.Normalize(document);
        Assert.True(normalized.GrayscaleEnabled);
        Assert.True(normalized.BlockingEnabled);
        Assert.True(normalized.UseFamilyDns);
    }
}
