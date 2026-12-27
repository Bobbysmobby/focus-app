using System.Runtime.InteropServices;

namespace FocusApp.Service.Native;

/// <summary>
/// LocalSystem already holds these privileges, but they start disabled on the token.
/// </summary>
internal static class TokenPrivileges
{
    private const uint TokenAdjustPrivileges = 0x0020;
    private const uint TokenQuery = 0x0008;
    private const uint SePrivilegeEnabled = 0x00000002;

    public static void EnableForRegistryRepair()
    {
        Enable("SeTakeOwnershipPrivilege");
        Enable("SeRestorePrivilege");
        Enable("SeBackupPrivilege");
    }

    private static void Enable(string name)
    {
        var process = GetCurrentProcess();
        if (!OpenProcessToken(process, TokenAdjustPrivileges | TokenQuery, out var token))
        {
            return;
        }

        try
        {
            if (!LookupPrivilegeValue(null, name, out var luid))
            {
                return;
            }

            var privileges = new TokenPrivilegesState
            {
                PrivilegeCount = 1,
                Luid = luid,
                Attributes = SePrivilegeEnabled,
            };
            _ = AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero);
        }
        finally
        {
            _ = CloseHandle(token);
        }
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool LookupPrivilegeValue(string? system, string name, out Luid luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(
        IntPtr token,
        bool disableAll,
        ref TokenPrivilegesState newState,
        int bufferLength,
        IntPtr previous,
        IntPtr returnLength);

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenPrivilegesState
    {
        public uint PrivilegeCount;
        public Luid Luid;
        public uint Attributes;
    }
}
