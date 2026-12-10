using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace FocusApp.Service.Session;

/// <summary>
/// Starts Focus inside every interactive sign-in. The Run key is only a backup.
/// A second copy in the same session exits immediately, so this watches the one that stayed up
/// instead of starting another every second.
/// </summary>
internal sealed class AgentSupervisor : IDisposable
{
    private const int NotifyForAllSessions = 1;
    private const int WmQuit = 0x0012;
    private const uint CreateUnicodeEnvironment = 0x00000400;

    private readonly object _gate = new();
    private readonly Dictionary<uint, int> _pids = new();
    private readonly HashSet<uint> _loggedOff = [];
    private readonly string _exe;
    private IntPtr _window;
    private volatile bool _stopped;
    private volatile bool _paused;
    private static AgentSupervisor? _current;
    private static readonly WndProc Proc = OnMessage;

    public AgentSupervisor()
    {
        _exe = Environment.ProcessPath ?? "";
    }

    public void Start()
    {
        if (string.IsNullOrWhiteSpace(_exe) || !File.Exists(_exe))
        {
            ServiceLog.Write("Focus could not find its program file, so it cannot start at sign-in.");
            return;
        }

        _current = this;
        foreach (var session in EnumerateInteractive())
        {
            Ensure(session);
        }

        var thread = new Thread(MessageLoop)
        {
            IsBackground = true,
            Name = "Focus-Sessions",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        _ = Task.Run(Sweep);
    }

    public void PauseLaunches() => _paused = true;

    public void ResumeLaunches()
    {
        if (_stopped)
        {
            return;
        }

        _paused = false;
        foreach (var session in EnumerateInteractive())
        {
            Ensure(session);
        }
    }

    public void Dispose()
    {
        _stopped = true;
        if (_window != IntPtr.Zero)
        {
            PostMessage(_window, WmQuit, IntPtr.Zero, IntPtr.Zero);
        }
    }

    private void Sweep()
    {
        while (!_stopped)
        {
            Thread.Sleep(TimeSpan.FromSeconds(10));
            if (_stopped)
            {
                return;
            }

            foreach (var session in EnumerateInteractive())
            {
                Ensure(session);
            }
        }
    }

    private void Ensure(uint sessionId)
    {
        if (sessionId == 0)
        {
            return;
        }

        int target;
        lock (_gate)
        {
            if (_stopped || _paused || _loggedOff.Contains(sessionId))
            {
                return;
            }

            if (_pids.TryGetValue(sessionId, out var known) && IsAlive(known))
            {
                return;
            }

            var existing = FindInSession(sessionId);
            target = existing != 0 ? existing : Launch(sessionId);
            if (target == 0)
            {
                return;
            }

            _pids[sessionId] = target;
        }

        Watch(sessionId, target);
    }

    private void Watch(uint sessionId, int pid)
    {
        _ = Task.Run(() =>
        {
            var started = Environment.TickCount64;
            try
            {
                using var process = Process.GetProcessById(pid);
                process.WaitForExit();
            }
            catch
            {
                // It already left.
            }

            var life = Environment.TickCount64 - started;
            OnExit(sessionId, pid, life);
        });
    }

    private void OnExit(uint sessionId, int pid, long lifeMs)
    {
        lock (_gate)
        {
            if (_stopped || _paused || _loggedOff.Contains(sessionId))
            {
                return;
            }

            if (!_pids.TryGetValue(sessionId, out var current) || current != pid)
            {
                return;
            }

            _pids.Remove(sessionId);
        }

        if (lifeMs < 2500)
        {
            var other = FindInSession(sessionId);
            if (other != 0 && other != pid)
            {
                lock (_gate)
                {
                    _pids[sessionId] = other;
                }

                Watch(sessionId, other);
                return;
            }
        }

        Thread.Sleep(1000);
        ServiceLog.Write("Focus left a signed-in session. Starting it again.");
        Ensure(sessionId);
    }

    private int Launch(uint sessionId)
    {
        var user = IntPtr.Zero;
        var primary = IntPtr.Zero;
        var environment = IntPtr.Zero;
        try
        {
            if (!WTSQueryUserToken(sessionId, out user))
            {
                ServiceLog.Write("No signed-in token for session " + sessionId + ".");
                return 0;
            }

            if (!DuplicateTokenEx(user, 0x10000000, IntPtr.Zero, 2, 1, out primary))
            {
                ServiceLog.Write("Could not duplicate the sign-in token.");
                return 0;
            }

            CreateEnvironmentBlock(out environment, primary, false);
            var startup = new StartupInfo
            {
                cb = Marshal.SizeOf<StartupInfo>(),
                lpDesktop = "winsta0\\default",
            };
            var command = new StringBuilder("\"" + _exe + "\" --autostart", 520);
            var directory = Path.GetDirectoryName(_exe);
            if (!CreateProcessAsUser(
                    primary,
                    _exe,
                    command,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    false,
                    CreateUnicodeEnvironment,
                    environment,
                    directory,
                    ref startup,
                    out var info))
            {
                ServiceLog.Write("Could not start Focus in the signed-in session (" + Marshal.GetLastWin32Error() + ").");
                return 0;
            }

            CloseHandle(info.hThread);
            CloseHandle(info.hProcess);
            ServiceLog.Write("Focus started in the signed-in session.");
            return info.dwProcessId;
        }
        finally
        {
            if (environment != IntPtr.Zero)
            {
                DestroyEnvironmentBlock(environment);
            }

            if (primary != IntPtr.Zero)
            {
                CloseHandle(primary);
            }

            if (user != IntPtr.Zero)
            {
                CloseHandle(user);
            }
        }
    }

    private int FindInSession(uint sessionId)
    {
        var self = Environment.ProcessId;
        foreach (var process in Process.GetProcessesByName("Focus"))
        {
            try
            {
                if (process.Id == self)
                {
                    continue;
                }

                if (ProcessIdToSessionId((uint)process.Id, out var session) && session == sessionId && !process.HasExited)
                {
                    return process.Id;
                }
            }
            catch
            {
                // The process left while we were looking.
            }
            finally
            {
                process.Dispose();
            }
        }

        return 0;
    }

    private static bool IsAlive(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch
        {
            return false;
        }
    }

    private void MessageLoop()
    {
        var instance = GetModuleHandle(null);
        var cls = new WndClass
        {
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(Proc),
            hInstance = instance,
            lpszClassName = "FocusSessionHost",
        };
        RegisterClassW(ref cls);
        _window = CreateWindowExW(0, "FocusSessionHost", "Focus", 0, 0, 0, 0, 0, new IntPtr(-3), IntPtr.Zero, instance, IntPtr.Zero);
        if (_window == IntPtr.Zero || !WTSRegisterSessionNotification(_window, NotifyForAllSessions))
        {
            ServiceLog.Write("Sign-in notifications could not be registered. Focus will still check every few seconds.");
        }

        while (GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref message);
            DispatchMessage(ref message);
        }

        if (_window != IntPtr.Zero)
        {
            WTSUnRegisterSessionNotification(_window);
            DestroyWindow(_window);
            _window = IntPtr.Zero;
        }
    }

    private void OnSession(int kind, uint sessionId)
    {
        switch (kind)
        {
            case 0x1:
            case 0x3:
            case 0x5:
            case 0x8:
                lock (_gate)
                {
                    _loggedOff.Remove(sessionId);
                }

                Ensure(sessionId);
                break;
            case 0x6:
                lock (_gate)
                {
                    _loggedOff.Add(sessionId);
                    _pids.Remove(sessionId);
                }

                break;
        }
    }

    private static IntPtr OnMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == 0x02B1)
        {
            _current?.OnSession(wParam.ToInt32(), unchecked((uint)lParam.ToInt64()));
        }

        return DefWindowProc(hwnd, message, wParam, lParam);
    }

    private static List<uint> EnumerateInteractive()
    {
        var sessions = new List<uint>();
        if (!WTSEnumerateSessions(IntPtr.Zero, 0, 1, out var pointer, out var count) || pointer == IntPtr.Zero)
        {
            return sessions;
        }

        try
        {
            var size = Marshal.SizeOf<WtsSessionInfo>();
            for (var i = 0; i < count; i++)
            {
                var info = Marshal.PtrToStructure<WtsSessionInfo>(pointer + (i * size));
                if (info.State is 0 or 1 && info.SessionId != 0)
                {
                    sessions.Add(info.SessionId);
                }
            }
        }
        finally
        {
            WTSFreeMemory(pointer);
        }

        return sessions;
    }

    private delegate IntPtr WndProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClass
    {
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WtsSessionInfo
    {
        public uint SessionId;
        public IntPtr WinStation;
        public int State;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX;
        public int dwY;
        public int dwXSize;
        public int dwYSize;
        public int dwXCountChars;
        public int dwYCountChars;
        public int dwFillAttribute;
        public int dwFlags;
        public short wShowWindow;
        public short cbReserved2;
        public IntPtr lpReserved2;
        public IntPtr hStdInput;
        public IntPtr hStdOutput;
        public IntPtr hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr hProcess;
        public IntPtr hThread;
        public int dwProcessId;
        public int dwThreadId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int x;
        public int y;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? module);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern bool ProcessIdToSessionId(uint processId, out uint sessionId);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQueryUserToken(uint sessionId, out IntPtr token);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSEnumerateSessions(IntPtr server, int reserved, int version, out IntPtr info, out int count);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr memory);

    [DllImport("wtsapi32.dll")]
    private static extern bool WTSRegisterSessionNotification(IntPtr hwnd, int flags);

    [DllImport("wtsapi32.dll")]
    private static extern bool WTSUnRegisterSessionNotification(IntPtr hwnd);

    [DllImport("userenv.dll", SetLastError = true)]
    private static extern bool CreateEnvironmentBlock(out IntPtr environment, IntPtr token, bool inherit);

    [DllImport("userenv.dll")]
    private static extern bool DestroyEnvironmentBlock(IntPtr environment);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DuplicateTokenEx(
        IntPtr existing,
        uint access,
        IntPtr attributes,
        int impersonation,
        int tokenType,
        out IntPtr primary);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessAsUser(
        IntPtr token,
        string application,
        StringBuilder command,
        IntPtr processAttributes,
        IntPtr threadAttributes,
        bool inherit,
        uint flags,
        IntPtr environment,
        string? directory,
        ref StartupInfo startup,
        out ProcessInformation information);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassW(ref WndClass cls);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(
        int exStyle,
        string className,
        string windowName,
        int style,
        int x,
        int y,
        int width,
        int height,
        IntPtr parent,
        IntPtr menu,
        IntPtr instance,
        IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DefWindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out Msg message, IntPtr hwnd, uint min, uint max);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref Msg message);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref Msg message);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
}
