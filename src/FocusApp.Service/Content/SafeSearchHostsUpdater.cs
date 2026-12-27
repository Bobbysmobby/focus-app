using System.Security.AccessControl;
using System.Security.Principal;
using FocusApp.Core.Content;
using FocusApp.Service.Update;

namespace FocusApp.Service.Content;

/// <summary>
/// Writes the SafeSearch hosts block and puts it back if the file changes.
/// The block stays when the DNS filter fails open. Uninstall removes only this block.
/// </summary>
public static class SafeSearchHostsUpdater
{
    private static readonly object Gate = new();
    private static Dictionary<string, IReadOnlyList<string>> _addresses = Fallback();
    private static DateTime _refreshAt = DateTime.MinValue;

    public static void Ensure(YouTubeRestriction youtube, bool videosBlocked = false)
    {
        try
        {
            RefreshAddresses();
            var path = HostsPath();
            var current = File.Exists(path) ? File.ReadAllText(path) : "";
            var block = SafeSearchHosts.Render(_addresses, youtube, videosBlocked);
            var merged = ToWindows(SafeSearchHosts.Merge(current, block));
            if (!string.Equals(Normalize(current), Normalize(merged), StringComparison.Ordinal))
            {
                File.WriteAllText(path, merged);
                ServiceLog.Write("SafeSearch hosts were written. Search stays locked if the DNS filter steps aside.");
            }

            Protect(path);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("SafeSearch hosts could not be written: " + ex.Message);
        }
    }

    public static void Remove()
    {
        try
        {
            var path = HostsPath();
            if (!File.Exists(path))
            {
                return;
            }

            var current = File.ReadAllText(path);
            var bare = ToWindows(SafeSearchHosts.Remove(current));
            if (!string.Equals(Normalize(current), Normalize(bare), StringComparison.Ordinal))
            {
                try
                {
                    File.WriteAllText(path, bare.Length == 0 ? "" : bare);
                }
                catch (UnauthorizedAccessException)
                {
                    AllowWrite(path);
                    File.WriteAllText(path, bare.Length == 0 ? "" : bare);
                }

                ServiceLog.Write("SafeSearch hosts were removed.");
            }
        }
        catch (Exception ex)
        {
            ServiceLog.Write("SafeSearch hosts could not be removed: " + ex.Message);
        }
    }

    private static void RefreshAddresses()
    {
        lock (Gate)
        {
            if (DateTime.UtcNow < _refreshAt && _addresses.Count > 0)
            {
                return;
            }
        }

        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var tasks = SafeSearchHosts.Targets.Select(target => Resolve(target, cancel.Token)).ToArray();
        try
        {
            Task.WaitAll(tasks, TimeSpan.FromSeconds(8));
        }
        catch
        {
            // Missing answers use the compiled addresses.
        }

        var next = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var task in tasks)
        {
            if (task.IsCompletedSuccessfully && task.Result.Address is { Length: > 0 } address)
            {
                next[task.Result.Target] = [address];
            }
        }

        foreach (var target in SafeSearchHosts.Targets)
        {
            if (!next.ContainsKey(target))
            {
                next[target] = SafeSearchHosts.FallbackAddresses[target];
            }
        }

        lock (Gate)
        {
            _addresses = next;
            _refreshAt = DateTime.UtcNow.AddMinutes(30);
        }
    }

    private static async Task<(string Target, string? Address)> Resolve(string target, CancellationToken cancel)
    {
        try
        {
            var address = await DirectDns.Resolve(target, cancel);
            return (target, address?.ToString());
        }
        catch
        {
            return (target, null);
        }
    }

    private static Dictionary<string, IReadOnlyList<string>> Fallback() =>
        SafeSearchHosts.FallbackAddresses.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<string>)pair.Value,
            StringComparer.Ordinal);

    private static void Protect(string path)
    {
        try
        {
            var info = new FileInfo(path);
            var security = info.GetAccessControl();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, false, typeof(SecurityIdentifier)))
            {
                security.RemoveAccessRule(rule);
            }

            void Allow(WellKnownSidType sid, FileSystemRights rights) =>
                security.AddAccessRule(new FileSystemAccessRule(
                    new SecurityIdentifier(sid, null),
                    rights,
                    AccessControlType.Allow));

            Allow(WellKnownSidType.LocalSystemSid, FileSystemRights.FullControl);
            Allow(WellKnownSidType.BuiltinAdministratorsSid, FileSystemRights.Read);
            Allow(WellKnownSidType.BuiltinUsersSid, FileSystemRights.Read);
            info.SetAccessControl(security);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("The hosts file could not be locked: " + ex.Message);
        }
    }

    private static void AllowWrite(string path)
    {
        var info = new FileInfo(path);
        var security = info.GetAccessControl();
        var admin = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        security.SetOwner(admin);
        info.SetAccessControl(security);
        security = info.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(admin, FileSystemRights.FullControl, AccessControlType.Allow));
        info.SetAccessControl(security);
    }

    private static string HostsPath() =>
        Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts");

    private static string ToWindows(string text)
    {
        var unix = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        return unix.Replace("\n", "\r\n", StringComparison.Ordinal);
    }

    private static string Normalize(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
}
