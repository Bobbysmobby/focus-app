namespace FocusApp.Core.Policy;

public static class Browsers
{
    // Stage 1 reads the address bar of Chrome only. Other browsers stay gray.
    // A later stage blocks them. WebView hosts are not browsers: many ordinary apps embed them.
    private static readonly HashSet<string> NonChromeBrowsers = new(StringComparer.OrdinalIgnoreCase)
    {
        "msedge.exe",
        "firefox.exe",
        "brave.exe",
        "opera.exe",
        "vivaldi.exe",
        "waterfox.exe",
        "librewolf.exe",
        "iexplore.exe",
        "arc.exe",
        "thorium.exe",
        "chromium.exe",
        "yandex.exe",
        "browser.exe",
        "maxthon.exe",
        "palemoon.exe",
        "seamonkey.exe",
    };

    public static string? Exe(string? processNameOrPath)
    {
        if (string.IsNullOrWhiteSpace(processNameOrPath))
        {
            return null;
        }

        var name = processNameOrPath.Trim().Replace('/', '\\');
        var slash = name.LastIndexOf('\\');
        if (slash >= 0)
        {
            name = name[(slash + 1)..];
        }

        if (name.Length == 0)
        {
            return null;
        }

        if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name += ".exe";
        }

        return name.ToLowerInvariant();
    }

    public static bool IsChrome(string? processNameOrPath) =>
        string.Equals(Exe(processNameOrPath), "chrome.exe", StringComparison.Ordinal);

    public static bool IsNonChromeBrowser(string? processNameOrPath)
    {
        var exe = Exe(processNameOrPath);
        return exe is not null && NonChromeBrowsers.Contains(exe);
    }
}
