using System.Diagnostics;
using System.Text;
using FocusApp.Core.State;

namespace FocusApp.Agent.Native;

internal sealed record LiveWindow(IntPtr Hwnd, uint ProcessId, ForegroundSnapshot Snapshot);

/// <summary>
/// Reads the front window. Window titles are intentionally not requested.
/// </summary>
internal static class ForegroundProbe
{
    public static LiveWindow? Capture()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return null;
        }

        var root = NativeMethods.GetAncestor(hwnd, NativeMethods.GaRoot);
        if (root != IntPtr.Zero)
        {
            hwnd = root;
        }

        _ = NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0)
        {
            return null;
        }

        var path = QueryPath(pid);
        var name = FileName(path) ?? TryProcessName(pid);
        var cls = ClassName(hwnd);

        // Store apps are hosted by ApplicationFrameHost. The real process is a child window.
        if (name.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
        {
            var child = FindHostedWindow(hwnd, pid);
            if (child != IntPtr.Zero)
            {
                _ = NativeMethods.GetWindowThreadProcessId(child, out var childPid);
                if (childPid != 0)
                {
                    hwnd = child;
                    pid = childPid;
                    path = QueryPath(pid);
                    name = FileName(path) ?? TryProcessName(pid);
                    cls = ClassName(hwnd);
                }
            }
        }

        return new LiveWindow(hwnd, pid, new ForegroundSnapshot
        {
            ProcessName = string.IsNullOrWhiteSpace(name) ? "unknown" : name,
            ProcessPath = path,
            Aumid = QueryAumid(pid),
            WindowClass = cls,
            IsOwnProcess = pid == (uint)Environment.ProcessId,
        });
    }

    private static IntPtr FindHostedWindow(IntPtr root, uint hostPid)
    {
        IntPtr found = IntPtr.Zero;
        NativeMethods.EnumChildWindows(root, (child, _) =>
        {
            _ = NativeMethods.GetWindowThreadProcessId(child, out var childPid);
            if (childPid == 0 || childPid == hostPid)
            {
                return true;
            }

            found = child;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    private static string? QueryPath(uint pid)
    {
        var handle = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var buffer = new StringBuilder(1024);
            var size = (uint)buffer.Capacity;
            return NativeMethods.QueryFullProcessImageName(handle, 0, buffer, ref size)
                ? buffer.ToString()
                : null;
        }
        finally
        {
            _ = NativeMethods.CloseHandle(handle);
        }
    }

    private static string? QueryAumid(uint pid)
    {
        var handle = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            uint length = 1024;
            var buffer = new StringBuilder((int)length);
            var result = NativeMethods.GetApplicationUserModelId(handle, ref length, buffer);
            return result == 0 ? buffer.ToString() : null;
        }
        finally
        {
            _ = NativeMethods.CloseHandle(handle);
        }
    }

    private static string ClassName(IntPtr hwnd)
    {
        var buffer = new StringBuilder(256);
        var length = NativeMethods.GetClassName(hwnd, buffer, buffer.Capacity);
        return length > 0 ? buffer.ToString() : "";
    }

    private static string? FileName(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(path);
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    private static string TryProcessName(uint pid)
    {
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch
        {
            return "unknown";
        }
    }
}
