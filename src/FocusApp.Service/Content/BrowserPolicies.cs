using FocusApp.Core.Content;
using Microsoft.Win32;

namespace FocusApp.Service.Content;

/// <summary>
/// Chrome and Edge policies apply on a normal Windows 11 Pro PC with no work account.
/// Firefox is best-effort: its policy format is less consistent.
/// </summary>
internal static class BrowserPolicies
{
    public static void Apply(YouTubeRestriction youtube)
    {
        try
        {
            WriteChromium(@"SOFTWARE\Policies\Google\Chrome", youtube);
            WriteChromium(@"SOFTWARE\Policies\Microsoft\Edge", youtube);
            WriteFirefox();
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Browser policies could not be written: " + ex.Message);
        }
    }

    private static void WriteChromium(string path, YouTubeRestriction youtube)
    {
        using var key = Registry.LocalMachine.CreateSubKey(path, writable: true);
        if (key is null)
        {
            return;
        }

        key.SetValue("DnsOverHttpsMode", "off", RegistryValueKind.String);
        key.SetValue("IncognitoModeAvailability", 1, RegistryValueKind.DWord);
        key.SetValue("BrowserGuestModeEnabled", 0, RegistryValueKind.DWord);
        key.SetValue("ForceGoogleSafeSearch", 1, RegistryValueKind.DWord);
        key.SetValue("ForceYouTubeRestrict", YouTubeSchedule.PolicyValue(youtube), RegistryValueKind.DWord);
    }

    private static void WriteFirefox()
    {
        using var key = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Mozilla\Firefox", writable: true);
        if (key is null)
        {
            return;
        }

        key.SetValue("DisablePrivateBrowsing", 1, RegistryValueKind.DWord);
        using var doh = key.CreateSubKey("DNSOverHTTPS");
        doh?.SetValue("Enabled", 0, RegistryValueKind.DWord);
        doh?.SetValue("Locked", 1, RegistryValueKind.DWord);
    }
}
