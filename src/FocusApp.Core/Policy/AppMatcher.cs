namespace FocusApp.Core.Policy;

public static class AppMatcher
{
    public static AppRule? Match(IReadOnlyList<AppRule> rules, string? processName, string? processPath, string? aumid)
    {
        AppRule? best = null;
        var bestScore = -1;
        var bestLength = -1;

        foreach (var rule in rules)
        {
            if (!TryScore(rule, processName, processPath, aumid, out var score, out var length))
            {
                continue;
            }

            if (score > bestScore || (score == bestScore && length > bestLength))
            {
                best = rule;
                bestScore = score;
                bestLength = length;
            }
        }

        return best;
    }

    public static bool IsUnderFolder(string processPath, string folder)
    {
        var full = AppRuleKey.NormalizePath(processPath);
        var dir = AppRuleKey.NormalizePath(folder);
        if (full.Length == 0 || dir.Length == 0)
        {
            return false;
        }

        return full.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryScore(
        AppRule rule,
        string? processName,
        string? processPath,
        string? aumid,
        out int score,
        out int length)
    {
        score = 0;
        length = 0;
        if (!AppRuleKey.TryParse(rule.Key, out var match))
        {
            return false;
        }

        switch (match.Kind)
        {
            case AppMatchKind.Exe:
                var exe = Browsers.Exe(processPath) ?? Browsers.Exe(processName);
                if (exe is null || !exe.Equals(match.Value, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                score = 100;
                length = match.Value.Length;
                return true;
            case AppMatchKind.Path:
                if (string.IsNullOrWhiteSpace(processPath))
                {
                    return false;
                }

                if (!AppRuleKey.NormalizePath(processPath).Equals(match.Value, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                score = 400;
                length = match.Value.Length;
                return true;
            case AppMatchKind.Folder:
                if (string.IsNullOrWhiteSpace(processPath) || !IsUnderFolder(processPath, match.Value))
                {
                    return false;
                }

                score = 300;
                length = match.Value.Length;
                return true;
            case AppMatchKind.Aumid:
                if (string.IsNullOrWhiteSpace(aumid)
                    || !aumid.Equals(match.Value, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                score = 200;
                length = match.Value.Length;
                return true;
            default:
                return false;
        }
    }
}
