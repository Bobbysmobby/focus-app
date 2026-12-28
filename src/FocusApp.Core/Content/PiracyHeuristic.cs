namespace FocusApp.Core.Content;

/// <summary>
/// Domain-label match for pirate movie, TV, and anime streaming mirrors.
/// Only clear brand families match, so ordinary sites stay open.
/// Page titles are ignored: a Wikipedia or IMDb article about a pirate site is not blocked.
/// </summary>
public static class PiracyHeuristic
{
    private static readonly string[] Brands =
    [
        "123movies", "fmovies", "soap2day", "flixhq", "hdtoday", "himovies", "sflix", "bflix",
        "yesmovies", "putlocker", "gomovies", "lookmovie", "hurawatch", "braflix", "cineb",
        "vidsrc", "aniwatch", "hianime", "9anime", "gogoanime", "kissasian", "dramacool",
        "myflixer", "solarmovie", "primewire", "dopebox", "fboxz", "flixtor", "moviesjoy",
        "onionplay", "nunflix", "rivestream", "cineby", "vidbinge", "vidlink", "2embed",
        "multiembed", "smashystream", "superembed", "movies2watch", "tinyzone", "upmovies",
        "watchug", "hydrahd", "novafork",
    ];

    private static readonly HashSet<string> MirrorSuffixes = new(StringComparer.Ordinal)
    {
        "hd", "tv", "to", "free", "plus", "pro", "app", "site", "online", "watch", "stream",
        "movies", "movie", "play", "live", "new", "official", "proxy", "unblock", "mirror",
    };

    public static bool IsPiracyHost(string? host)
    {
        var name = host?.Trim().Trim('.').ToLowerInvariant() ?? "";
        if (name.Length == 0)
        {
            return false;
        }

        foreach (var label in name.Split('.'))
        {
            if (LabelMatches(label))
            {
                return true;
            }

            foreach (var part in label.Split('-', StringSplitOptions.RemoveEmptyEntries))
            {
                if (LabelMatches(part))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool LabelMatches(string label)
    {
        if (label.Length == 0)
        {
            return false;
        }

        var compact = label.Replace("-", "", StringComparison.Ordinal);
        foreach (var brand in Brands)
        {
            if (TokenMatches(label, brand) || TokenMatches(compact, brand))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TokenMatches(string token, string brand)
    {
        if (token.Equals(brand, StringComparison.Ordinal))
        {
            return true;
        }

        if (token.StartsWith(brand, StringComparison.Ordinal))
        {
            var rest = token[brand.Length..];
            return rest.Length > 0 && (rest.All(char.IsAsciiDigit) || MirrorSuffixes.Contains(rest));
        }

        if (token.EndsWith(brand, StringComparison.Ordinal))
        {
            var prefix = token[..^brand.Length];
            return prefix.Length > 0 && prefix.All(char.IsAsciiDigit);
        }

        return false;
    }
}
