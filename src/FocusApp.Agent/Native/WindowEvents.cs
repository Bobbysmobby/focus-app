using System.Windows.Threading;

namespace FocusApp.Agent.Native;

internal sealed class WindowEvents : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Action _foreground;
    private readonly Action _chromeActivity;
    private readonly NativeMethods.WinEventDelegate _callback;
    private IntPtr _foregroundHook;
    private IntPtr _minimizeHook;
    private IntPtr _desktopHook;
    private IntPtr _chromeHook;
    private uint _chromePid;

    public WindowEvents(Dispatcher dispatcher, Action foreground, Action chromeActivity)
    {
        _dispatcher = dispatcher;
        _foreground = foreground;
        _chromeActivity = chromeActivity;
        _callback = OnEvent;
    }

    public void Start()
    {
        const uint flags = NativeMethods.WineventOutOfContext | NativeMethods.WineventSkipOwnProcess;
        _foregroundHook = Hook(NativeMethods.EventSystemForeground, NativeMethods.EventSystemForeground, 0, flags);
        _minimizeHook = Hook(NativeMethods.EventSystemMinimizeEnd, NativeMethods.EventSystemMinimizeEnd, 0, flags);
        _desktopHook = Hook(NativeMethods.EventSystemDesktopSwitch, NativeMethods.EventSystemDesktopSwitch, 0, flags);
    }

    public void WatchChrome(uint processId)
    {
        if (processId == 0 || processId == _chromePid)
        {
            return;
        }

        StopChrome();
        _chromePid = processId;
        _chromeHook = Hook(
            NativeMethods.EventObjectNameChange,
            NativeMethods.EventObjectNameChange,
            processId,
            NativeMethods.WineventOutOfContext | NativeMethods.WineventSkipOwnProcess);
    }

    public void StopChrome()
    {
        Unhook(ref _chromeHook);
        _chromePid = 0;
    }

    public void Dispose()
    {
        StopChrome();
        Unhook(ref _foregroundHook);
        Unhook(ref _minimizeHook);
        Unhook(ref _desktopHook);
    }

    private IntPtr Hook(uint min, uint max, uint processId, uint flags) =>
        NativeMethods.SetWinEventHook(min, max, IntPtr.Zero, _callback, processId, 0, flags);

    private void OnEvent(
        IntPtr hook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint eventThread,
        uint eventTime)
    {
        if (eventType == NativeMethods.EventObjectNameChange)
        {
            // Window-title changes are only a signal. The title text is not read.
            if (idObject != 0 || idChild != 0)
            {
                return;
            }

            _dispatcher.BeginInvoke(_chromeActivity);
            return;
        }

        _dispatcher.BeginInvoke(_foreground);
    }

    private static void Unhook(ref IntPtr hook)
    {
        if (hook == IntPtr.Zero)
        {
            return;
        }

        _ = NativeMethods.UnhookWinEvent(hook);
        hook = IntPtr.Zero;
    }
}
