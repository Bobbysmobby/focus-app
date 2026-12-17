namespace FocusApp.Core.Content;

/// <summary>
/// Names the filter must never black-hole. Blocking these takes down Windows, apps, or the updater.
/// </summary>
public static class CriticalNames
{
    private static readonly string[] Suffixes =
    [
        "microsoft.com", "microsoftonline.com", "windows.com", "windowsupdate.com", "windows.net",
        "msftncsi.com", "msftconnecttest.com",
        "live.com", "office.com", "office.net", "office365.com", "outlook.com", "sharepoint.com",
        "azure.com", "azure.net", "azureedge.net", "azurefd.net", "trafficmanager.net", "msedge.net",
        "github.com", "githubusercontent.com", "githubassets.com", "ghcr.io",
        "cursor.com", "cursor.sh", "cursorapi.com",
        "x.ai", "grok.com",
        "google.com", "googleapis.com", "gstatic.com", "googleusercontent.com", "googlevideo.com",
        "ggpht.com", "gvt1.com", "gvt2.com", "youtube.com", "ytimg.com", "youtu.be",
        "apple.com", "icloud.com", "apple-cloudkit.com", "mzstatic.com", "cdn-apple.com", "apple-dns.net",
        "cloudflare.com", "cloudflare-dns.com", "cloudflare.net", "one.one.one.one",
        "akamai.net", "akamaized.net", "akamaihd.net", "edgekey.net", "edgesuite.net",
        "fastly.net", "fastlylb.net", "cloudfront.net",
    ];

    public static bool IsProtected(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        var name = host.Trim().Trim('.').ToLowerInvariant();
        foreach (var suffix in Suffixes)
        {
            if (name.Equals(suffix, StringComparison.Ordinal) || name.EndsWith("." + suffix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
