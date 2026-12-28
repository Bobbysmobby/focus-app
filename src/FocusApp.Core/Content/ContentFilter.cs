namespace FocusApp.Core.Content;

public enum ContentAction
{
    Allow,
    Block,
    Rewrite,
}

public readonly record struct ContentResult(ContentAction Action, string? RewriteTarget, string Reason)
{
    public static ContentResult Allow { get; } = new(ContentAction.Allow, null, "");
}

public sealed class FilterSnapshot
{
    public bool Broken { get; init; }

    public bool ListsLoaded { get; init; }

    public DomainBlocklist? Lists { get; init; }

    public DomainBlocklist? UserBlocks { get; init; }

    public YouTubeRestriction YouTube { get; init; } = YouTubeRestriction.Strict;

    public bool VideosBlocked { get; init; }
}

/// <summary>
/// One decision for a DNS name or an address the browser is showing.
/// When the filter is broken the decision is allow: Joel chose fail-open.
/// </summary>
public static class ContentFilter
{
    private static readonly DomainBlocklist Seed = new(
    [
        "pornhub.com", "xvideos.com", "xhamster.com", "xnxx.com", "redtube.com", "youporn.com",
        "spankbang.com", "onlyfans.com", "chaturbate.com", "stripchat.com", "nhentai.net",
        "tinder.com", "bumble.com", "grindr.com", "adultfriendfinder.com", "ashleymadison.com",
        "thepiratebay.org", "1337x.to", "sex.com",
    ]);

    private static readonly DomainBlocklist DohEndpoints = new(
    [
        "dns.google", "chrome.cloudflare-dns.com", "mozilla.cloudflare-dns.com", "cloudflare-dns.com",
        "dns.quad9.net", "dns.nextdns.io", "doh.opendns.com", "dns.adguard-dns.com", "dns.sb",
        "doh.dns.sb", "dns.switch.ch", "dns.google.com",
    ]);

    public static ContentResult Decide(string? host, string? extraText, FilterSnapshot snapshot)
    {
        if (snapshot.Broken)
        {
            return new ContentResult(ContentAction.Allow, null, "fail-open");
        }

        var name = host?.Trim().Trim('.').ToLowerInvariant() ?? "";
        if (IsPublicIp(name))
        {
            return new ContentResult(ContentAction.Block, null, "ip");
        }

        // Before noon Singapore time, video hosts are blocked even when they are
        // infrastructure or would otherwise be rewritten to YouTube Restricted Mode.
        if (snapshot.VideosBlocked && VideoBlocklist.ContainsHost(name))
        {
            return new ContentResult(ContentAction.Block, null, "video-hours");
        }

        var search = SafeSearch.Decide(name, snapshot.YouTube);
        if (search.Kind == SafeSearchKind.Rewrite)
        {
            return new ContentResult(ContentAction.Rewrite, search.Target, search.Reason);
        }

        // Windows, GitHub, Cursor, Google, Apple, and CDNs must keep resolving
        // even if a downloaded list names them. Search engines stay reachable.
        if (CriticalNames.IsProtected(name))
        {
            return new ContentResult(ContentAction.Allow, null, "infrastructure");
        }

        // Chess, browser games, pirate streaming, and PC game downloads stay blocked all day.
        if (LeisureBlocklist.ContainsHost(name))
        {
            return new ContentResult(ContentAction.Block, null, "always-on");
        }

        if (DohEndpoints.ContainsHost(name))
        {
            return new ContentResult(ContentAction.Block, null, "doh");
        }

        if (snapshot.UserBlocks?.ContainsHost(name) == true)
        {
            return new ContentResult(ContentAction.Block, null, "user");
        }

        if (Seed.ContainsHost(name) || (snapshot.ListsLoaded && snapshot.Lists?.ContainsHost(name) == true))
        {
            return new ContentResult(ContentAction.Block, null, "list");
        }

        if (ContentHeuristic.IsInappropriate(name, extraText))
        {
            return new ContentResult(ContentAction.Block, null, "heuristic");
        }

        return ContentResult.Allow;
    }

    public static bool IsPublicIp(string host)
    {
        if (!System.Net.IPAddress.TryParse(host, out var address))
        {
            return false;
        }

        if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        if (bytes[0] == 10 || bytes[0] == 127)
        {
            return false;
        }

        if (bytes[0] == 192 && bytes[1] == 168)
        {
            return false;
        }

        if (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
        {
            return false;
        }

        if (bytes[0] == 169 && bytes[1] == 254)
        {
            return false;
        }

        return true;
    }
}
