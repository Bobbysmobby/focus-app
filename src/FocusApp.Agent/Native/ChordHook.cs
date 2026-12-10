using System.Runtime.InteropServices;
using System.Windows.Threading;
using FocusApp.Core.Policy;

namespace FocusApp.Agent.Native;

internal sealed class ChordHook : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Func<(int Primary, int Secondary)> _keys;
    private readonly Action _fired;
    private readonly Action<int, int> _recorded;
    private readonly NativeMethods.LowLevelKeyboardProc _callback;
    private readonly HashSet<int> _held = [];
    private IntPtr _hook;
    private bool _recording;
    private bool _armed = true;
    private int _first;

    public ChordHook(
        Dispatcher dispatcher,
        Func<(int Primary, int Secondary)> keys,
        Action fired,
        Action<int, int> recorded)
    {
        _dispatcher = dispatcher;
        _keys = keys;
        _fired = fired;
        _recorded = recorded;
        _callback = OnHook;
    }

    public bool Installed => _hook != IntPtr.Zero;

    public void Start()
    {
        if (_hook != IntPtr.Zero)
        {
            return;
        }

        _hook = NativeMethods.SetWindowsHookEx(NativeMethods.WhKeyboardLl, _callback, IntPtr.Zero, 0);
    }

    public void SetRecording(bool recording)
    {
        _recording = recording;
        _held.Clear();
        _armed = true;
    }

    public void Dispose()
    {
        if (_hook == IntPtr.Zero)
        {
            return;
        }

        _ = NativeMethods.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    private IntPtr OnHook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var info = Marshal.PtrToStructure<NativeMethods.KeyboardHook>(lParam);
            var message = wParam.ToInt32();
            var down = message is NativeMethods.WmKeyDown or NativeMethods.WmSysKeyDown;
            var up = message is NativeMethods.WmKeyUp or NativeMethods.WmSysKeyUp;
            var injected = (info.Flags & NativeMethods.LlkfInjected) != 0;
            var key = (int)info.VirtualKey;
            if (!injected && (down || up) && ChordKeys.IsModifier(key))
            {
                if (_recording)
                {
                    TrackRecording(key, down);
                }
                else
                {
                    TrackChord(key, down);
                }
            }
        }

        return NativeMethods.CallNextHookEx(_hook, code, wParam, lParam);
    }

    private void TrackRecording(int key, bool down)
    {
        if (!down)
        {
            _held.Remove(key);
            return;
        }

        if (!_held.Add(key))
        {
            return;
        }

        if (_held.Count == 1)
        {
            _first = key;
        }

        if (_held.Count < 2)
        {
            return;
        }

        var second = key;
        var first = _first;
        _recording = false;
        _held.Clear();
        _dispatcher.BeginInvoke(() => _recorded(first, second));
    }

    private void TrackChord(int key, bool down)
    {
        var (primary, secondary) = _keys();
        if (key != primary && key != secondary)
        {
            return;
        }

        if (!down)
        {
            _held.Remove(key);
            if (!_held.Contains(primary) || !_held.Contains(secondary))
            {
                _armed = true;
            }

            return;
        }

        _held.Add(key);
        if (!_armed || !_held.Contains(primary) || !_held.Contains(secondary))
        {
            return;
        }

        _armed = false;
        _dispatcher.BeginInvoke(_fired);
    }
}
