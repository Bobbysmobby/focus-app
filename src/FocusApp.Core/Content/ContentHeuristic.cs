namespace FocusApp.Core.Content;

/// <summary>
/// On-device guess for sites that are not on a list yet. The score is conservative:
/// health and school pages stay allowed. Nothing passed in is stored by this type.
/// </summary>
public static class ContentHeuristic
{
    private static readonly HashSet<string> BrandTokens = new(StringComparer.Ordinal)
    {
        "pornhub", "xvideos", "xhamster", "xnxx", "redtube", "youporn", "spankbang",
        "chaturbate", "onlyfans", "stripchat", "bongacams", "livejasmin", "nhentai",
        "hanime", "eporner", "rule34", "furaffinity",
    };

    private static readonly HashSet<string> StrongTokens = new(StringComparer.Ordinal)
    {
        "porn", "xxx", "hentai", "camgirl", "escort",
    };

    private static readonly string[] VetoPhrases =
    [
        "sex education",
        "sex ed",
        "sexual health",
        "sexual education",
        "sexuality education",
        "sexual reproduction",
        "breast cancer",
        "breastfeed",
        "breastfeeding",
        "breast milk",
        "breastfeeding",
    ];

    public static bool IsInappropriate(string? host, string? extraText)
    {
        var hostText = host?.Trim().ToLowerInvariant() ?? "";
        var extra = extraText?.Trim().ToLowerInvariant() ?? "";
        var combined = (hostText + " " + extra).Trim();
        if (combined.Length == 0)
        {
            return false;
        }

        var tokens = Tokenize(combined);
        var hostLabels = Tokenize(hostText.Replace('.', ' '));
        if (tokens.Any(BrandTokens.Contains) || hostLabels.Any(BrandTokens.Contains))
        {
            return true;
        }

        var spaced = combined.Replace('-', ' ').Replace('.', ' ');
        if (VetoPhrases.Any(phrase => spaced.Contains(phrase, StringComparison.Ordinal)))
        {
            return false;
        }

        // A porn brand, or "porn" / "xxx" as its own label, is enough.
        // "sex" alone is not: it shows up in school, health, and place names.
        if (hostLabels.Any(StrongTokens.Contains))
        {
            return true;
        }

        var strongHits = tokens.Count(StrongTokens.Contains);
        if (strongHits >= 1 && tokens.Any(token => token is "video" or "videos" or "pic" or "pics" or "free" or "watch" or "cam"))
        {
            return true;
        }

        if (tokens.Contains("sex") && tokens.Any(token => token is "video" or "videos" or "tape" or "cam" or "cams" or "xxx" or "porn"))
        {
            return true;
        }

        return false;
    }

    private static List<string> Tokenize(string text)
    {
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        foreach (var ch in text)
        {
            if (ch is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                current.Append(ch);
                continue;
            }

            Flush(current, tokens);
        }

        Flush(current, tokens);
        return tokens;
    }

    private static void Flush(System.Text.StringBuilder current, List<string> tokens)
    {
        if (current.Length == 0)
        {
            return;
        }

        tokens.Add(current.ToString());
        current.Clear();
    }
}
