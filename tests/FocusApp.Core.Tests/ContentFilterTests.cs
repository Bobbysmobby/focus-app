using System.Text.Json;
using FocusApp.Core.Content;
using FocusApp.Core.Policy;

namespace FocusApp.Core.Tests;

public class ContentFilterTests
{
    [Theory]
    [InlineData("pornhub.com")]
    [InlineData("www.pornhub.com")]
    [InlineData("sex.com")]
    [InlineData("8.8.8.8")]
    [InlineData("dns.google")]
    public void Locked_or_adult_names_are_blocked(string host)
    {
        var result = ContentFilter.Decide(host, null, Open());

        Assert.Equal(ContentAction.Block, result.Action);
    }

    [Theory]
    [InlineData("www.google.com", "forcesafesearch.google.com")]
    [InlineData("www.google.co.uk", "forcesafesearch.google.com")]
    [InlineData("www.google.com.sg", "forcesafesearch.google.com")]
    [InlineData("images.google.com", "forcesafesearch.google.com")]
    [InlineData("www.bing.com", "strict.bing.com")]
    [InlineData("duckduckgo.com", "safe.duckduckgo.com")]
    [InlineData("www.youtube.com", "restrict.youtube.com")]
    [InlineData("m.youtube.com", "restrict.youtube.com")]
    [InlineData("youtube.googleapis.com", "restrict.youtube.com")]
    [InlineData("youtubei.googleapis.com", "restrict.youtube.com")]
    [InlineData("www.youtube-nocookie.com", "restrict.youtube.com")]
    public void Search_that_can_be_locked_is_rewritten(string host, string target)
    {
        var result = ContentFilter.Decide(host, null, Open());

        Assert.Equal(ContentAction.Rewrite, result.Action);
        Assert.Equal(target, result.RewriteTarget);
    }

    [Theory]
    [InlineData("mail.google.com")]
    [InlineData("docs.google.com")]
    [InlineData("drive.google.com")]
    [InlineData("accounts.google.com")]
    [InlineData("maps.google.com")]
    [InlineData("mail.yahoo.com")]
    [InlineData("search.yahoo.com")]
    [InlineData("www.yandex.ru")]
    [InlineData("www.baidu.com")]
    [InlineData("search.brave.com")]
    [InlineData("www.ecosia.org")]
    [InlineData("pan.baidu.com")]
    [InlineData("rr3---sn.googlevideo.com")]
    [InlineData("forcesafesearch.google.com")]
    [InlineData("strict.bing.com")]
    [InlineData("safe.duckduckgo.com")]
    [InlineData("restrict.youtube.com")]
    [InlineData("restrictmoderate.youtube.com")]
    [InlineData("192.168.1.20")]
    [InlineData("127.0.0.1")]
    [InlineData("10.0.0.4")]
    public void Ordinary_sites_and_video_bytes_stay_open(string host)
    {
        var result = ContentFilter.Decide(host, null, Open());

        Assert.Equal(ContentAction.Allow, result.Action);
    }

    [Theory]
    [InlineData("www.microsoft.com")]
    [InlineData("dns.msftncsi.com")]
    [InlineData("www.msftconnecttest.com")]
    [InlineData("ipv6.msftconnecttest.com")]
    [InlineData("update.microsoft.com")]
    [InlineData("api.github.com")]
    [InlineData("objects.githubusercontent.com")]
    [InlineData("cursor.com")]
    [InlineData("api2.cursor.sh")]
    [InlineData("grok.com")]
    [InlineData("x.ai")]
    [InlineData("www.apple.com")]
    [InlineData("one.one.one.one")]
    public void Infrastructure_stays_open_even_if_a_list_names_it(string host)
    {
        var snapshot = new FilterSnapshot
        {
            ListsLoaded = true,
            Lists = new DomainBlocklist([host, "microsoft.com", "github.com", "apple.com"]),
        };

        Assert.Equal(ContentAction.Allow, ContentFilter.Decide(host, "free porn videos", snapshot).Action);
    }

    [Fact]
    public void A_useful_dns_answer_needs_records_and_two_successes()
    {
        var useful = new byte[12];
        useful[7] = 1;
        var servfail = new byte[12];
        servfail[3] = 2;
        servfail[7] = 1;

        Assert.True(DnsHealth.ResponseIsUseful(useful));
        Assert.False(DnsHealth.ResponseIsUseful(servfail));
        Assert.False(DnsHealth.ResponseIsUseful([]));
        Assert.True(DnsHealth.IsHealthy(2, 3));
        Assert.False(DnsHealth.IsHealthy(1, 3));
    }

    [Fact]
    public void A_broken_filter_does_not_block()
    {
        var result = ContentFilter.Decide("pornhub.com", null, new FilterSnapshot { Broken = true, ListsLoaded = true });

        Assert.Equal(ContentAction.Allow, result.Action);
        Assert.Equal("fail-open", result.Reason);
    }

    [Theory]
    [InlineData("pornhub.com", null, true)]
    [InlineData("example.com", "free porn videos", true)]
    [InlineData("example.com", "sex education biology", false)]
    [InlineData("example.com", "breast cancer", false)]
    [InlineData("essex.ac.uk", null, false)]
    [InlineData("sussex.ac.uk", "middlesex campus", false)]
    [InlineData("example.com", "sexual reproduction", false)]
    [InlineData("example.com", "sex education", false)]
    public void Heuristic_blocks_brands_and_spares_health_and_place_names(string host, string? text, bool blocked)
    {
        Assert.Equal(blocked, ContentHeuristic.IsInappropriate(host, text));
    }

    [Fact]
    public void Lists_match_a_site_and_its_subdomains_but_not_a_suffix()
    {
        var list = new DomainBlocklist(BlocklistParser.Parse("""
            # comment
            local=/pornhub.com/
            0.0.0.0 xvideos.com
            ||xnxx.com^
            onlyfans.com
            127.0.0.1 localhost
            co.uk
            """));

        Assert.True(list.ContainsHost("cdn.pornhub.com"));
        Assert.True(list.ContainsHost("www.xvideos.com"));
        Assert.True(list.ContainsHost("xnxx.com"));
        Assert.False(list.ContainsHost("localhost"));
        Assert.False(list.ContainsHost("example.co.uk"));
        Assert.False(list.ContainsHost("com"));
    }

    [Fact]
    public void An_extra_blocked_site_is_blocked_before_lists_download()
    {
        var snapshot = new FilterSnapshot
        {
            ListsLoaded = false,
            UserBlocks = new DomainBlocklist(["example.com"]),
        };

        Assert.Equal(ContentAction.Block, ContentFilter.Decide("www.example.com", null, snapshot).Action);
        Assert.Equal(ContentAction.Allow, ContentFilter.Decide("other.example.org", null, snapshot).Action);
    }

    [Fact]
    public void Safe_search_cname_keeps_the_query_id()
    {
        var query = DnsWire.BuildQuery(0x1234, "www.google.com");

        var alias = DnsWire.Alias(query, "forcesafesearch.google.com", [System.Net.IPAddress.Parse("216.239.38.120")]);
        var blocked = DnsWire.NameError(DnsWire.BuildQuery(0x1234, "pornhub.com"));

        Assert.Equal(0x12, alias[0]);
        Assert.Equal(0x34, alias[1]);
        Assert.Equal("forcesafesearch.google.com", DnsWire.FirstAliasTarget(alias));
        Assert.Contains(System.Net.IPAddress.Parse("216.239.38.120"), DnsWire.ReadAddresses(alias));
        Assert.True(((alias[6] << 8) | alias[7]) >= 2);
        Assert.Equal(0, DnsWire.ResponseCode(alias));
        Assert.Equal(3, DnsWire.ResponseCode(blocked));
    }

    [Fact]
    public void Youtube_is_moderate_on_a_weekend_snapshot_and_strict_otherwise()
    {
        var weekend = new FilterSnapshot { YouTube = YouTubeRestriction.Moderate };
        var weekday = new FilterSnapshot { YouTube = YouTubeRestriction.Strict };

        Assert.Equal("restrictmoderate.youtube.com", ContentFilter.Decide("www.youtube.com", null, weekend).RewriteTarget);
        Assert.Equal("restrictmoderate.youtube.com", ContentFilter.Decide("www.youtube-nocookie.com", null, weekend).RewriteTarget);
        Assert.Equal("restrict.youtube.com", ContentFilter.Decide("m.youtube.com", null, weekday).RewriteTarget);
        Assert.Equal("forcesafesearch.google.com", ContentFilter.Decide("www.google.com", null, weekend).RewriteTarget);
        Assert.Equal("strict.bing.com", ContentFilter.Decide("www.bing.com", null, weekend).RewriteTarget);
    }

    [Fact]
    public void Family_dns_stays_on_when_an_old_policy_file_does_not_mention_it()
    {
        var document = JsonSerializer.Deserialize<PolicyDocument>("""{"schemaVersion":1}""", PolicyJson.Options);

        Assert.NotNull(document);
        Assert.True(PolicyDocument.Normalize(document).UseFamilyDns);

        document.UseFamilyDns = false;
        Assert.False(PolicyDocument.Normalize(document).UseFamilyDns);
    }

    [Fact]
    public void A_known_vpn_client_is_blocked_and_chrome_is_not()
    {
        var vpn = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = "NordVPN.exe",
            OriginalFileName = "NordVPN.exe",
        });
        var chrome = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = "chrome.exe",
            ProductName = "Google Chrome",
        });

        Assert.True(vpn.Block);
        Assert.Equal(BlockReason.Vpn, vpn.Reason);
        Assert.False(chrome.Block);
    }

    private static FilterSnapshot Open() => new() { ListsLoaded = false };
}
