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
