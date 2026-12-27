using System.Security.AccessControl;
using System.Security.Principal;
using FocusApp.Core.Config;
using Microsoft.Win32;

namespace FocusApp.Service.Unlock;

internal static class Protection
{
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{8F4E2A91-6C3D-4B7E-9A15-2D8F0C6B4E71}_is1";

    private const string DnsRule = @"SYSTEM\CurrentControlSet\Services\Dnscache\Parameters\DnsPolicyConfig\{F0C05E00-6B3D-4B7E-9A15-2D8F0C6B4E71}";

    public static void Tighten()
    {
        Try("Focus data", () => ProtectDirectory(FocusPaths.ServiceDataDirectory, allowAdministratorsWrite: false));
        var program = Path.GetDirectoryName(Environment.ProcessPath);
        if (!string.IsNullOrWhiteSpace(program))
        {
            Try("program folder", () => ProtectDirectory(program, allowAdministratorsWrite: true));
        }

        Try("DNS rule", () => ProtectRegistry(Registry.LocalMachine, DnsRule));
        Try("browser policies", () =>
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            ProtectRegistry(hklm, @"SOFTWARE\Policies\Google\Chrome");
            ProtectRegistry(hklm, @"SOFTWARE\Policies\Microsoft\Edge");
        });
    }

    public static void RelaxForUninstall()
    {
        Try("Focus data", () => ProtectDirectory(FocusPaths.ServiceDataDirectory, allowAdministratorsWrite: true));
        var program = Path.GetDirectoryName(Environment.ProcessPath);
        if (!string.IsNullOrWhiteSpace(program))
        {
            Try("program folder", () => ProtectDirectory(program, allowAdministratorsWrite: true));
        }

        SetUninstallHidden(false);
    }

    public static void SetUninstallHidden(bool hidden)
    {
        try
        {
            using var key = Registry.LocalMachine.CreateSubKey(UninstallKey, writable: true);
            if (key is null)
            {
                return;
            }

            if (hidden)
            {
                key.SetValue("NoRemove", 1, RegistryValueKind.DWord);
            }
            else
            {
                key.DeleteValue("NoRemove", throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Could not update the uninstall entry: " + ex.Message);
        }
    }

    private static void ProtectDirectory(string path, bool allowAdministratorsWrite)
    {
        Directory.CreateDirectory(path);
        var info = new DirectoryInfo(path);
        var security = info.GetAccessControl();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (FileSystemAccessRule rule in security.GetAccessRules(true, false, typeof(SecurityIdentifier)))
        {
            security.RemoveAccessRule(rule);
        }

        Allow(security, WellKnownSidType.LocalSystemSid, FileSystemRights.FullControl);
        Allow(
            security,
            WellKnownSidType.BuiltinAdministratorsSid,
            allowAdministratorsWrite ? FileSystemRights.Modify : FileSystemRights.ReadAndExecute);
        if (allowAdministratorsWrite)
        {
            Allow(security, WellKnownSidType.BuiltinUsersSid, FileSystemRights.ReadAndExecute);
        }

        info.SetAccessControl(security);
    }

    private static void Allow(DirectorySecurity security, WellKnownSidType sid, FileSystemRights rights)
    {
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(sid, null),
            rights,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));
    }

    private static void ProtectRegistry(RegistryKey root, string path)
    {
        using var key = root.CreateSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree);
        if (key is null)
        {
            return;
        }

        var security = key.GetAccessControl();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (RegistryAccessRule rule in security.GetAccessRules(true, false, typeof(SecurityIdentifier)))
        {
            security.RemoveAccessRule(rule);
        }

        security.AddAccessRule(new RegistryAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            RegistryRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));
        security.AddAccessRule(new RegistryAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            RegistryRights.ReadKey,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));
        key.SetAccessControl(security);
    }

    private static void Try(string name, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Could not protect " + name + ": " + ex.Message);
        }
    }
}
