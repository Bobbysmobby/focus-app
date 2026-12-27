using FocusApp.Core.Content;
using FocusApp.Core.Policy;

namespace FocusApp.Core.Tests;

public class VideoScheduleTests
{
    private static readonly TimeSpan Singapore = TimeSpan.FromHours(8);

    [Fact]
    public void Videos_are_blocked_until_noon_singapore_every_day()
    {
        Assert.True(Blocked(2026, 12, 16, 0, 0, 0));
        Assert.True(Blocked(2026, 12, 16, 11, 59, 59));
        Assert.False(Blocked(2026, 12, 16, 12, 0, 0));
        Assert.False(Blocked(2026, 12, 16, 23, 59, 59));
        Assert.True(Blocked(2026, 12, 19, 8, 0, 0));
        Assert.False(Blocked(2026, 12, 19, 12, 0, 0));
        Assert.True(Blocked(2026, 12, 20, 11, 59, 59));
        Assert.False(Blocked(2026, 12, 21, 12, 0, 0));
    }

    [Fact]
    public void The_pc_timezone_does_not_choose_the_hour()
    {
        // 20:59:59 on 15 Dec in UTC-7 is 11:59:59 on 16 Dec in Singapore.
        var pacificMorning = new DateTimeOffset(2026, 12, 15, 20, 59, 59, TimeSpan.FromHours(-7));
        var pacificNoon = pacificMorning.AddSeconds(1);

        Assert.Equal(11, pacificMorning.ToOffset(Singapore).Hour);
        Assert.Equal(16, pacificMorning.ToOffset(Singapore).Day);
        Assert.True(VideoSchedule.IsBlockedAt(pacificMorning));
        Assert.False(VideoSchedule.IsBlockedAt(pacificNoon));
        Assert.Equal(12, pacificNoon.ToOffset(Singapore).Hour);
    }

    [Fact]
    public void A_clock_more_than_five_minutes_off_loses_to_network_time()
    {
        var systemAfternoon = At(2026, 12, 16, 13, 0, 0);
        var networkMorning = At(2026, 12, 16, 9, 0, 0);
        var systemMorning = At(2026, 12, 16, 9, 0, 0);
        var networkAfternoon = At(2026, 12, 16, 13, 0, 0);

        Assert.True(VideoSchedule.Choose(systemAfternoon, networkMorning));
        Assert.False(VideoSchedule.Choose(systemMorning, networkAfternoon));
        Assert.True(VideoSchedule.Choose(systemMorning, systemMorning.AddMinutes(5)));
        Assert.False(VideoSchedule.Choose(networkAfternoon, networkAfternoon.AddMinutes(5)));
    }

    [Fact]
    public void An_unreadable_clock_defaults_to_blocked()
    {
        var morning = At(2026, 12, 16, 9, 0, 0);
        var afternoon = At(2026, 12, 16, 13, 0, 0);
        var nonsense = new DateTimeOffset(1999, 1, 1, 0, 0, 0, TimeSpan.Zero);

        Assert.True(VideoSchedule.Choose(nonsense, null));
        Assert.True(VideoSchedule.Choose(nonsense, nonsense));
        Assert.True(VideoSchedule.Choose(morning, nonsense));
        Assert.False(VideoSchedule.Choose(afternoon, nonsense));
        Assert.True(VideoSchedule.Choose(nonsense, morning));
        Assert.False(VideoSchedule.Choose(nonsense, afternoon));
        Assert.True(VideoSchedule.Choose(morning, null));
        Assert.False(VideoSchedule.Choose(afternoon, null));
    }

    [Fact]
    public void A_remembered_network_sample_still_covers_a_short_gap()
    {
        var morning = At(2026, 12, 16, 11, 50, 0);
        var remembered = YouTubeSchedule.CarryNetwork(morning, TimeSpan.FromMinutes(5), null);

        Assert.True(VideoSchedule.Choose(At(2026, 12, 16, 13, 0, 0), remembered));
        Assert.False(VideoSchedule.Choose(At(2026, 12, 16, 13, 0, 0), YouTubeSchedule.CarryNetwork(morning, TimeSpan.FromMinutes(16), null)));
    }

    [Theory]
    [InlineData("www.youtube.com")]
    [InlineData("youtu.be")]
    [InlineData("www.youtube-nocookie.com")]
    [InlineData("youtubei.googleapis.com")]
    [InlineData("rr3---sn.googlevideo.com")]
    [InlineData("player.vimeo.com")]
    [InlineData("vimeocdn.com")]
    [InlineData("www.twitch.tv")]
    [InlineData("www.tiktok.com")]
    [InlineData("www.netflix.com")]
    [InlineData("www.disneyplus.com")]
    [InlineData("www.primevideo.com")]
    [InlineData("www.dailymotion.com")]
    [InlineData("www.bilibili.com")]
    [InlineData("www.loom.com")]
    [InlineData("streamable.com")]
    [InlineData("rumble.com")]
    [InlineData("odysee.com")]
    [InlineData("fast.wistia.net")]
    [InlineData("play.vidyard.com")]
    public void Morning_dns_blocks_video_hosts_even_when_they_are_infrastructure(string host)
    {
        var morning = new FilterSnapshot { VideosBlocked = true, YouTube = YouTubeRestriction.Strict };
        var result = ContentFilter.Decide(host, null, morning);

        Assert.Equal(ContentAction.Block, result.Action);
        Assert.Equal("video-hours", result.Reason);
        Assert.True(VideoBlocklist.ContainsHost(host));
    }

    [Theory]
    [InlineData("docs.google.com")]
    [InlineData("drive.google.com")]
    [InlineData("mail.google.com")]
    [InlineData("www.google.com")]
    [InlineData("meet.google.com")]
    [InlineData("notion.so")]
    [InlineData("www.notion.so")]
    [InlineData("github.com")]
    [InlineData("zoom.us")]
    [InlineData("www.zoom.us")]
    [InlineData("teams.microsoft.com")]
    [InlineData("web.whatsapp.com")]
    [InlineData("whatsapp.com")]
    public void Morning_dns_leaves_work_and_call_sites_open(string host)
    {
        var morning = new FilterSnapshot { VideosBlocked = true };
        var result = ContentFilter.Decide(host, null, morning);

        Assert.NotEqual("video-hours", result.Reason);
        Assert.False(VideoBlocklist.ContainsHost(host));
        if (host is "www.google.com")
        {
            Assert.Equal(ContentAction.Rewrite, result.Action);
            return;
        }

        Assert.Equal(ContentAction.Allow, result.Action);
    }

    [Fact]
    public void After_noon_youtube_is_rewritten_and_video_bytes_stay_open()
    {
        var afternoon = new FilterSnapshot { VideosBlocked = false, YouTube = YouTubeRestriction.Moderate };

        Assert.Equal(ContentAction.Rewrite, ContentFilter.Decide("www.youtube.com", null, afternoon).Action);
        Assert.Equal("restrictmoderate.youtube.com", ContentFilter.Decide("www.youtube-nocookie.com", null, afternoon).RewriteTarget);
        Assert.Equal(ContentAction.Allow, ContentFilter.Decide("rr3---sn.googlevideo.com", null, afternoon).Action);
        Assert.Equal(ContentAction.Allow, ContentFilter.Decide("player.vimeo.com", null, afternoon).Action);
    }

    [Fact]
    public void Fail_open_still_allows_when_the_filter_is_broken()
    {
        var broken = new FilterSnapshot { Broken = true, VideosBlocked = true };

        Assert.Equal(ContentAction.Allow, ContentFilter.Decide("www.youtube.com", null, broken).Action);
        Assert.Equal("fail-open", ContentFilter.Decide("www.youtube.com", null, broken).Reason);
    }

    [Fact]
    public void Morning_hosts_sinkhole_youtube_instead_of_restricted_mode()
    {
        var morning = SafeSearchHosts.Render(null, YouTubeRestriction.Strict, videosBlocked: true);
        var afternoon = SafeSearchHosts.Render(null, YouTubeRestriction.Moderate, videosBlocked: false);

        Assert.Contains("0.0.0.0 www.youtube.com", morning, StringComparison.Ordinal);
        Assert.Contains("::1 www.youtube.com", morning, StringComparison.Ordinal);
        Assert.Contains("0.0.0.0 youtube.com", morning, StringComparison.Ordinal);
        Assert.Contains("0.0.0.0 player.vimeo.com", morning, StringComparison.Ordinal);
        Assert.Contains("0.0.0.0 www.youtube-nocookie.com", morning, StringComparison.Ordinal);
        Assert.DoesNotContain("216.239.38.120 www.youtube.com", morning, StringComparison.Ordinal);
        Assert.DoesNotContain("216.239.38.119 www.youtube.com", morning, StringComparison.Ordinal);
        Assert.Contains("216.239.38.120 www.google.com", morning, StringComparison.Ordinal);
        Assert.Contains("150.171.27.16 www.bing.com", morning, StringComparison.Ordinal);
        Assert.DoesNotContain("docs.google.com", morning, StringComparison.Ordinal);
        Assert.DoesNotContain("notion.so", morning, StringComparison.Ordinal);
        Assert.DoesNotContain("meet.google.com", morning, StringComparison.Ordinal);
        Assert.DoesNotContain("zoom.us", morning, StringComparison.Ordinal);

        Assert.Contains("216.239.38.119 www.youtube.com", afternoon, StringComparison.Ordinal);
        Assert.DoesNotContain("0.0.0.0 www.youtube.com", afternoon, StringComparison.Ordinal);
        Assert.Contains("216.239.38.120 www.google.com", afternoon, StringComparison.Ordinal);
    }

    [Fact]
    public void Noon_rewrites_the_hosts_block_back_to_restricted_mode()
    {
        var original = "127.0.0.1 localhost\n";
        var morning = SafeSearchHosts.Merge(original, SafeSearchHosts.Render(null, YouTubeRestriction.Strict, videosBlocked: true));
        var weekdayNoon = SafeSearchHosts.Merge(morning, SafeSearchHosts.Render(null, YouTubeRestriction.Strict, videosBlocked: false));
        var weekendNoon = SafeSearchHosts.Merge(morning, SafeSearchHosts.Render(null, YouTubeRestriction.Moderate, videosBlocked: false));

        Assert.Contains("0.0.0.0 www.youtube.com", morning, StringComparison.Ordinal);
        Assert.Contains("216.239.38.120 www.youtube.com", weekdayNoon, StringComparison.Ordinal);
        Assert.DoesNotContain("0.0.0.0 www.youtube.com", weekdayNoon, StringComparison.Ordinal);
        Assert.Contains("216.239.38.119 www.youtube.com", weekendNoon, StringComparison.Ordinal);
        Assert.DoesNotContain("0.0.0.0 www.youtube.com", weekendNoon, StringComparison.Ordinal);
        Assert.Equal(1, Count(weekdayNoon, "# Focus SafeSearch begin"));
        Assert.Contains("127.0.0.1 localhost", weekdayNoon, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("vlc.exe")]
    [InlineData("wmplayer.exe")]
    [InlineData("Video.UI.exe")]
    [InlineData("Microsoft.Media.Player.exe")]
    [InlineData("mpv.exe")]
    [InlineData("PotPlayerMini64.exe")]
    [InlineData("mpc-hc64.exe")]
    public void Video_players_close_only_before_noon(string file)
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
        Assert.Equal(BlockReason.VideoHours, morning.Reason);
        Assert.False(afternoon.Block);
    }

    [Fact]
    public void Store_media_player_packages_are_closed_before_noon()
    {
        var movies = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = "Video.UI.exe",
            PackageFamilyName = "Microsoft.ZuneVideo_8wekyb3d8bbwe",
        }, videosBlocked: true);
        var player = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = "Microsoft.Media.Player.exe",
            PackageFamilyName = "Microsoft.Media.Player_8wekyb3d8bbwe",
        }, videosBlocked: true);

        Assert.True(movies.Block);
        Assert.True(player.Block);
        Assert.Equal(BlockReason.VideoHours, movies.Reason);
    }

    [Fact]
    public void A_renamed_vlc_is_still_closed_before_noon()
    {
        var decision = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = "notes.exe",
            OriginalFileName = "vlc.exe",
            ProductName = "VLC media player",
        }, videosBlocked: true);

        Assert.True(decision.Block);
        Assert.Equal(BlockReason.VideoHours, decision.Reason);
    }

    [Theory]
    [InlineData("chrome.exe", "Google Chrome")]
    [InlineData("Zoom.exe", "Zoom")]
    [InlineData("ms-teams.exe", "Microsoft Teams")]
    [InlineData("WhatsApp.exe", "WhatsApp")]
    [InlineData("notepad.exe", "Notepad")]
    public void Call_apps_chrome_and_ordinary_apps_stay_open_before_noon(string file, string product)
    {
        var decision = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = file,
            ImagePath = @"C:\Apps\" + file,
            OriginalFileName = file,
            ProductName = product,
        }, videosBlocked: true);

        Assert.False(decision.Block);
    }

    [Fact]
    public void Turning_app_blocking_off_is_not_required_for_the_player_check()
    {
        var policy = new PolicyDocument { BlockingEnabled = false };
        var vlc = BlockEvaluator.Evaluate(policy, new AppFingerprint
        {
            FileName = "vlc.exe",
            OriginalFileName = "vlc.exe",
            ProductName = "VLC media player",
        }, videosBlocked: true);

        Assert.True(vlc.Block);
        Assert.Equal(BlockReason.VideoHours, vlc.Reason);
    }

    private static bool Blocked(int year, int month, int day, int hour, int minute, int second) =>
        VideoSchedule.IsBlockedAt(At(year, month, day, hour, minute, second));

    private static DateTimeOffset At(int year, int month, int day, int hour, int minute, int second) =>
        new(year, month, day, hour, minute, second, Singapore);

    private static int Count(string text, string needle)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += needle.Length;
        }

        return count;
    }
}
