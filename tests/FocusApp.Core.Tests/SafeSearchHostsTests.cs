using FocusApp.Core.Content;

namespace FocusApp.Core.Tests;

public class SafeSearchHostsTests
{
    [Fact]
    public void The_block_pins_search_and_leaves_other_sites_alone()
    {
        var block = SafeSearchHosts.Render(null);

        Assert.Contains("216.239.38.120 www.google.com", block, StringComparison.Ordinal);
        Assert.Contains("216.239.38.120 google.com.sg", block, StringComparison.Ordinal);
        Assert.Contains("216.239.38.120 www.google.com.sg", block, StringComparison.Ordinal);
        Assert.Contains("216.239.38.120 www.youtube.com", block, StringComparison.Ordinal);
        Assert.Contains("216.239.38.120 m.youtube.com", block, StringComparison.Ordinal);
        Assert.Contains("216.239.38.120 youtube.googleapis.com", block, StringComparison.Ordinal);
        Assert.Contains("216.239.38.120 youtubei.googleapis.com", block, StringComparison.Ordinal);
        Assert.Contains("216.239.38.120 www.youtube-nocookie.com", block, StringComparison.Ordinal);
        Assert.DoesNotContain("216.239.38.119", block, StringComparison.Ordinal);
        Assert.Contains("150.171.27.16 www.bing.com", block, StringComparison.Ordinal);
        Assert.DoesNotContain("meta.ai", block, StringComparison.Ordinal);
        Assert.DoesNotContain("googlevideo.com", block, StringComparison.Ordinal);
        Assert.DoesNotContain("mail.google.com", block, StringComparison.Ordinal);
        Assert.False(SafeSearchHosts.Includes("meta.ai"));
        Assert.False(SafeSearchHosts.Includes("googlevideo.com"));
    }

    [Fact]
    public void Resolved_addresses_replace_the_fallback()
    {
        var block = SafeSearchHosts.Render(new Dictionary<string, IReadOnlyList<string>>
        {
            [SafeSearchHosts.GoogleTarget] = ["203.0.113.10"],
            [SafeSearchHosts.YouTubeStrictTarget] = ["203.0.113.20"],
            [SafeSearchHosts.BingTarget] = ["203.0.113.30"],
        });

        Assert.Contains("203.0.113.10 www.google.com", block, StringComparison.Ordinal);
        Assert.Contains("203.0.113.20 www.youtube.com", block, StringComparison.Ordinal);
        Assert.Contains("203.0.113.30 www.bing.com", block, StringComparison.Ordinal);
        Assert.DoesNotContain("216.239.38.120 www.google.com", block, StringComparison.Ordinal);
    }

    [Fact]
    public void Merge_keeps_other_lines_and_remove_drops_only_the_block()
    {
        var original = "127.0.0.1 localhost\n1.2.3.4 meta.ai\n";
        var merged = SafeSearchHosts.Merge(original, SafeSearchHosts.Render(null));
        var again = SafeSearchHosts.Merge(merged, SafeSearchHosts.Render(null));

        Assert.Contains("1.2.3.4 meta.ai", merged, StringComparison.Ordinal);
        Assert.Equal(1, Count(merged, "# Focus SafeSearch begin"));
        Assert.Equal(merged, again);
        Assert.Equal("127.0.0.1 localhost\n1.2.3.4 meta.ai", SafeSearchHosts.Remove(merged));
    }

    [Fact]
    public void An_upgrade_replaces_strict_youtube_lines()
    {
        var older = """
            127.0.0.1 localhost
            # Focus SafeSearch begin
            216.239.38.120 www.google.com # Focus SafeSearch
            216.239.38.120 www.youtube.com # Focus SafeSearch
            216.239.38.120 m.youtube.com # Focus SafeSearch
            216.239.38.120 youtube.googleapis.com # Focus SafeSearch
            216.239.38.120 youtubei.googleapis.com # Focus SafeSearch
            150.171.27.16 www.bing.com # Focus SafeSearch
            # Focus SafeSearch end
            216.239.38.120 www.youtube-nocookie.com # Focus SafeSearch
            """;

        var merged = SafeSearchHosts.Merge(older, SafeSearchHosts.Render(null, YouTubeRestriction.Moderate));

        Assert.Contains("216.239.38.120 www.google.com", merged, StringComparison.Ordinal);
        Assert.Contains("216.239.38.119 www.youtube.com", merged, StringComparison.Ordinal);
        Assert.Contains("216.239.38.119 m.youtube.com", merged, StringComparison.Ordinal);
        Assert.Contains("216.239.38.119 youtube.googleapis.com", merged, StringComparison.Ordinal);
        Assert.Contains("216.239.38.119 youtubei.googleapis.com", merged, StringComparison.Ordinal);
        Assert.Contains("216.239.38.119 www.youtube-nocookie.com", merged, StringComparison.Ordinal);
        Assert.Contains("150.171.27.16 www.bing.com", merged, StringComparison.Ordinal);
        Assert.DoesNotContain("216.239.38.120 www.youtube.com", merged, StringComparison.Ordinal);
        Assert.DoesNotContain("216.239.38.120 m.youtube.com", merged, StringComparison.Ordinal);
        Assert.DoesNotContain("restrict.youtube.com", merged, StringComparison.Ordinal);
        Assert.Equal(1, Count(merged, "# Focus SafeSearch begin"));
        Assert.Contains("127.0.0.1 localhost", merged, StringComparison.Ordinal);

        var weekday = SafeSearchHosts.Merge(merged, SafeSearchHosts.Render(null, YouTubeRestriction.Strict));
        Assert.Contains("216.239.38.120 www.youtube.com", weekday, StringComparison.Ordinal);
        Assert.Contains("216.239.38.120 www.youtube-nocookie.com", weekday, StringComparison.Ordinal);
        Assert.DoesNotContain("216.239.38.119", weekday, StringComparison.Ordinal);
        Assert.Contains("216.239.38.120 www.google.com", weekday, StringComparison.Ordinal);
        Assert.Contains("150.171.27.16 www.bing.com", weekday, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cname_answer_always_carries_addresses()
    {
        var google = System.Net.IPAddress.Parse("216.239.38.120");
        var google6 = System.Net.IPAddress.Parse("2001:4860:4802:32::78");
        var query = DnsWire.BuildQuery(0x4321, "www.google.com");
        var answer = DnsWire.Alias(query, "forcesafesearch.google.com", [google, google6]);

        Assert.NotEmpty(answer);
        Assert.Equal("forcesafesearch.google.com", DnsWire.FirstAliasTarget(answer));
        Assert.Contains(google, DnsWire.ReadAddresses(answer));
        Assert.Contains(google6, DnsWire.ReadAddresses(answer));
        Assert.True(((answer[6] << 8) | answer[7]) >= 2);

        var youtube = DnsWire.BuildQuery(0x4321, "www.youtube.com", 28);
        var youtubeAnswer = DnsWire.Alias(youtube, "restrictmoderate.youtube.com", [google, google6]);
        Assert.Contains(google6, DnsWire.ReadAddresses(youtubeAnswer));

        var youtubeA = DnsWire.BuildQuery(0x4321, "www.youtube.com");
        var moderate = System.Net.IPAddress.Parse("216.239.38.119");
        var moderateAnswer = DnsWire.Alias(
            youtubeA,
            SafeSearchHosts.YouTubeModerateTarget,
            SafeSearchHosts.KnownAddresses(SafeSearchHosts.YouTubeModerateTarget));
        Assert.Contains(moderate, DnsWire.ReadAddresses(moderateAnswer));
        Assert.DoesNotContain(google, DnsWire.ReadAddresses(moderateAnswer));
        Assert.True(((moderateAnswer[6] << 8) | moderateAnswer[7]) >= 2);

        var strictAnswer = DnsWire.Alias(
            youtubeA,
            SafeSearchHosts.YouTubeStrictTarget,
            SafeSearchHosts.KnownAddresses(SafeSearchHosts.YouTubeStrictTarget));
        Assert.Contains(google, DnsWire.ReadAddresses(strictAnswer));
        Assert.True(((strictAnswer[6] << 8) | strictAnswer[7]) >= 2);

        var bing = DnsWire.BuildQuery(0x99, "www.bing.com");
        var bingAnswer = DnsWire.Alias(bing, "strict.bing.com", SafeSearchHosts.KnownAddresses(SafeSearchHosts.BingTarget));
        Assert.Contains(System.Net.IPAddress.Parse("150.171.27.16"), DnsWire.ReadAddresses(bingAnswer));

        Assert.Empty(DnsWire.Alias(query, "forcesafesearch.google.com", []));
        Assert.Empty(DnsWire.Alias(youtube, "restrictmoderate.youtube.com", [google]));
    }

    [Fact]
    public void Meta_ai_is_not_treated_as_a_search_lock()
    {
        var result = ContentFilter.Decide("meta.ai", null, new FilterSnapshot());

        Assert.Equal(ContentAction.Allow, result.Action);
    }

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
