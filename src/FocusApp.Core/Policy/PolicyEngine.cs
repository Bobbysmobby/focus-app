namespace FocusApp.Core.Policy;

public sealed class EvaluationInput
{
    public string? ProcessName { get; init; }

    public string? ProcessPath { get; init; }

    public string? Aumid { get; init; }

    public bool UrlReadable { get; init; }

    public string? Host { get; init; }

    public bool RevealActive { get; init; }

    /// <summary>Seam for the later one-hour colour break. Stage 1 never sets this.</summary>
    public bool OneHourColourActive { get; init; }

    public override string ToString() =>
        $"Process={ProcessName}; UrlReadable={UrlReadable}; Reveal={RevealActive}; OneHour={OneHourColourActive}";
}

public sealed record PolicyDecision(
    DesiredColor Color,
    DecisionReason Reason,
    bool BlockRequested,
    bool SiteBlockRequested,
    AppCategory? MatchedAppCategory);

public sealed class PolicyEngine
{
    public PolicyDecision Evaluate(PolicyDocument policy, EvaluationInput input)
    {
        var appRule = AppMatcher.Match(policy.Apps, input.ProcessName, input.ProcessPath, input.Aumid);
        var fingerprint = new AppFingerprint
        {
            FileName = input.ProcessName,
            ImagePath = input.ProcessPath,
            Aumid = input.Aumid,
        };
        var blockRequested = appRule?.Category == AppCategory.Blocked
            || GameLauncherGuard.IsKnownLauncher(fingerprint);

        // Temporary colour is a property of the screen, not of the app.
        // Blocking still reports that the app should be closed; stage 1 does not close it.
        if (input.OneHourColourActive)
        {
            return new PolicyDecision(
                DesiredColor.FullColor,
                DecisionReason.OneHourColourActive,
                blockRequested,
                false,
                appRule?.Category);
        }

        if (input.RevealActive)
        {
            return new PolicyDecision(
                DesiredColor.FullColor,
                DecisionReason.RevealActive,
                blockRequested,
                false,
                appRule?.Category);
        }

        if (Browsers.IsChrome(input.ProcessName) || Browsers.IsChrome(input.ProcessPath))
        {
            return EvaluateChrome(policy, input, blockRequested, appRule?.Category);
        }

        if (Browsers.IsNonChromeBrowser(input.ProcessName) || Browsers.IsNonChromeBrowser(input.ProcessPath))
        {
            return new PolicyDecision(
                DesiredColor.Grayscale,
                DecisionReason.BrowserNotChrome,
                blockRequested,
                false,
                appRule?.Category);
        }

        if (appRule is null)
        {
            var known = !string.IsNullOrWhiteSpace(input.ProcessName) || !string.IsNullOrWhiteSpace(input.ProcessPath);
            return new PolicyDecision(
                DesiredColor.Grayscale,
                known ? DecisionReason.DefaultGrayscale : DecisionReason.FailSafeInitial,
                blockRequested,
                false,
                null);
        }

        return appRule.Category switch
        {
            AppCategory.FullColor => new PolicyDecision(
                DesiredColor.FullColor,
                DecisionReason.AppFullColor,
                blockRequested,
                false,
                AppCategory.FullColor),
            AppCategory.Blocked => new PolicyDecision(
                DesiredColor.Grayscale,
                DecisionReason.BlockedApp,
                true,
                false,
                AppCategory.Blocked),
            _ => new PolicyDecision(
                DesiredColor.Grayscale,
                DecisionReason.AppExplicitGrayscale,
                blockRequested,
                false,
                AppCategory.Grayscale),
        };
    }

    private static PolicyDecision EvaluateChrome(
        PolicyDocument policy,
        EvaluationInput input,
        bool blockRequested,
        AppCategory? appCategory)
    {
        if (!input.UrlReadable || string.IsNullOrWhiteSpace(input.Host))
        {
            return new PolicyDecision(
                DesiredColor.Grayscale,
                DecisionReason.BrowserUrlUnreadable,
                blockRequested,
                false,
                appCategory);
        }

        var site = DomainMatcher.Match(policy.Sites, input.Host);
        if (site is null)
        {
            return new PolicyDecision(
                DesiredColor.Grayscale,
                DecisionReason.BrowserNoMatchingSite,
                blockRequested,
                false,
                appCategory);
        }

        return site.Category switch
        {
            AppCategory.FullColor => new PolicyDecision(
                DesiredColor.FullColor,
                DecisionReason.BrowserSiteFullColor,
                blockRequested,
                false,
                appCategory),
            AppCategory.Blocked => new PolicyDecision(
                DesiredColor.Grayscale,
                DecisionReason.BrowserSiteBlocked,
                blockRequested,
                true,
                appCategory),
            _ => new PolicyDecision(
                DesiredColor.Grayscale,
                DecisionReason.BrowserSiteGrayscale,
                blockRequested,
                false,
                appCategory),
        };
    }
}
