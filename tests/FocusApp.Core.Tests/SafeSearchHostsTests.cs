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
            [SafeSearchHosts.YouTubeTarget] = ["203.0.113.20"],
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
