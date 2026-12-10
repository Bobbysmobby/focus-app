using FocusApp.Core.Config;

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
            File.Copy(hosts, FocusPaths.HostsSnapshotFile, overwrite: false);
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

            var current = File.ReadAllBytes(hosts);
            var snapshot = File.ReadAllBytes(FocusPaths.HostsSnapshotFile);
            if (current.AsSpan().SequenceEqual(snapshot))
            {
                return;
            }

            File.WriteAllBytes(hosts, snapshot);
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
