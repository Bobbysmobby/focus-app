namespace FocusApp.Core.Content;

public enum SafeSearchKind
{
    None,
    Rewrite,
    Block,
}

public readonly record struct SafeSearchDecision(SafeSearchKind Kind, string? Target, string Reason)
{
    public static SafeSearchDecision None { get; } = new(SafeSearchKind.None, null, "");
}

/// <summary>
/// Search that can be locked is rewritten to the engine's strict host.
/// Search that cannot be locked is blocked. Mail, maps, and video CDNs are left alone
/// so ordinary YouTube playback and Google Docs keep working.
/// </summary>
public static class SafeSearch
{
    private static readonly HashSet<string> Countries = new(StringComparer.Ordinal)
    {
        "ac", "ad", "ae", "af", "ag", "ai", "al", "am", "ao", "ar", "as", "at", "au", "aw", "ax", "az",
        "ba", "bb", "bd", "be", "bf", "bg", "bh", "bi", "bj", "bm", "bn", "bo", "br", "bs", "bt", "bw", "by", "bz",
        "ca", "cc", "cd", "cf", "cg", "ch", "ci", "ck", "cl", "cm", "cn", "co", "cr", "cu", "cv", "cw", "cx", "cy", "cz",
        "de", "dj", "dk", "dm", "do", "dz",
        "ec", "ee", "eg", "er", "es", "et",
        "fi", "fj", "fk", "fm", "fo", "fr",
        "ga", "gd", "ge", "gf", "gg", "gh", "gi", "gl", "gm", "gn", "gp", "gq", "gr", "gt", "gu", "gw", "gy",
        "hk", "hn", "hr", "ht", "hu",
        "id", "ie", "il", "im", "in", "io", "iq", "ir", "is", "it",
        "je", "jm", "jo", "jp",
        "ke", "kg", "kh", "ki", "km", "kn", "kp", "kr", "kw", "ky", "kz",
        "la", "lb", "lc", "li", "lk", "lr", "ls", "lt", "lu", "lv", "ly",
        "ma", "mc", "md", "me", "mg", "mh", "mk", "ml", "mm", "mn", "mo", "mp", "mq", "mr", "ms", "mt", "mu", "mv", "mw", "mx", "my", "mz",
        "na", "nc", "ne", "nf", "ng", "ni", "nl", "no", "np", "nr", "nu", "nz",
        "om",
        "pa", "pe", "pf", "pg", "ph", "pk", "pl", "pm", "pn", "pr", "ps", "pt", "pw", "py",
        "qa",
        "re", "ro", "rs", "ru", "rw",
        "sa", "sb", "sc", "sd", "se", "sg", "sh", "si", "sk", "sl", "sm", "sn", "so", "sr", "ss", "st", "sv", "sx", "sy", "sz",
        "tc", "td", "tg", "th", "tj", "tk", "tl", "tm", "tn", "to", "tr", "tt", "tv", "tw", "tz",
        "ua", "ug", "uk", "us", "uy", "uz",
        "va", "vc", "ve", "vg", "vi", "vn", "vu",
        "ws",
        "ye", "yt",
        "za", "zm", "zw",
    };

    private static readonly string[] YouTubeHosts =
    [
        "youtube.com", "www.youtube.com", "m.youtube.com", "music.youtube.com", "tv.youtube.com",
        "youtube.googleapis.com", "youtubei.googleapis.com", "www.youtube-nocookie.com", "youtu.be",
    ];

    public static SafeSearchDecision Decide(string? host)
    {
        var name = Normalize(host);
        if (name.Length == 0
            || name is "forcesafesearch.google.com" or "strict.bing.com" or "safe.duckduckgo.com" or "restrict.youtube.com")
        {
            return SafeSearchDecision.None;
        }

        if (IsGoogleSearch(name) || name is "images.google.com")
        {
            return new SafeSearchDecision(SafeSearchKind.Rewrite, "forcesafesearch.google.com", "google");
        }

        if (IsBingSearch(name))
        {
            return new SafeSearchDecision(SafeSearchKind.Rewrite, "strict.bing.com", "bing");
        }

        if (name is "duckduckgo.com" or "www.duckduckgo.com" or "html.duckduckgo.com" or "start.duckduckgo.com" or "duck.com" or "www.duck.com")
        {
            return new SafeSearchDecision(SafeSearchKind.Rewrite, "safe.duckduckgo.com", "duckduckgo");
        }

        if (YouTubeHosts.Contains(name))
        {
            return new SafeSearchDecision(SafeSearchKind.Rewrite, "restrict.youtube.com", "youtube");
        }

        if (name == "search.yahoo.com" || name.EndsWith(".search.yahoo.com", StringComparison.Ordinal))
        {
            return new SafeSearchDecision(SafeSearchKind.Block, null, "yahoo");
        }

        if (name is "ecosia.org" or "www.ecosia.org")
        {
            return new SafeSearchDecision(SafeSearchKind.Block, null, "ecosia");
        }

        if (name is "search.brave.com")
        {
            return new SafeSearchDecision(SafeSearchKind.Block, null, "brave");
        }

        if (name is "qwant.com" or "www.qwant.com")
        {
            return new SafeSearchDecision(SafeSearchKind.Block, null, "qwant");
        }

        if (name is "startpage.com" or "www.startpage.com")
        {
            return new SafeSearchDecision(SafeSearchKind.Block, null, "startpage");
        }

        if (IsYandex(name))
        {
            return new SafeSearchDecision(SafeSearchKind.Block, null, "yandex");
        }

        if (IsBaiduSearch(name))
        {
            return new SafeSearchDecision(SafeSearchKind.Block, null, "baidu");
        }

        return SafeSearchDecision.None;
    }

    private static bool IsGoogleSearch(string host)
    {
        if (host is "google.com" or "www.google.com")
        {
            return true;
        }

        var bare = host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
        if (bare.StartsWith("images.google.", StringComparison.Ordinal))
        {
            bare = bare["images.".Length..];
        }

        if (!bare.StartsWith("google.", StringComparison.Ordinal))
        {
            return false;
        }

        // Leave mail, docs, accounts, maps, and the video CDN alone.
        if (host.StartsWith("mail.", StringComparison.Ordinal)
            || host.StartsWith("docs.", StringComparison.Ordinal)
            || host.StartsWith("drive.", StringComparison.Ordinal)
            || host.StartsWith("accounts.", StringComparison.Ordinal)
            || host.StartsWith("maps.", StringComparison.Ordinal)
            || host.StartsWith("play.", StringComparison.Ordinal)
            || host.StartsWith("meet.", StringComparison.Ordinal)
            || host.Contains("googleapis.", StringComparison.Ordinal)
            || host.Contains("googlevideo.", StringComparison.Ordinal))
        {
            return false;
        }

        return IsGoogleCountry(bare["google.".Length..]);
    }

    private static bool IsGoogleCountry(string rest)
    {
        if (Countries.Contains(rest))
        {
            return true;
        }

        if (rest.StartsWith("co.", StringComparison.Ordinal) && Countries.Contains(rest[3..]))
        {
            return true;
        }

        if (rest.StartsWith("com.", StringComparison.Ordinal) && Countries.Contains(rest[4..]))
        {
            return true;
        }

        return false;
    }

    private static bool IsBingSearch(string host) =>
        host is "bing.com" or "www.bing.com" or "www2.bing.com" or "cn.bing.com"
        || host.StartsWith("www.bing.", StringComparison.Ordinal);

    private static bool IsYandex(string host) =>
        host is "yandex.com" or "yandex.ru" or "yandex.by" or "yandex.kz" or "yandex.uz" or "ya.ru" or "yandex.com.tr"
        || host.EndsWith(".yandex.com", StringComparison.Ordinal)
        || host.EndsWith(".yandex.ru", StringComparison.Ordinal)
        || host.EndsWith(".yandex.com.tr", StringComparison.Ordinal);

    private static bool IsBaiduSearch(string host) =>
        host is "baidu.com" or "www.baidu.com" or "m.baidu.com" or "image.baidu.com" or "v.baidu.com" or "video.baidu.com";

    private static string Normalize(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return "";
        }

        return host.Trim().Trim('.').ToLowerInvariant();
    }
}
