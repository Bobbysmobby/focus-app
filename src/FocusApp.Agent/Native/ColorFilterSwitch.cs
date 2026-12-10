using System.Diagnostics;
using Microsoft.Win32;
using FocusApp.Core.Grayscale;
using FocusApp.Core.Policy;

namespace FocusApp.Agent.Native;

internal sealed class ColorFilterSwitch : IGrayscaleSwitch, IDisposable
{
    private const string KeyPath = @"Software\Microsoft\ColorFiltering";
    private readonly int _originalActive;
    private readonly int _originalFilterType;
    private readonly bool _existed;
    private RegistryWatch? _watch;

    public ColorFilterSwitch()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: false);
            if (key is null)
            {
                return;
            }

            _existed = true;
            _originalActive = key.GetValue("Active") is int active ? active : 0;
            _originalFilterType = key.GetValue("FilterType") is int type ? type : 0;
        }
        catch
        {
            // If the snapshot fails, quitting leaves the filter off rather than guessing.
        }
    }

    public GrayscaleBackendKind Kind => GrayscaleBackendKind.ColorFilters;

    public GrayscaleApplyResult Apply(bool grayscale)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            Write(grayscale ? 1 : 0, filterType: 0);
            var started = RunAtBroker();
            watch.Stop();
            return new GrayscaleApplyResult(started, watch.Elapsed, started ? null : "atbroker.exe could not be started.");
        }
        catch (Exception ex)
        {
            watch.Stop();
            return new GrayscaleApplyResult(false, watch.Elapsed, ex.Message);
        }
    }

    public bool TryReadIsGrayscale(out bool grayscale)
    {
        grayscale = false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: false);
            if (key is null)
            {
                return true;
            }

            var active = key.GetValue("Active") is int value && value == 1;
            var type = key.GetValue("FilterType") is int filter ? filter : 0;
            grayscale = active && type == 0;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void RestoreOriginal()
    {
        if (!_existed)
        {
            Write(active: 0, filterType: 0);
        }
        else
        {
            Write(_originalActive, _originalFilterType);
        }

        _ = RunAtBroker();
    }

    public void Watch(Action changed) => _watch = new RegistryWatch(changed);

    public void Dispose() => _watch?.Dispose();

    private static void Write(int active, int filterType)
    {
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true)
            ?? throw new InvalidOperationException("The colour filter setting could not be opened.");
        key.SetValue("Active", active, RegistryValueKind.DWord);
        key.SetValue("FilterType", filterType, RegistryValueKind.DWord);
        key.SetValue("HotkeyEnabled", 0, RegistryValueKind.DWord);
    }

    public void LockHotkey()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true);
            if (key is null)
            {
                return;
            }

            if (key.GetValue("HotkeyEnabled") is int enabled && enabled == 0)
            {
                return;
            }

            key.SetValue("HotkeyEnabled", 0, RegistryValueKind.DWord);
        }
        catch
        {
            // The colour filter can still be put back by the registry watch.
        }
    }

    private static bool RunAtBroker()
    {
        var path = Path.Combine(Environment.SystemDirectory, "atbroker.exe");
        if (!File.Exists(path))
        {
            return false;
        }

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = path,
                Arguments = "/colorfiltershortcut /resettransferkeys",
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };
        if (!process.Start())
        {
            return false;
        }

        // atbroker usually exits at once. Cap the wait so a stuck helper cannot freeze Focus.
        _ = process.WaitForExit(2000);
        return true;
    }

    private sealed class RegistryWatch : IDisposable
    {
        private readonly Action _changed;
        private readonly Thread _thread;
        private volatile bool _stop;

        public RegistryWatch(Action changed)
        {
            _changed = changed;
            _thread = new Thread(Loop)
            {
                IsBackground = true,
                Name = "Focus-ColorFilterWatch",
            };
            _thread.Start();
        }

        public void Dispose() => _stop = true;

        private void Loop()
        {
            while (!_stop)
            {
                try
                {
                    using var key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: false);
                    if (key is null)
                    {
                        Thread.Sleep(1000);
                        continue;
                    }

                    using var signal = new ManualResetEvent(false);
                    var result = NativeMethods.RegNotifyChangeKeyValue(
                        key.Handle,
                        watchSubtree: false,
                        NativeMethods.RegNotifyChangeLastSet,
                        signal.SafeWaitHandle,
                        asynchronous: true);
                    if (result != 0)
                    {
                        Thread.Sleep(1000);
                        continue;
                    }

                    while (!_stop && !signal.WaitOne(500))
                    {
                    }

                    if (!_stop)
                    {
                        _changed();
                    }
                }
                catch
                {
                    Thread.Sleep(1000);
                }
            }
        }
    }
}
