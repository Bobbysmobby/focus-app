using FocusApp.Core.Config;
using FocusApp.Core.Content;

namespace FocusApp.Service.Unlock;

internal static class HostsGuard
{
    public static void EnsureSnapshot()
    {
        try
        {
            var hosts = HostsPath();
            if (!File.Exists(hosts) || File.Exists(FocusPaths.HostsSnapshotFile))
            {
                return;
            }

            Directory.CreateDirectory(FocusPaths.ServiceDataDirectory);
            var bare = SafeSearchHosts.Remove(File.ReadAllText(hosts));
            File.WriteAllText(FocusPaths.HostsSnapshotFile, bare);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Could not save the hosts file: " + ex.Message);
        }
    }

    public static void RestoreIfChanged()
    {
        try
        {
            var hosts = HostsPath();
            if (!File.Exists(hosts) || !File.Exists(FocusPaths.HostsSnapshotFile))
            {
                return;
            }

            var current = SafeSearchHosts.Remove(File.ReadAllText(hosts)).Trim();
            var snapshot = SafeSearchHosts.Remove(File.ReadAllText(FocusPaths.HostsSnapshotFile)).Trim();
            if (string.Equals(current, snapshot, StringComparison.Ordinal))
            {
                return;
            }

            File.WriteAllText(hosts, snapshot);
            ServiceLog.Write("The hosts file was changed and has been put back.");
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Could not restore the hosts file: " + ex.Message);
        }
    }

    private static string HostsPath() =>
        Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts");
}
