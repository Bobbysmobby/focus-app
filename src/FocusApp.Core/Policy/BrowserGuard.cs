namespace FocusApp.Core.Policy;

/// <summary>
/// Decides which programs are browsers. Chrome stays. Edge, Firefox, and the other
/// everyday browsers are blocked, including a renamed copy that still carries the
/// original file name or product name. WebView2 and Windows' own programs are not browsers.
/// </summary>
public static class BrowserGuard
{
    private static readonly HashSet<string> BrowserFileNames = new(StringComparer.OrdinalIgnoreCase)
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
        "maxthon.exe",
        "palemoon.exe",
        "seamonkey.exe",
        "floorp.exe",
        "tor.exe",
        "duckduckgo.exe",
    };

    private static readonly HashSet<string> ChromeFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome.exe",
        "chrome_proxy.exe",
        "chrome_pwa_launcher.exe",
        "chrome_crashpad_handler.exe",
    };

    private static readonly HashSet<string> HelperFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "msedgewebview2.exe",
        "crashpad_handler.exe",
        "identity_helper.exe",
        "elevation_service.exe",
        "notification_helper.exe",
        "microsoftedgeupdate.exe",
        "microsoftedge_updater.exe",
        "pingsender.exe",
        "crashreporter.exe",
        "focus.exe",
        "focusservice.exe",
    };

    public static bool IsNonChromeBrowser(AppFingerprint app)
    {
        if (IsProtectedComponent(app) || IsChromeFamily(app))
        {
            return false;
        }

        return IsKnownBrowserFile(app) || MatchesProduct(app) || IsBlockedStorePackage(app.PackageFamilyName);
    }

    public static bool IsProtectedComponent(AppFingerprint app)
    {
        if (IsHelper(app) || IsWebView(app))
        {
            return true;
        }

        // A browser dropped into the Windows directory is still a browser.
        // Everything else under Windows stays running.
        return IsWindowsDirectory(app.ImagePath) && !IsKnownBrowserFile(app);
    }

    public static bool IsWindowsDirectory(string? path)
    {
        var normalized = AppRuleKey.NormalizePath(path ?? "");
        return normalized.Contains("\\windows\\", StringComparison.OrdinalIgnoreCase)
            || normalized.EndsWith("\\windows", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsKnownBrowserFile(AppFingerprint app) =>
        Names(app).Any(BrowserFileNames.Contains);

    public static string FriendlyName(AppFingerprint app)
    {
        if (!string.IsNullOrWhiteSpace(app.ProductName) && !IsWebView(app))
        {
            var product = app.ProductName.Trim();
            if (product.Length is > 1 and <= 80)
            {
                return product;
            }
        }

        var exe = FirstName(app);
        return exe switch
        {
            "msedge.exe" => "Microsoft Edge",
            "firefox.exe" => "Firefox",
            "brave.exe" => "Brave",
            "opera.exe" => "Opera",
            "vivaldi.exe" => "Vivaldi",
            "tor.exe" => "Tor",
            "iexplore.exe" => "Internet Explorer",
            "arc.exe" => "Arc",
            "chromium.exe" => "Chromium",
            "waterfox.exe" => "Waterfox",
            "librewolf.exe" => "LibreWolf",
            "thorium.exe" => "Thorium",
            "yandex.exe" => "Yandex",
            "duckduckgo.exe" => "DuckDuckGo",
            "floorp.exe" => "Floorp",
            "maxthon.exe" => "Maxthon",
            "palemoon.exe" => "Pale Moon",
            "seamonkey.exe" => "SeaMonkey",
            _ => string.IsNullOrEmpty(exe) ? "An app" : exe,
        };
    }

    public static string NotifyKey(AppFingerprint app)
    {
        var original = Browsers.Exe(app.OriginalFileName);
        if (original is not null && (BrowserFileNames.Contains(original) || ChromeFileNames.Contains(original)))
        {
            return original;
        }

        if (IsBlockedStorePackage(app.PackageFamilyName))
        {
            return app.PackageFamilyName!.ToLowerInvariant();
        }

        return FirstName(app) is { Length: > 0 } file ? file : "app";
    }

    public static bool IsChromeFamily(AppFingerprint app)
    {
        if (Names(app).Any(ChromeFileNames.Contains))
        {
            return true;
        }

        var path = AppRuleKey.NormalizePath(app.ImagePath ?? "");
        var file = Browsers.Exe(app.FileName) ?? Browsers.Exe(app.ImagePath) ?? "";
        return path.Contains("\\google\\chrome\\", StringComparison.OrdinalIgnoreCase)
            && file.StartsWith("chrome", StringComparison.Ordinal);
    }

    private static bool IsWebView(AppFingerprint app)
    {
        if (Names(app).Contains("msedgewebview2.exe"))
        {
            return true;
        }

        var path = AppRuleKey.NormalizePath(app.ImagePath ?? "");
        if (path.Contains("\\edgewebview\\", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return ProductHas(app, "WebView2") || ProductHas(app, "WebView Host");
    }

    private static bool IsHelper(AppFingerprint app) => Names(app).Any(HelperFileNames.Contains);

    private static bool MatchesProduct(AppFingerprint app)
    {
        if (NameIs(app, "firefox.exe") || ProductHas(app, "Mozilla Firefox") || ProductHas(app, "LibreWolf") || ProductHas(app, "Waterfox") || ProductHas(app, "Floorp"))
        {
            return NameIs(app, "firefox.exe")
                || ProductHas(app, "Mozilla Firefox")
                || ProductHas(app, "LibreWolf")
                || ProductHas(app, "Waterfox")
                || ProductHas(app, "Floorp")
                || ProductHas(app, "Tor Browser");
        }

        if (ProductHas(app, "Tor Browser"))
        {
            return true;
        }

        if (ProductHas(app, "Microsoft Edge") && !IsWebView(app))
        {
            return true;
        }

        if (ProductHas(app, "Brave") && (NameIs(app, "brave.exe") || PublisherName.Same(app.Publisher, "Brave Software")))
        {
            return true;
        }

        if (ProductHas(app, "Opera GX") || ProductHas(app, "Opera Browser") || ProductHas(app, "Opera Internet Browser"))
        {
            return true;
        }

        if (ProductHas(app, "Opera") && PublisherName.Same(app.Publisher, "Opera"))
        {
            return true;
        }

        if (ProductHas(app, "Vivaldi"))
        {
            return true;
        }

        if (ProductHas(app, "DuckDuckGo"))
        {
            return true;
        }

        if (ProductHas(app, "Thorium"))
        {
            return true;
        }

        if (ProductHas(app, "Yandex") && (NameIs(app, "browser.exe") || NameIs(app, "yandex.exe") || PublisherName.Same(app.Publisher, "Yandex")))
        {
            return true;
        }

        if ((ProductHas(app, "Arc") && PublisherName.Same(app.Publisher, "The Browser Company")) || NameIs(app, "arc.exe"))
        {
            return true;
        }

        return false;
    }

    public static bool IsBlockedStorePackage(string? packageFamilyName)
    {
        if (string.IsNullOrWhiteSpace(packageFamilyName))
        {
            return false;
        }

        if (packageFamilyName.Contains("WebView", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return packageFamilyName.StartsWith("Microsoft.MicrosoftEdge", StringComparison.OrdinalIgnoreCase)
            || packageFamilyName.StartsWith("Mozilla.Firefox", StringComparison.OrdinalIgnoreCase)
            || packageFamilyName.StartsWith("BraveSoftware.", StringComparison.OrdinalIgnoreCase)
            || packageFamilyName.StartsWith("TheBrowserCompany.", StringComparison.OrdinalIgnoreCase)
            || packageFamilyName.Contains("Opera", StringComparison.OrdinalIgnoreCase)
            || packageFamilyName.Contains("Vivaldi", StringComparison.OrdinalIgnoreCase);
    }

    private static bool NameIs(AppFingerprint app, string exe) =>
        Names(app).Contains(exe);

    private static bool ProductHas(AppFingerprint app, string text) =>
        !string.IsNullOrWhiteSpace(app.ProductName)
        && app.ProductName.Contains(text, StringComparison.OrdinalIgnoreCase);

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

    private static string FirstName(AppFingerprint app) =>
        Browsers.Exe(app.FileName) ?? Browsers.Exe(app.ImagePath) ?? Browsers.Exe(app.OriginalFileName) ?? "";
}
