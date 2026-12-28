using System.Security;
using FocusApp.Core.Content;
using Microsoft.Win32;

namespace FocusApp.Service.Content;

/// <summary>
/// Chrome and Edge policies apply on a normal Windows 11 Pro PC with no work account.
/// Values are written to the 64-bit HKLM policy keys that 64-bit Chrome reads.
/// Firefox is best-effort: its policy format is less consistent.
/// The signed-in user must be able to read these keys, or Chrome ignores the policies.
/// </summary>
internal static class BrowserPolicies
{
    public static void Apply(YouTubeRestriction youtube)
    {
        try
        {
            WriteChromium(ChromiumPolicy.ChromeKey, youtube);
            WriteChromium(ChromiumPolicy.EdgeKey, youtube);
            WriteFirefox();
            BrowserPolicyAclRepair.RepairAll();
            if (!IncognitoIsDisabled())
            {
                ServiceLog.Write("Chrome Incognito policy did not stay written.");
            }

            if (!ChromePolicyIsReadable())
            {
                ServiceLog.Write("Chrome cannot read IncognitoModeAvailability because the policy key permissions are wrong.");
            }
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Browser policies could not be written: " + ex.Message);
        }
    }

    private static void WriteChromium(string path, YouTubeRestriction youtube)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = OpenWritable(root, path);
        key.SetValue(ChromiumPolicy.DnsOverHttpsMode, ChromiumPolicy.DnsOverHttpsOff, RegistryValueKind.String);
        key.SetValue(ChromiumPolicy.IncognitoModeAvailability, ChromiumPolicy.IncognitoDisabled, RegistryValueKind.DWord);
        key.DeleteValue(ChromiumPolicy.IncognitoModeUrlAllowlist, throwOnMissingValue: false);
        key.SetValue(ChromiumPolicy.BrowserGuestModeEnabled, ChromiumPolicy.GuestDisabled, RegistryValueKind.DWord);
        key.SetValue(ChromiumPolicy.ForceGoogleSafeSearch, ChromiumPolicy.SafeSearchOn, RegistryValueKind.DWord);
        key.SetValue(ChromiumPolicy.ForceYouTubeRestrict, YouTubeSchedule.PolicyValue(youtube), RegistryValueKind.DWord);
        WriteUrlBlocklist(root, path);
        BrowserPolicyAclRepair.RepairKey(root, path);
        BrowserPolicyAclRepair.RepairKey(root, path + @"\" + ChromiumPolicy.UrlBlocklist);
    }

    private static void WriteUrlBlocklist(RegistryKey root, string browserPath)
    {
        using var list = OpenWritable(root, browserPath + @"\" + ChromiumPolicy.UrlBlocklist);
        foreach (var (name, value) in ChromiumPolicy.UrlBlocklistValues)
        {
            list.SetValue(name, value, RegistryValueKind.String);
        }

        var keep = ChromiumPolicy.UrlBlocklistValues.Count;
        foreach (var name in list.GetValueNames())
        {
            if (int.TryParse(name, out var index) && (index < 1 || index > keep))
            {
                list.DeleteValue(name, throwOnMissingValue: false);
            }
        }
    }

    private static void WriteFirefox()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = OpenWritable(root, ChromiumPolicy.FirefoxKey);
        key.SetValue("DisablePrivateBrowsing", 1, RegistryValueKind.DWord);
        using var doh = key.CreateSubKey("DNSOverHTTPS", RegistryKeyPermissionCheck.ReadWriteSubTree);
        doh?.SetValue("Enabled", 0, RegistryValueKind.DWord);
        doh?.SetValue("Locked", 1, RegistryValueKind.DWord);
        BrowserPolicyAclRepair.RepairKey(root, ChromiumPolicy.FirefoxKey);
    }

    private static bool IncognitoIsDisabled()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = root.OpenSubKey(ChromiumPolicy.ChromeKey, writable: false);
        return key?.GetValue(ChromiumPolicy.IncognitoModeAvailability) is int value
            && value == ChromiumPolicy.IncognitoDisabled;
    }

    private static bool ChromePolicyIsReadable()
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = root.OpenSubKey(ChromiumPolicy.ChromeKey, writable: false);
            return key is not null && BrowserPolicyAclRepair.UsersCanRead(key);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Chrome policy key readability could not be checked: " + ex.Message);
            return false;
        }
    }

    private static RegistryKey OpenWritable(RegistryKey root, string path)
    {
        try
        {
            var opened = root.CreateSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree);
            if (opened is not null)
            {
                return opened;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            ServiceLog.Write("Browser policy key was not writable. Focus will open it again.");
        }

        BrowserPolicyAclRepair.RepairKey(root, path);
        var retry = root.CreateSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree);
        return retry ?? throw new InvalidOperationException("The browser policy key could not be opened.");
    }
}
