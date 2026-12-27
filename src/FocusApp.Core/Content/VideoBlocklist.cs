namespace FocusApp.Core.Content;

/// <summary>
/// Video sites, players, and embed CDNs. Used only while <see cref="VideoSchedule"/> is blocking.
/// Notion, Google Docs, Search, Gmail, GitHub, and video-call services are not listed.
/// </summary>
public static class VideoBlocklist
{
    public static IReadOnlyList<string> Suffixes { get; } =
    [
        "youtube.com", "youtu.be", "youtube-nocookie.com", "youtubekids.com",
        "youtube.googleapis.com", "youtubei.googleapis.com", "googlevideo.com", "ytimg.com",
        "vimeo.com", "vimeocdn.com",
        "twitch.tv", "ttvnw.net", "jtvnw.net", "twitchcdn.net", "twitchsvc.net",
        "tiktok.com", "tiktokcdn.com", "tiktokcdn-us.com", "tiktokv.com", "tiktokv.us", "musical.ly",
        "netflix.com", "nflxvideo.net", "nflximg.net", "nflxso.net", "nflxext.com",
        "disneyplus.com", "disney-plus.net", "bamgrid.com", "dssott.com", "dssedge.com",
        "primevideo.com", "aiv-cdn.net", "aiv-delivery.net", "pv-cdn.net",
        "dailymotion.com", "dmcdn.net", "dai.ly",
        "bilibili.com", "bilivideo.com", "hdslb.com", "biliapi.net", "biliapi.com",
        "loom.com", "loomcdn.com",
        "streamable.com",
        "rumble.com", "rumble.cloud",
        "odysee.com", "odycdn.com", "lbry.tv",
        "wistia.com", "wistia.net", "wi.st", "wistia.cloud",
        "vidyard.com", "vidyard.net",
        "brightcove.com", "brightcove.net", "bcove.video", "brightcovecdn.com",
        "jwplayer.com", "jwpcdn.com", "jwpltx.com",
        "cloudflarestream.com", "videodelivery.net",
        "kick.com",
        "crunchyroll.com",
        "hulu.com", "hulustream.com",
        "hbomax.com",
        "ted.com",
        "fb.watch",
        "v.redd.it",
        "vevo.com",
        "bitchute.com",
        "plex.tv",
        "pluto.tv",
        "tubitv.com",
        "peacocktv.com",
        "paramountplus.com",
        "nicovideo.jp",
        "youku.com",
        "iqiyi.com",
        "douyin.com",
        "trovo.live",
        "dlive.tv",
        "sproutvideo.com",
        "mubi.com",
        "hotstar.com",
        "viki.com",
        "viu.com",
    ];

    /// <summary>Exact hosts written to the hosts file. Hosts does not match subdomains.</summary>
    public static IReadOnlyList<string> HostNames { get; } =
    [
        "youtube.com", "www.youtube.com", "m.youtube.com", "music.youtube.com", "tv.youtube.com",
        "youtu.be", "www.youtu.be",
        "youtube-nocookie.com", "www.youtube-nocookie.com",
        "youtubekids.com", "www.youtubekids.com",
        "youtube.googleapis.com", "youtubei.googleapis.com",
        "googlevideo.com", "www.googlevideo.com",
        "i.ytimg.com", "s.ytimg.com", "ytimg.com",
        "yt3.ggpht.com",
        "vimeo.com", "www.vimeo.com", "player.vimeo.com",
        "vimeocdn.com", "f.vimeocdn.com", "i.vimeocdn.com",
        "twitch.tv", "www.twitch.tv", "m.twitch.tv", "player.twitch.tv", "clips.twitch.tv",
        "usher.ttvnw.net", "gql.twitch.tv",
        "tiktok.com", "www.tiktok.com", "m.tiktok.com",
        "netflix.com", "www.netflix.com",
        "disneyplus.com", "www.disneyplus.com",
        "primevideo.com", "www.primevideo.com",
        "dailymotion.com", "www.dailymotion.com", "dai.ly",
        "bilibili.com", "www.bilibili.com", "player.bilibili.com",
        "loom.com", "www.loom.com",
        "streamable.com", "www.streamable.com",
        "rumble.com", "www.rumble.com",
        "odysee.com", "www.odysee.com",
        "wistia.com", "fast.wistia.com", "fast.wistia.net",
        "vidyard.com", "play.vidyard.com",
        "players.brightcove.net",
        "cdn.jwplayer.com",
        "iframe.videodelivery.net",
        "kick.com", "www.kick.com",
        "www.crunchyroll.com", "www.hulu.com",
        "www.ted.com", "embed.ted.com",
        "fb.watch", "v.redd.it",
        "www.vevo.com",
        "www.bitchute.com",
    ];

    private static readonly DomainBlocklist List = new(Suffixes);

    public static bool ContainsHost(string? host)
    {
        if (List.ContainsHost(host))
        {
            return true;
        }

        var name = host?.Trim().Trim('.').ToLowerInvariant() ?? "";
        return name is "yt3.ggpht.com" || name.EndsWith(".yt3.ggpht.com", StringComparison.Ordinal);
    }
}
