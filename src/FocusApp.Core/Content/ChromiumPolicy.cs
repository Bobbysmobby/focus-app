namespace FocusApp.Core.Content;

/// <summary>
/// Chrome and Edge policy values. IncognitoModeAvailability 1 turns Incognito off,
/// including the taskbar jump list, Ctrl+Shift+N, and --incognito.
/// </summary>
public static class ChromiumPolicy
{
    public const string ChromeKey = @"SOFTWARE\Policies\Google\Chrome";
    public const string EdgeKey = @"SOFTWARE\Policies\Microsoft\Edge";
    public const string FirefoxKey = @"SOFTWARE\Policies\Mozilla\Firefox";

    public const string DnsOverHttpsMode = "DnsOverHttpsMode";
    public const string DnsOverHttpsOff = "off";

    public const string IncognitoModeAvailability = "IncognitoModeAvailability";
    public const int IncognitoDisabled = 1;

    public const string IncognitoModeUrlAllowlist = "IncognitoModeUrlAllowlist";

    public const string BrowserGuestModeEnabled = "BrowserGuestModeEnabled";
    public const int GuestDisabled = 0;

    public const string ForceGoogleSafeSearch = "ForceGoogleSafeSearch";
    public const int SafeSearchOn = 1;

    public const string ForceYouTubeRestrict = "ForceYouTubeRestrict";
}
