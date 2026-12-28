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

    public const string UrlBlocklist = "URLBlocklist";

    public const string ChromeUrlBlocklistKey = ChromeKey + @"\URLBlocklist";
    public const string EdgeUrlBlocklistKey = EdgeKey + @"\URLBlocklist";

    /// <summary>
    /// Google Search "Short videos" uses udm=39 or udm=short_vids.
    /// Chromium accepts ?query in examples and @query in the filter grammar, so both are written.
    /// Normal /search without those parameters is not listed.
    /// </summary>
    public static IReadOnlyList<string> UrlBlocklistEntries { get; } =
    [
        "*/search?udm=39",
        "*/search?udm=short_vids",
        "google.com/search?udm=39",
        "google.com/search?udm=short_vids",
        "google.com.sg/search?udm=39",
        "google.com.sg/search?udm=short_vids",
        "*/search@udm=39",
        "*/search@udm=short_vids",
        "google.com/search@udm=39",
        "google.com/search@udm=short_vids",
        "google.com.sg/search@udm=39",
        "google.com.sg/search@udm=short_vids",
    ];

    public static IReadOnlyList<KeyValuePair<string, string>> UrlBlocklistValues { get; } =
        UrlBlocklistEntries
            .Select((entry, index) => new KeyValuePair<string, string>((index + 1).ToString(), entry))
            .ToArray();
}
