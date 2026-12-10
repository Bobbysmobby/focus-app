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
    [InlineData("search.yahoo.com")]
    [InlineData("www.yandex.ru")]
    [InlineData("www.baidu.com")]
    [InlineData("image.baidu.com")]
    [InlineData("video.baidu.com")]
    [InlineData("search.brave.com")]
    [InlineData("www.qwant.com")]
    [InlineData("www.startpage.com")]
    [InlineData("www.ecosia.org")]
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
    [InlineData("pan.baidu.com")]
    [InlineData("rr3---sn.googlevideo.com")]
    [InlineData("forcesafesearch.google.com")]
    [InlineData("strict.bing.com")]
    [InlineData("safe.duckduckgo.com")]
    [InlineData("restrict.youtube.com")]
    [InlineData("192.168.1.20")]
    [InlineData("127.0.0.1")]
    [InlineData("10.0.0.4")]
    public void Ordinary_sites_and_video_bytes_stay_open(string host)
    {
        var result = ContentFilter.Decide(host, null, Open());

        Assert.Equal(ContentAction.Allow, result.Action);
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

        var alias = DnsWire.Alias(query, "forcesafesearch.google.com");
        var blocked = DnsWire.NameError(DnsWire.BuildQuery(0x1234, "pornhub.com"));

        Assert.Equal(0x12, alias[0]);
        Assert.Equal(0x34, alias[1]);
        Assert.Equal("forcesafesearch.google.com", DnsWire.FirstAliasTarget(alias));
        Assert.Equal(0, DnsWire.ResponseCode(alias));
        Assert.Equal(3, DnsWire.ResponseCode(blocked));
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
