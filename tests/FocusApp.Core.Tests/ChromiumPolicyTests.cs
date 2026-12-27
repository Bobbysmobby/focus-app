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
}
