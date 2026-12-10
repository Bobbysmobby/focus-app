using FocusApp.Core.Policy;

namespace FocusApp.Core.Tests;

public class PolicyEngineTests
{
    private readonly PolicyEngine _engine = new();

    [Fact]
    public void Unknown_app_defaults_to_grayscale()
    {
        var decision = _engine.Evaluate(new PolicyDocument(), App("word"));

        Assert.Equal(DesiredColor.Grayscale, decision.Color);
        Assert.Equal(DecisionReason.DefaultGrayscale, decision.Reason);
        Assert.False(decision.BlockRequested);
    }

    [Fact]
    public void Empty_process_stays_on_the_fail_safe_reason()
    {
        var decision = _engine.Evaluate(new PolicyDocument(), new EvaluationInput());

        Assert.Equal(DecisionReason.FailSafeInitial, decision.Reason);
        Assert.Equal(DesiredColor.Grayscale, decision.Color);
    }

    [Fact]
    public void Exe_rule_matches_ignoring_case_and_extension()
    {
        var policy = new PolicyDocument();
        Assert.True(PolicyEdits.TryAddApp(policy, "NOTEPAD", AppCategory.FullColor, out _));

        var decision = _engine.Evaluate(policy, App("notepad", @"C:\Windows\notepad.exe"));

        Assert.Equal(DesiredColor.FullColor, decision.Color);
        Assert.Equal(DecisionReason.AppFullColor, decision.Reason);
    }

    [Fact]
    public void Explicit_grayscale_rule_is_not_the_same_as_the_default_reason()
    {
        var policy = new PolicyDocument();
        PolicyEdits.TryAddApp(policy, "calc.exe", AppCategory.Grayscale, out _);

        var decision = _engine.Evaluate(policy, App("calc"));

        Assert.Equal(DesiredColor.Grayscale, decision.Color);
        Assert.Equal(DecisionReason.AppExplicitGrayscale, decision.Reason);
        Assert.Equal(AppCategory.Grayscale, decision.MatchedAppCategory);
    }

    [Fact]
    public void Blocked_app_asks_to_be_closed_and_stays_gray()
    {
        var policy = new PolicyDocument();
        PolicyEdits.TryAddApp(policy, "steam.exe", AppCategory.Blocked, out _);

        var decision = _engine.Evaluate(policy, App("steam"));

        Assert.Equal(DesiredColor.Grayscale, decision.Color);
        Assert.Equal(DecisionReason.BlockedApp, decision.Reason);
        Assert.True(decision.BlockRequested);
    }

    [Fact]
    public void Full_path_beats_an_exe_rule()
    {
        var policy = new PolicyDocument();
        PolicyEdits.TryAddApp(policy, "exe:notepad.exe", AppCategory.Blocked, out _);
        PolicyEdits.TryAddApp(policy, @"path:C:\Windows\notepad.exe", AppCategory.FullColor, out _);

        var windows = _engine.Evaluate(policy, App("notepad", @"C:\Windows\notepad.exe"));
        var copy = _engine.Evaluate(policy, App("notepad", @"D:\Tools\notepad.exe"));

        Assert.Equal(DecisionReason.AppFullColor, windows.Reason);
        Assert.False(windows.BlockRequested);
        Assert.Equal(DecisionReason.BlockedApp, copy.Reason);
        Assert.True(copy.BlockRequested);
    }

    [Fact]
    public void Folder_rule_respects_a_path_boundary_and_a_longer_folder_wins()
    {
        var policy = new PolicyDocument();
        PolicyEdits.TryAddApp(policy, @"folder:C:\Games", AppCategory.Blocked, out _);
        PolicyEdits.TryAddApp(policy, @"folder:C:\Games\Allowed", AppCategory.FullColor, out _);

        var blocked = _engine.Evaluate(policy, App("steam", @"C:\Games\Steam\steam.exe"));
        var allowed = _engine.Evaluate(policy, App("sketch", @"C:\Games\Allowed\sketch.exe"));
        var sibling = _engine.Evaluate(policy, App("steam", @"C:\GamesExtra\steam.exe"));

        Assert.Equal(DecisionReason.BlockedApp, blocked.Reason);
        Assert.Equal(DecisionReason.AppFullColor, allowed.Reason);
        Assert.Equal(DecisionReason.DefaultGrayscale, sibling.Reason);
    }

    [Fact]
    public void Aumid_matches_a_store_app()
    {
        var policy = new PolicyDocument();
        PolicyEdits.TryAddApp(policy, "aumid:Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", AppCategory.FullColor, out _);

        var decision = _engine.Evaluate(policy, new EvaluationInput
        {
            ProcessName = "ApplicationFrameHost",
            Aumid = "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App",
        });

        Assert.Equal(DecisionReason.AppFullColor, decision.Reason);
    }

    [Fact]
    public void Chrome_without_a_url_is_gray_even_if_the_exe_is_on_the_colour_list()
    {
        var policy = new PolicyDocument();
        PolicyEdits.TryAddApp(policy, "chrome.exe", AppCategory.FullColor, out _);

        var decision = _engine.Evaluate(policy, App("chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe"));

        Assert.Equal(DesiredColor.Grayscale, decision.Color);
        Assert.Equal(DecisionReason.BrowserUrlUnreadable, decision.Reason);
    }

    [Fact]
    public void Chrome_site_rules_use_the_longest_matching_domain()
    {
        var policy = new PolicyDocument();
        PolicyEdits.TryAddSite(policy, "google.com", AppCategory.Grayscale, out _);
        PolicyEdits.TryAddSite(policy, "docs.google.com", AppCategory.FullColor, out _);

        var docs = _engine.Evaluate(policy, Chrome("docs.google.com"));
        var mail = _engine.Evaluate(policy, Chrome("mail.google.com"));
        var evil = _engine.Evaluate(policy, Chrome("google.com.evil.com"));
        var unknown = _engine.Evaluate(policy, Chrome("example.org"));

        Assert.Equal(DecisionReason.BrowserSiteFullColor, docs.Reason);
        Assert.Equal(DesiredColor.FullColor, docs.Color);
        Assert.Equal(DecisionReason.BrowserSiteGrayscale, mail.Reason);
        Assert.Equal(DecisionReason.BrowserNoMatchingSite, evil.Reason);
        Assert.Equal(DecisionReason.BrowserNoMatchingSite, unknown.Reason);
    }

    [Fact]
    public void Blocked_site_is_reported_and_stays_gray()
    {
        var policy = new PolicyDocument();
        PolicyEdits.TryAddSite(policy, "youtube.com", AppCategory.Blocked, out _);

        var decision = _engine.Evaluate(policy, Chrome("www.youtube.com"));

        Assert.Equal(DesiredColor.Grayscale, decision.Color);
        Assert.Equal(DecisionReason.BrowserSiteBlocked, decision.Reason);
        Assert.True(decision.SiteBlockRequested);
        Assert.False(decision.BlockRequested);
    }

    [Fact]
    public void Other_browsers_stay_gray_even_with_a_colour_rule()
    {
        var policy = new PolicyDocument();
        PolicyEdits.TryAddApp(policy, "msedge.exe", AppCategory.FullColor, out _);
        PolicyEdits.TryAddSite(policy, "docs.google.com", AppCategory.FullColor, out _);

        var decision = _engine.Evaluate(policy, new EvaluationInput
        {
            ProcessName = "msedge",
            ProcessPath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
            UrlReadable = true,
            Host = "docs.google.com",
        });

        Assert.Equal(DecisionReason.BrowserNotChrome, decision.Reason);
        Assert.Equal(DesiredColor.Grayscale, decision.Color);
    }

    [Fact]
    public void Reveal_forces_colour_without_clearing_a_block_request()
    {
        var policy = new PolicyDocument();
        PolicyEdits.TryAddApp(policy, "steam.exe", AppCategory.Blocked, out _);

        var decision = _engine.Evaluate(policy, new EvaluationInput
        {
            ProcessName = "steam",
            RevealActive = true,
        });

        Assert.Equal(DesiredColor.FullColor, decision.Color);
        Assert.Equal(DecisionReason.RevealActive, decision.Reason);
        Assert.True(decision.BlockRequested);
    }

    [Fact]
    public void One_hour_colour_is_a_seam_and_outranks_a_gray_site()
    {
        var policy = new PolicyDocument();
        PolicyEdits.TryAddSite(policy, "youtube.com", AppCategory.Grayscale, out _);

        var decision = _engine.Evaluate(policy, new EvaluationInput
        {
            ProcessName = "chrome",
            UrlReadable = true,
            Host = "youtube.com",
            OneHourColourActive = true,
            RevealActive = true,
        });

        Assert.Equal(DecisionReason.OneHourColourActive, decision.Reason);
        Assert.Equal(DesiredColor.FullColor, decision.Color);
    }

    [Fact]
    public void WebView_is_not_treated_as_a_browser()
    {
        var decision = _engine.Evaluate(new PolicyDocument(), App("msedgewebview2"));

        Assert.Equal(DecisionReason.DefaultGrayscale, decision.Reason);
    }

    [Fact]
    public void Every_reason_has_plain_text_and_evaluation_text_omits_the_host()
    {
        foreach (var reason in Enum.GetValues<DecisionReason>())
        {
            Assert.False(string.IsNullOrWhiteSpace(ReasonText.Describe(reason)));
        }

        var input = Chrome("secret.example");
        Assert.DoesNotContain("secret.example", input.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private static EvaluationInput App(string name, string? path = null) => new()
    {
        ProcessName = name,
        ProcessPath = path,
    };

    private static EvaluationInput Chrome(string host) => new()
    {
        ProcessName = "chrome",
        ProcessPath = @"C:\Program Files\Google\Chrome\Application\chrome.exe",
        UrlReadable = true,
        Host = host,
    };
}
