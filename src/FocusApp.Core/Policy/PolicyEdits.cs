namespace FocusApp.Core.Policy;

public static class PolicyEdits
{
    public static bool TryAddApp(PolicyDocument document, string text, AppCategory category, out string? error)
    {
        var key = text.Trim();
        if (!key.Contains(':', StringComparison.Ordinal))
        {
            key = "exe:" + key;
        }

        if (!AppRuleKey.TryParse(key, out var match) || !Enum.IsDefined(category))
        {
            error = "Type an app name such as notepad.exe.";
            return false;
        }

        var canonical = AppRuleKey.Format(match);
        document.Apps.RemoveAll(existing =>
            AppRuleKey.TryParse(existing.Key, out var parsed)
            && parsed.Kind == match.Kind
            && string.Equals(parsed.Value, match.Value, StringComparison.OrdinalIgnoreCase));
        document.Apps.Add(new AppRule { Key = canonical, Category = category });
        error = null;
        return true;
    }

    public static AppRule AddFingerprint(PolicyDocument document, AppFingerprint app, AppCategory category)
    {
        var key = FingerprintKey(app);
        if (!AppRuleKey.TryParse(key, out var match))
        {
            throw new ArgumentException("This program does not have a path or name Focus can store.", nameof(app));
        }

        var canonical = AppRuleKey.Format(match);
        document.Apps.RemoveAll(existing => string.Equals(existing.Key, canonical, StringComparison.OrdinalIgnoreCase));
        var rule = new AppRule
        {
            Key = canonical,
            Category = category,
            DisplayName = BrowserGuard.FriendlyName(app),
            OriginalFileName = Browsers.Exe(app.OriginalFileName),
            Publisher = PublisherName.Simplify(app.Publisher),
            Sha256 = HashText.Normalize(app.Sha256),
            ProductName = string.IsNullOrWhiteSpace(app.ProductName) ? null : app.ProductName.Trim(),
        };
        document.Apps.Add(rule);
        return rule;
    }

    public static string FingerprintKey(AppFingerprint app)
    {
        if (!string.IsNullOrWhiteSpace(app.ImagePath))
        {
            return "path:" + app.ImagePath;
        }

        if (!string.IsNullOrWhiteSpace(app.Aumid))
        {
            return "aumid:" + app.Aumid;
        }

        var exe = Browsers.Exe(app.FileName) ?? Browsers.Exe(app.OriginalFileName);
        return exe is null ? "" : "exe:" + exe;
    }

    public static void RemoveApp(PolicyDocument document, string key)
    {
        if (!AppRuleKey.TryParse(key, out var match))
        {
            document.Apps.RemoveAll(existing => string.Equals(existing.Key, key, StringComparison.OrdinalIgnoreCase));
            return;
        }

        document.Apps.RemoveAll(existing =>
            AppRuleKey.TryParse(existing.Key, out var parsed)
            && parsed.Kind == match.Kind
            && string.Equals(parsed.Value, match.Value, StringComparison.OrdinalIgnoreCase));
    }

    public static bool TryAddSite(PolicyDocument document, string text, AppCategory category, out string? error)
    {
        var host = UrlPrivacy.TryGetHost(text);
        if (host is null || !Enum.IsDefined(category))
        {
            error = "Type a site such as docs.google.com.";
            return false;
        }

        document.Sites.RemoveAll(existing => string.Equals(existing.Domain, host, StringComparison.OrdinalIgnoreCase));
        document.Sites.Add(new SiteRule { Domain = host, Category = category });
        error = null;
        return true;
    }

    public static void RemoveSite(PolicyDocument document, string domain)
    {
        var host = UrlPrivacy.TryGetHost(domain) ?? domain.Trim().ToLowerInvariant();
        document.Sites.RemoveAll(existing => string.Equals(existing.Domain, host, StringComparison.OrdinalIgnoreCase));
    }
}
