namespace FocusApp.Core.Policy;

public enum BlockReason
{
    None,
    BuiltInBrowser,
    UserRule,
    Vpn,
    VideoHours,
    GameLauncher,
}

public readonly record struct BlockDecision(bool Block, BlockReason Reason, string DisplayName, string NotifyKey)
{
    public static BlockDecision Allow(AppFingerprint app) =>
        new(false, BlockReason.None, BrowserGuard.FriendlyName(app), BrowserGuard.NotifyKey(app));
}

public static class BlockEvaluator
{
    public static BlockDecision Evaluate(PolicyDocument policy, AppFingerprint app, bool videosBlocked = false)
    {
        // Windows itself, WebView2, and this app are never closed, even by a bad rule.
        if (BrowserGuard.IsProtectedComponent(app))
        {
            return BlockDecision.Allow(app);
        }

        if (videosBlocked && VideoPlayerGuard.IsKnownPlayer(app))
        {
            return new BlockDecision(true, BlockReason.VideoHours, VideoPlayerGuard.FriendlyName(app), VideoPlayerGuard.NotifyKey(app));
        }

        if (GameLauncherGuard.IsKnownLauncher(app))
        {
            return new BlockDecision(true, BlockReason.GameLauncher, GameLauncherGuard.FriendlyName(app), GameLauncherGuard.NotifyKey(app));
        }

        if (BrowserGuard.IsNonChromeBrowser(app))
        {
            return new BlockDecision(true, BlockReason.BuiltInBrowser, BrowserGuard.FriendlyName(app), BrowserGuard.NotifyKey(app));
        }

        if (VpnGuard.IsKnownClient(app))
        {
            return new BlockDecision(true, BlockReason.Vpn, BrowserGuard.FriendlyName(app), "vpn:" + BrowserGuard.NotifyKey(app));
        }

        var rule = AppMatcher.Match(policy.Apps, app);
        if (rule?.Category == AppCategory.Blocked)
        {
            var name = string.IsNullOrWhiteSpace(rule.DisplayName) ? BrowserGuard.FriendlyName(app) : rule.DisplayName.Trim();
            return new BlockDecision(true, BlockReason.UserRule, name, rule.Key);
        }

        return BlockDecision.Allow(app);
    }
}
