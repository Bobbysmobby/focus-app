using System.Security.AccessControl;
using System.Security.Principal;
using FocusApp.Core.Content;
using FocusApp.Service.Native;
using Microsoft.Win32;

namespace FocusApp.Service.Content;

/// <summary>
/// Makes browser policy keys readable by Chrome, Edge, and Firefox.
/// Focus still writes the values as LocalSystem. Users can read, not write.
/// </summary>
internal static class BrowserPolicyAclRepair
{
    private static readonly RegistryRights RepairRights =
        RegistryRights.ReadKey
        | RegistryRights.WriteKey
        | RegistryRights.ChangePermissions
        | RegistryRights.TakeOwnership;

    public static void RepairAll()
    {
        RepairView(RegistryView.Registry64, createMissing: true);
        RepairExistingChrome32();
        RepairExistingIfPresent(RegistryView.Registry32, ChromiumPolicy.EdgeKey);
        RepairExistingIfPresent(RegistryView.Registry32, ChromiumPolicy.EdgeUrlBlocklistKey);
        RepairExistingIfPresent(RegistryView.Registry32, ChromiumPolicy.FirefoxKey);
    }

    public static void RepairKey(RegistryKey root, string path)
    {
        TokenPrivileges.EnableForRegistryRepair();
        using var key = OpenForRepair(root, path);
        if (key is null)
        {
            ServiceLog.Write("Browser policy key permissions could not be opened: " + path);
            return;
        }

        ApplyNormalizedAcl(key, path);
        if (!UsersCanRead(key))
        {
            ServiceLog.Write("Browser policy key is still not readable by the signed-in user: " + path);
        }
    }

    public static bool UsersCanRead(RegistryKey key)
    {
        try
        {
            var security = key.GetAccessControl(AccessControlSections.Access);
            var rules = ReadRules(security);
            var inheritanceEnabled = !security.AreAccessRulesProtected;
            return BrowserPolicyAcl.IsNormalized(rules, inheritanceEnabled);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Browser policy key permissions could not be read: " + ex.Message);
            return false;
        }
    }

    private static void RepairView(RegistryView view, bool createMissing)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
        foreach (var path in BrowserPolicyAcl.PolicyKeys)
        {
            try
            {
                if (!createMissing && root.OpenSubKey(path, writable: false) is null)
                {
                    continue;
                }

                RepairKey(root, path);
            }
            catch (Exception ex)
            {
                ServiceLog.Write("Browser policy key permissions could not be repaired (" + path + "): " + ex.Message);
            }
        }
    }

    private static void RepairExistingChrome32()
    {
        RepairExistingIfPresent(RegistryView.Registry32, ChromiumPolicy.ChromeKey);
        RepairExistingIfPresent(RegistryView.Registry32, ChromiumPolicy.ChromeUrlBlocklistKey);
    }

    private static void RepairExistingIfPresent(RegistryView view, string path)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var existing = root.OpenSubKey(path, writable: false);
            if (existing is null)
            {
                return;
            }

            RepairKey(root, path);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Browser policy key permissions could not be repaired (" + path + "): " + ex.Message);
        }
    }

    private static RegistryKey? OpenForRepair(RegistryKey root, string path)
    {
        var opened = TryOpen(root, path, RepairRights);
        if (opened is not null && CanChangePermissions(opened))
        {
            return opened;
        }

        opened?.Dispose();
        TakeOwnership(root, path);
        opened = TryOpen(root, path, RepairRights);
        if (opened is not null)
        {
            return opened;
        }

        try
        {
            return root.CreateSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Browser policy key could not be created for repair (" + path + "): " + ex.Message);
            return null;
        }
    }

    private static RegistryKey? TryOpen(RegistryKey root, string path, RegistryRights rights)
    {
        try
        {
            return root.OpenSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree, rights);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool CanChangePermissions(RegistryKey key)
    {
        try
        {
            _ = key.GetAccessControl(AccessControlSections.Access);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void TakeOwnership(RegistryKey root, string path)
    {
        try
        {
            using var key = TryOpen(
                root,
                path,
                RegistryRights.TakeOwnership | RegistryRights.ReadPermissions | RegistryRights.ReadKey);
            if (key is null)
            {
                return;
            }

            var security = key.GetAccessControl(AccessControlSections.Owner);
            security.SetOwner(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null));
            key.SetAccessControl(security);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Browser policy key ownership could not be taken (" + path + "): " + ex.Message);
        }
    }

    private static void ApplyNormalizedAcl(RegistryKey key, string path)
    {
        try
        {
            var current = key.GetAccessControl(AccessControlSections.Access);
            var normalized = BrowserPolicyAcl.Normalize(ReadRules(current));

            var security = new RegistrySecurity();
            security.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
            foreach (var rule in normalized)
            {
                security.AddAccessRule(new RegistryAccessRule(
                    new SecurityIdentifier(rule.Sid),
                    (RegistryRights)rule.Rights,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    rule.Allow ? AccessControlType.Allow : AccessControlType.Deny));
            }

            key.SetAccessControl(security);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Browser policy key permissions could not be written (" + path + "): " + ex.Message);
        }
    }

    private static List<BrowserPolicyAce> ReadRules(RegistrySecurity security)
    {
        var rules = new List<BrowserPolicyAce>();
        foreach (RegistryAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            if (rule.IdentityReference is not SecurityIdentifier sid)
            {
                continue;
            }

            rules.Add(new BrowserPolicyAce(
                sid.Value,
                (int)rule.RegistryRights,
                rule.AccessControlType == AccessControlType.Allow,
                rule.IsInherited));
        }

        return rules;
    }
}
