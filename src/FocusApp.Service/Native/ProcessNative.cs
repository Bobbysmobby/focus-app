using System.Runtime.InteropServices;
using System.Text;

namespace FocusApp.Service.Native;

internal static class ProcessNative
{
    internal const uint ProcessQueryLimitedInformation = 0x1000;
    internal const uint ProcessTerminate = 0x0001;

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool TerminateProcess(IntPtr process, uint exitCode);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref uint size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern int GetPackageFamilyName(IntPtr process, ref uint length, StringBuilder? name);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern uint QueryDosDevice(string deviceName, char[] target, uint max);

    public static bool TryKill(int processId)
    {
        if (processId <= 4)
        {
            return false;
        }

        var handle = OpenProcess(ProcessTerminate, false, (uint)processId);
        if (handle == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            return TerminateProcess(handle, 1);
        }
        finally
        {
            _ = CloseHandle(handle);
        }
    }

    public static string? QueryPath(int processId)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, (uint)processId);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var buffer = new StringBuilder(1024);
            var size = (uint)buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : null;
        }
        finally
        {
            _ = CloseHandle(handle);
        }
    }

    public static string? QueryPackageFamily(int processId)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, (uint)processId);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            uint length = 256;
            var buffer = new StringBuilder((int)length);
            var result = GetPackageFamilyName(handle, ref length, buffer);
            return result == 0 ? buffer.ToString() : null;
        }
        finally
        {
            _ = CloseHandle(handle);
        }
    }

    public static string ToDosPath(string? imageName)
    {
        if (string.IsNullOrWhiteSpace(imageName))
        {
            return "";
        }

        var text = imageName.Trim();
        if (text.Length >= 2 && text[1] == ':')
        {
            return text;
        }

        if (!text.StartsWith(@"\Device\", StringComparison.OrdinalIgnoreCase))
        {
            return text;
        }

        foreach (var drive in Environment.GetLogicalDrives())
        {
            var root = drive.TrimEnd('\\');
            var target = new char[512];
            var written = QueryDosDevice(root, target, (uint)target.Length);
            if (written == 0)
            {
                continue;
            }

            var device = new string(target, 0, Array.IndexOf(target, '\0'));
            if (device.Length == 0)
            {
                continue;
            }

            if (text.Equals(device, StringComparison.OrdinalIgnoreCase))
            {
                return root;
            }

            if (text.StartsWith(device + "\\", StringComparison.OrdinalIgnoreCase))
            {
                return root + text[device.Length..];
            }
        }

        return text;
    }
}
