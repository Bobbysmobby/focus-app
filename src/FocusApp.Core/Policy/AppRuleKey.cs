namespace FocusApp.Core.Policy;

public static class AppRuleKey
{
    public static bool TryParse(string? key, out AppMatch match)
    {
        match = default;
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        var separator = key.IndexOf(':');
        if (separator <= 0 || separator == key.Length - 1)
        {
            return false;
        }

        var kindText = key[..separator].Trim();
        var value = key[(separator + 1)..].Trim();
        if (value.Length == 0)
        {
            return false;
        }

        switch (kindText.ToLowerInvariant())
        {
            case "exe":
                var exe = Browsers.Exe(value);
                if (exe is null)
                {
                    return false;
                }

                match = new AppMatch(AppMatchKind.Exe, exe);
                return true;
            case "path":
                match = new AppMatch(AppMatchKind.Path, NormalizePath(value));
                return match.Value.Length > 0;
            case "folder":
                match = new AppMatch(AppMatchKind.Folder, NormalizePath(value));
                return match.Value.Length > 0;
            case "aumid":
                match = new AppMatch(AppMatchKind.Aumid, value);
                return true;
            default:
                return false;
        }
    }

    public static string Format(AppMatch match) => match.Kind switch
    {
        AppMatchKind.Exe => "exe:" + match.Value,
        AppMatchKind.Path => "path:" + match.Value,
        AppMatchKind.Folder => "folder:" + match.Value,
        AppMatchKind.Aumid => "aumid:" + match.Value,
        _ => throw new ArgumentOutOfRangeException(nameof(match)),
    };

    public static string NormalizePath(string path)
    {
        var normalized = path.Trim().Replace('/', '\\');
        while (normalized.Contains("\\\\", StringComparison.Ordinal))
        {
            normalized = normalized.Replace("\\\\", "\\", StringComparison.Ordinal);
        }

        return normalized.TrimEnd('\\');
    }
}
