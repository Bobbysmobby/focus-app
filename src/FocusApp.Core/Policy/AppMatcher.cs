namespace FocusApp.Core.Policy;

public static class AppMatcher
{
    public static AppRule? Match(IReadOnlyList<AppRule> rules, string? processName, string? processPath, string? aumid) =>
        Match(rules, new AppFingerprint
        {
            FileName = processName,
            ImagePath = processPath,
            Aumid = aumid,
        });

    public static AppRule? Match(IReadOnlyList<AppRule> rules, AppFingerprint app)
    {
        AppRule? best = null;
        var bestScore = -1;
        var bestLength = -1;

        foreach (var rule in rules)
        {
            if (!TryScore(rule, app, out var score, out var length))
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

    private static bool TryScore(AppRule rule, AppFingerprint app, out int score, out int length)
    {
        var bestScore = 0;
        var bestLength = 0;
        var matched = false;

        void Consider(int candidateScore, int candidateLength)
        {
            if (candidateScore > bestScore || (candidateScore == bestScore && candidateLength > bestLength))
            {
                bestScore = candidateScore;
                bestLength = candidateLength;
            }

            matched = true;
        }

        var hash = HashText.Normalize(rule.Sha256);
        var appHash = HashText.Normalize(app.Sha256);
        if (hash is not null && hash.Equals(appHash, StringComparison.Ordinal))
        {
            Consider(500, hash.Length);
        }

        var original = Browsers.Exe(rule.OriginalFileName);
        var seenOriginal = Browsers.Exe(app.OriginalFileName);
        if (original is not null
            && seenOriginal is not null
            && original.Equals(seenOriginal, StringComparison.OrdinalIgnoreCase)
            && PublisherName.Same(rule.Publisher, app.Publisher))
        {
            Consider(160, original.Length);
        }

        if (AppRuleKey.TryParse(rule.Key, out var match) && ScoreKey(match, app, out var keyScore, out var keyLength))
        {
            Consider(keyScore, keyLength);
        }

        score = bestScore;
        length = bestLength;
        return matched;
    }

    private static bool ScoreKey(AppMatch match, AppFingerprint app, out int score, out int length)
    {
        score = 0;
        length = 0;
        switch (match.Kind)
        {
            case AppMatchKind.Exe:
                var file = Browsers.Exe(app.ImagePath) ?? Browsers.Exe(app.FileName);
                var original = Browsers.Exe(app.OriginalFileName);
                if (!match.Value.Equals(file, StringComparison.OrdinalIgnoreCase)
                    && !match.Value.Equals(original, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                score = 100;
                length = match.Value.Length;
                return true;
            case AppMatchKind.Path:
                if (string.IsNullOrWhiteSpace(app.ImagePath)
                    || !AppRuleKey.NormalizePath(app.ImagePath).Equals(match.Value, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                score = 400;
                length = match.Value.Length;
                return true;
            case AppMatchKind.Folder:
                if (string.IsNullOrWhiteSpace(app.ImagePath) || !IsUnderFolder(app.ImagePath, match.Value))
                {
                    return false;
                }

                score = 300;
                length = match.Value.Length;
                return true;
            case AppMatchKind.Aumid:
                if (string.IsNullOrWhiteSpace(app.Aumid)
                    || !app.Aumid.Equals(match.Value, StringComparison.OrdinalIgnoreCase))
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
