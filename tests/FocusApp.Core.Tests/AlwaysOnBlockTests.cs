using FocusApp.Core.Content;
using FocusApp.Core.Policy;

namespace FocusApp.Core.Tests;

public class AlwaysOnBlockTests
{
    [Theory]
    [InlineData("chess.com")]
    [InlineData("www.chess.com")]
    [InlineData("lichess.org")]
    [InlineData("www.lichess.org")]
    [InlineData("chess24.com")]
    [InlineData("play.chesskid.com")]
    [InlineData("aimchess.com")]
    [InlineData("chessable.com")]
    public void Chess_sites_are_blocked_all_day(string host)
    {
        AssertBlockedAllDay(host);
    }

    [Theory]
    [InlineData("poki.com")]
    [InlineData("www.crazygames.com")]
    [InlineData("coolmathgames.com")]
    [InlineData("itch.io")]
    [InlineData("roblox.com")]
    [InlineData("www.roblox.com")]
    [InlineData("agar.io")]
    [InlineData("slither.io")]
    [InlineData("krunker.io")]
    [InlineData("diep.io")]
    [InlineData("skribbl.io")]
    [InlineData("tetr.io")]
    [InlineData("1v1.lol")]
    [InlineData("geoguessr.com")]
    [InlineData("jstris.jezevec10.com")]
    [InlineData("orteil.dashnet.org")]
    public void Browser_games_and_io_games_are_blocked_all_day(string host)
    {
        AssertBlockedAllDay(host);
    }

    [Theory]
    [InlineData("fmovies.to")]
    [InlineData("www.soap2day.to")]
    [InlineData("123movies.to")]
    [InlineData("hianime.to")]
    [InlineData("aniwatch.to")]
    [InlineData("vidsrc.to")]
    [InlineData("fmovies24.lol")]
    [InlineData("ww1.123moviesfree.net")]
    [InlineData("watch-gomovies.sx")]
    public void Pirate_movie_mirrors_are_blocked_all_day(string host)
    {
        AssertBlockedAllDay(host);
    }

    [Theory]
    [InlineData("store.steampowered.com")]
    [InlineData("steamcommunity.com")]
    [InlineData("epicgames.com")]
    [InlineData("store.epicgames.com")]
    [InlineData("riotgames.com")]
    [InlineData("playvalorant.com")]
    [InlineData("leagueoflegends.com")]
    [InlineData("roblox.com")]
    [InlineData("minecraft.net")]
    [InlineData("xbox.com")]
    [InlineData("fitgirl-repacks.site")]
    [InlineData("thepiratebay.org")]
    [InlineData("1337x.to")]
    [InlineData("nyaa.si")]
    [InlineData("qbittorrent.org")]
    public void Pc_game_stores_and_torrent_sites_are_blocked_all_day(string host)
    {
        AssertBlockedAllDay(host);
    }

    [Theory]
    [InlineData("github.io")]
    [InlineData("pages.github.io")]
    [InlineData("cursor.io")]
    [InlineData("socket.io")]
    [InlineData("shields.io")]
    [InlineData("notion.so")]
    [InlineData("www.notion.so")]
    [InlineData("docs.google.com")]
    [InlineData("www.google.com")]
    [InlineData("microsoft.com")]
    [InlineData("www.microsoft.com")]
    [InlineData("login.microsoftonline.com")]
    [InlineData("live.com")]
    [InlineData("meta.ai")]
    [InlineData("imdb.com")]
    [InlineData("www.imdb.com")]
    [InlineData("wikipedia.org")]
    [InlineData("en.wikipedia.org")]
    [InlineData("seriouseats.com")]
    [InlineData("substack.com")]
    [InlineData("zoom.us")]
    [InlineData("meet.google.com")]
    [InlineData("teams.microsoft.com")]
    [InlineData("whatsapp.com")]
    [InlineData("cinebench.com")]
    [InlineData("dashnet.org")]
    [InlineData("jezevec10.com")]
    public void Legitimate_sites_are_not_blocked(string host)
    {
        var afternoon = Afternoon();
        var result = ContentFilter.Decide(host, "fmovies soap2day chess.com", afternoon);

        Assert.False(LeisureBlocklist.ContainsHost(host));
        if (host is "www.google.com")
        {
            Assert.Equal(ContentAction.Rewrite, result.Action);
            return;
        }

        Assert.Equal(ContentAction.Allow, result.Action);
        Assert.NotEqual("always-on", result.Reason);
    }

    [Fact]
    public void Youtube_stays_on_the_existing_schedule()
    {
        var morning = new FilterSnapshot { VideosBlocked = true, YouTube = YouTubeRestriction.Strict };
        var afternoon = Afternoon();

        Assert.Equal("video-hours", ContentFilter.Decide("www.youtube.com", null, morning).Reason);
        Assert.Equal(ContentAction.Rewrite, ContentFilter.Decide("www.youtube.com", null, afternoon).Action);
        Assert.False(LeisureBlocklist.ContainsHost("www.youtube.com"));
    }

    [Fact]
    public void Fail_open_still_allows_always_on_names_when_the_filter_is_broken()
    {
        var broken = new FilterSnapshot { Broken = true, VideosBlocked = false };

        Assert.Equal(ContentAction.Allow, ContentFilter.Decide("chess.com", null, broken).Action);
        Assert.Equal("fail-open", ContentFilter.Decide("chess.com", null, broken).Reason);
        Assert.Equal(ContentAction.Allow, ContentFilter.Decide("agar.io", null, broken).Action);
        Assert.Equal(ContentAction.Allow, ContentFilter.Decide("store.steampowered.com", null, broken).Action);
    }

    [Fact]
    public void Hosts_sinkhole_high_traffic_game_and_chess_names_after_noon()
    {
        var afternoon = SafeSearchHosts.Render(null, YouTubeRestriction.Moderate, videosBlocked: false);

        Assert.Contains("0.0.0.0 www.chess.com", afternoon, StringComparison.Ordinal);
        Assert.Contains("::1 chess.com", afternoon, StringComparison.Ordinal);
        Assert.Contains("0.0.0.0 www.poki.com", afternoon, StringComparison.Ordinal);
        Assert.Contains("0.0.0.0 agar.io", afternoon, StringComparison.Ordinal);
        Assert.Contains("0.0.0.0 store.steampowered.com", afternoon, StringComparison.Ordinal);
        Assert.Contains("0.0.0.0 store.epicgames.com", afternoon, StringComparison.Ordinal);
        Assert.Contains("0.0.0.0 www.roblox.com", afternoon, StringComparison.Ordinal);
        Assert.DoesNotContain("github.io", afternoon, StringComparison.Ordinal);
        Assert.DoesNotContain("cursor.io", afternoon, StringComparison.Ordinal);
        Assert.DoesNotContain("socket.io", afternoon, StringComparison.Ordinal);
        Assert.DoesNotContain("notion.so", afternoon, StringComparison.Ordinal);
        Assert.DoesNotContain("docs.google.com", afternoon, StringComparison.Ordinal);
        Assert.Contains("216.239.38.119 www.youtube.com", afternoon, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("steam.exe")]
    [InlineData("EpicGamesLauncher.exe")]
    [InlineData("RiotClientServices.exe")]
    [InlineData("RobloxPlayerBeta.exe")]
    [InlineData("MinecraftLauncher.exe")]
    [InlineData("qbittorrent.exe")]
    [InlineData("uTorrent.exe")]
    public void Game_launchers_and_torrent_clients_close_all_day(string file)
    {
        var app = new AppFingerprint
        {
            FileName = file,
            ImagePath = @"C:\Apps\" + file,
            OriginalFileName = file,
        };

        var morning = BlockEvaluator.Evaluate(new PolicyDocument(), app, videosBlocked: true);
        var afternoon = BlockEvaluator.Evaluate(new PolicyDocument(), app, videosBlocked: false);

        Assert.True(morning.Block);
        Assert.True(afternoon.Block);
        Assert.Equal(BlockReason.GameLauncher, morning.Reason);
        Assert.Equal(BlockReason.GameLauncher, afternoon.Reason);
        Assert.StartsWith("game:", afternoon.NotifyKey, StringComparison.Ordinal);
    }

    [Fact]
    public void A_renamed_steam_or_qbittorrent_still_closes()
    {
        var steam = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = "notes.exe",
            OriginalFileName = "steam.exe",
            ProductName = "Steam",
        }, videosBlocked: false);
        var torrent = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = "helper.exe",
            OriginalFileName = "qbittorrent.exe",
            ProductName = "qBittorrent",
        }, videosBlocked: false);
        var byProduct = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = "play.exe",
            ProductName = "Epic Games Launcher",
        }, videosBlocked: false);
        var byPath = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = "client.exe",
            ImagePath = @"C:\Program Files (x86)\Steam\client.exe",
        }, videosBlocked: false);

        Assert.True(steam.Block);
        Assert.True(torrent.Block);
        Assert.True(byProduct.Block);
        Assert.True(byPath.Block);
        Assert.Equal(BlockReason.GameLauncher, steam.Reason);
        Assert.Equal("game:steam.exe", steam.NotifyKey);
    }

    [Theory]
    [InlineData("chrome.exe", "Google Chrome")]
    [InlineData("Focus.exe", "Focus")]
    [InlineData("Zoom.exe", "Zoom")]
    [InlineData("ms-teams.exe", "Microsoft Teams")]
    [InlineData("WhatsApp.exe", "WhatsApp")]
    [InlineData("Notion.exe", "Notion")]
    [InlineData("notepad.exe", "Notepad")]
    public void Chrome_focus_and_work_apps_stay_open(string file, string product)
    {
        var decision = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = file,
            ImagePath = @"C:\Apps\" + file,
            OriginalFileName = file,
            ProductName = product,
        }, videosBlocked: false);

        Assert.False(decision.Block);
        Assert.False(GameLauncherGuard.IsKnownLauncher(new AppFingerprint
        {
            FileName = file,
            ImagePath = @"C:\Apps\" + file,
            OriginalFileName = file,
            ProductName = product,
        }));
    }

    [Fact]
    public void Turning_app_blocking_off_does_not_keep_steam_open()
    {
        var policy = new PolicyDocument { BlockingEnabled = false };
        var steam = BlockEvaluator.Evaluate(policy, new AppFingerprint
        {
            FileName = "steam.exe",
            OriginalFileName = "steam.exe",
            ProductName = "Steam",
        }, videosBlocked: false);

        Assert.True(steam.Block);
        Assert.Equal(BlockReason.GameLauncher, steam.Reason);
    }

    [Fact]
    public void Policy_engine_asks_to_close_steam_without_a_user_rule()
    {
        var decision = new PolicyEngine().Evaluate(new PolicyDocument(), new EvaluationInput
        {
            ProcessName = "steam",
            ProcessPath = @"C:\Program Files (x86)\Steam\steam.exe",
        });

        Assert.True(decision.BlockRequested);
        Assert.Equal(DesiredColor.Grayscale, decision.Color);
    }

    [Fact]
    public void Piracy_heuristic_matches_mirror_labels_and_spares_ordinary_words()
    {
        Assert.True(PiracyHeuristic.IsPiracyHost("fmovies24.lol"));
        Assert.True(PiracyHeuristic.IsPiracyHost("123moviesfree.net"));
        Assert.True(PiracyHeuristic.IsPiracyHost("soap2day.rs"));
        Assert.False(PiracyHeuristic.IsPiracyHost("cinebench.com"));
        Assert.False(PiracyHeuristic.IsPiracyHost("imdb.com"));
        Assert.False(PiracyHeuristic.IsPiracyHost("wikipedia.org"));
        Assert.False(PiracyHeuristic.IsPiracyHost("seriouseats.com"));
        Assert.False(PiracyHeuristic.IsPiracyHost("github.io"));
    }

    private static void AssertBlockedAllDay(string host)
    {
        var morning = new FilterSnapshot { VideosBlocked = true };
        var afternoon = Afternoon();

        var morningResult = ContentFilter.Decide(host, null, morning);
        var afternoonResult = ContentFilter.Decide(host, null, afternoon);

        Assert.Equal(ContentAction.Block, morningResult.Action);
        Assert.Equal(ContentAction.Block, afternoonResult.Action);
        Assert.Equal("always-on", afternoonResult.Reason);
        Assert.True(LeisureBlocklist.ContainsHost(host));
    }

    private static FilterSnapshot Afternoon() => new()
    {
        VideosBlocked = false,
        YouTube = YouTubeRestriction.Moderate,
    };
}
