namespace FocusApp.Core.Policy;

/// <summary>
/// Standalone video players closed before noon Singapore time. Chrome, Zoom, Teams,
/// WhatsApp, and WebView hosts are not players.
/// </summary>
public static class VideoPlayerGuard
{
    private static readonly HashSet<string> FileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "vlc.exe",
        "wmplayer.exe",
        "video.ui.exe",
        "microsoft.media.player.exe",
        "mpv.exe",
        "mpvnet.exe",
        "potplayer.exe",
        "potplayer64.exe",
        "potplayermini.exe",
        "potplayermini64.exe",
        "mpc-hc.exe",
        "mpc-hc64.exe",
        "mpc-hc_nvo.exe",
        "mpc-be.exe",
        "mpc-be64.exe",
        "kmplayer.exe",
        "kmplayer64.exe",
        "gom.exe",
        "smplayer.exe",
        "5kplayer.exe",
        "mpc-hc.exe",
    };

    private static readonly string[] ProductTokens =
    [
        "vlc media player",
        "windows media player",
        "movies & tv",
        "media player",
        "mpv",
        "potplayer",
        "mpc-hc",
        "media player classic",
        "kmplayer",
        "gom player",
        "smplayer",
    ];

    public static bool IsKnownPlayer(AppFingerprint app)
    {
        if (BrowserGuard.IsChromeFamily(app) || IsCallOrChat(app))
        {
            return false;
        }

        if (Names(app).Any(FileNames.Contains))
        {
            return true;
        }

        if (IsStorePlayer(app.PackageFamilyName) || IsStorePlayer(app.Aumid) || PathLooksLikePlayer(app.ImagePath))
        {
            return true;
        }

        var product = app.ProductName?.Trim() ?? "";
        if (product.Length == 0)
        {
            return false;
        }

        // "Media Player" alone would also match unrelated tools. Require a known product phrase
        // or a matching file name, which is already handled above.
        return ProductTokens.Any(token =>
            product.Contains(token, StringComparison.OrdinalIgnoreCase)
            && !token.Equals("media player", StringComparison.OrdinalIgnoreCase)
            && !token.Equals("mpv", StringComparison.OrdinalIgnoreCase));
    }

    public static string FriendlyName(AppFingerprint app)
    {
        if (!string.IsNullOrWhiteSpace(app.ProductName))
        {
            var product = app.ProductName.Trim();
            if (product.Length is > 1 and <= 80)
            {
                return product;
            }
        }

        var exe = Names(app).FirstOrDefault() ?? "";
        return exe switch
        {
            "vlc.exe" => "VLC",
            "wmplayer.exe" => "Windows Media Player",
            "video.ui.exe" => "Movies & TV",
            "microsoft.media.player.exe" => "Media Player",
            "mpv.exe" or "mpvnet.exe" => "mpv",
            "mpc-hc.exe" or "mpc-hc64.exe" => "MPC-HC",
            _ => string.IsNullOrEmpty(exe) ? "A video player" : exe,
        };
    }

    public static string NotifyKey(AppFingerprint app)
    {
        var file = Names(app).FirstOrDefault();
        if (!string.IsNullOrEmpty(file))
        {
            return "video:" + file;
        }

        if (!string.IsNullOrWhiteSpace(app.PackageFamilyName))
        {
            return "video:" + app.PackageFamilyName.ToLowerInvariant();
        }

        return "video:player";
    }

    private static bool IsCallOrChat(AppFingerprint app)
    {
        var blob = string.Join(
            ' ',
            new[] { app.FileName, app.OriginalFileName, app.ProductName, app.PackageFamilyName, app.ImagePath }
                .Where(part => !string.IsNullOrWhiteSpace(part))).ToLowerInvariant();
        return blob.Contains("zoom", StringComparison.Ordinal)
            || blob.Contains("teams", StringComparison.Ordinal)
            || blob.Contains("whatsapp", StringComparison.Ordinal)
            || blob.Contains("chrome", StringComparison.Ordinal);
    }

    private static bool IsStorePlayer(string? packageOrAumid)
    {
        if (string.IsNullOrWhiteSpace(packageOrAumid))
        {
            return false;
        }

        return packageOrAumid.StartsWith("Microsoft.Media.Player", StringComparison.OrdinalIgnoreCase)
            || packageOrAumid.StartsWith("Microsoft.ZuneVideo", StringComparison.OrdinalIgnoreCase)
            || packageOrAumid.Contains("Microsoft.Media.Player", StringComparison.OrdinalIgnoreCase)
            || packageOrAumid.Contains("Microsoft.ZuneVideo", StringComparison.OrdinalIgnoreCase);
    }

    private static bool PathLooksLikePlayer(string? path)
    {
        var normalized = AppRuleKey.NormalizePath(path ?? "");
        return normalized.Contains("\\windowsapps\\microsoft.media.player", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("\\windowsapps\\microsoft.zunevideo", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("\\videolan\\vlc\\", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("\\windows media player\\", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("\\mpc-hc\\", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("\\potplayer\\", StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> Names(AppFingerprint app)
    {
        var file = Browsers.Exe(app.FileName) ?? Browsers.Exe(app.ImagePath);
        if (file is not null)
        {
            yield return file;
        }

        var original = Browsers.Exe(app.OriginalFileName);
        if (original is not null)
        {
            yield return original;
        }
    }
}
