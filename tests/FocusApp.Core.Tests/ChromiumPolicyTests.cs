using FocusApp.Core.Content;

namespace FocusApp.Core.Tests;

public class ChromiumPolicyTests
{
    [Fact]
    public void Incognito_is_disabled_with_the_value_chrome_reads()
    {
        Assert.Equal(1, ChromiumPolicy.IncognitoDisabled);
        Assert.Equal("IncognitoModeAvailability", ChromiumPolicy.IncognitoModeAvailability);
        Assert.Equal(@"SOFTWARE\Policies\Google\Chrome", ChromiumPolicy.ChromeKey);
        Assert.Equal(@"SOFTWARE\Policies\Mozilla\Firefox", ChromiumPolicy.FirefoxKey);
        Assert.Equal(0, ChromiumPolicy.GuestDisabled);
        Assert.Equal("off", ChromiumPolicy.DnsOverHttpsOff);
        Assert.Equal(1, ChromiumPolicy.SafeSearchOn);
    }

    [Fact]
    public void Youtube_restrict_stays_moderate_only_when_asked()
    {
        Assert.Equal(1, YouTubeSchedule.PolicyValue(YouTubeRestriction.Moderate));
        Assert.Equal(2, YouTubeSchedule.PolicyValue(YouTubeRestriction.Strict));
    }

    [Fact]
    public void Short_videos_url_blocklist_covers_google_country_search_and_leaves_normal_search_open()
    {
        Assert.Equal("URLBlocklist", ChromiumPolicy.UrlBlocklist);
        Assert.Equal(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist", ChromiumPolicy.ChromeUrlBlocklistKey);
        Assert.Equal(@"SOFTWARE\Policies\Microsoft\Edge\URLBlocklist", ChromiumPolicy.EdgeUrlBlocklistKey);

        var entries = ChromiumPolicy.UrlBlocklistEntries;
        Assert.Contains("*/search?udm=39", entries);
        Assert.Contains("*/search?udm=short_vids", entries);
        Assert.Contains("google.com/search?udm=39", entries);
        Assert.Contains("google.com/search?udm=short_vids", entries);
        Assert.Contains("google.com.sg/search?udm=39", entries);
        Assert.Contains("google.com.sg/search?udm=short_vids", entries);
        Assert.Contains("*/search@udm=39", entries);
        Assert.Contains("*/search@udm=short_vids", entries);

        Assert.DoesNotContain("google.com/search", entries);
        Assert.DoesNotContain("google.com.sg/search", entries);
        Assert.DoesNotContain("*/search", entries);
        Assert.DoesNotContain("google.com", entries);
        Assert.All(entries, entry => Assert.Contains("udm=", entry, StringComparison.Ordinal));

        Assert.Equal(entries.Count, ChromiumPolicy.UrlBlocklistValues.Count);
        Assert.Equal("1", ChromiumPolicy.UrlBlocklistValues[0].Key);
        Assert.Equal(entries[0], ChromiumPolicy.UrlBlocklistValues[0].Value);
        Assert.Equal(entries.Count.ToString(), ChromiumPolicy.UrlBlocklistValues[^1].Key);
        Assert.Equal(1, ChromiumPolicy.IncognitoDisabled);
    }
}
