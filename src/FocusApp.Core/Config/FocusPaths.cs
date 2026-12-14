namespace FocusApp.Core.Config;

public static class FocusPaths
{
    public static string PolicyFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Focus",
        "policy.json");

    public static string LogDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Focus",
        "logs");

    public static string ServicePolicyFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "Focus",
        "policy.json");

    public static string ServiceLogDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "Focus",
        "logs");

    public static string ServiceDataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "Focus");

    public static string ListCacheFile => Path.Combine(ServiceDataDirectory, "lists", "cache.txt");

    public static string DnsBackupFile => Path.Combine(ServiceDataDirectory, "dns-backup.json");

    public static string UnlockFile => Path.Combine(ServiceDataDirectory, "unlock.json");

    public static string HostsSnapshotFile => Path.Combine(ServiceDataDirectory, "hosts.snapshot");

    public static string UpdateDirectory => Path.Combine(ServiceDataDirectory, "updates");

    public static string UpdateNoticeFile => Path.Combine(ServiceDataDirectory, "update-notice.txt");

    public static string UninstallFlag => Path.Combine(ServiceDataDirectory, "uninstalling");
}
