using System.Windows.Automation;
using System.Windows.Threading;
using FocusApp.Core.Logging;
using FocusApp.Core.Policy;
using FocusApp.Core.State;
using FocusApp.Agent;

namespace FocusApp.Agent.Native;

/// <summary>
/// Reads Chrome's address bar on a background thread and keeps only the hostname.
/// The raw address is a local variable. It is not stored, logged, or sent anywhere.
/// </summary>
internal sealed class ChromeAddressReader : IDisposable
{
    private readonly Dispatcher _ui;
    private readonly Action<ChromeLocation> _publish;
    private readonly Thread _thread;
    private Dispatcher? _sta;
    private int _generation;
    private IntPtr _hwnd;
    private AutomationElement? _omnibox;
    private AutomationPropertyChangedEventHandler? _handler;

    public ChromeAddressReader(Dispatcher ui, Action<ChromeLocation> publish)
    {
        _ui = ui;
        _publish = publish;
        using var ready = new ManualResetEventSlim(false);
        _thread = new Thread(() =>
        {
            _sta = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "Focus-ChromeAddress",
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ = ready.Wait(TimeSpan.FromSeconds(3));
    }

    public void GoBlank()
    {
        var hwnd = _hwnd;
        _sta?.BeginInvoke(() =>
        {
            try
            {
                if (_omnibox is not null && _omnibox.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern))
                {
                    ((ValuePattern)pattern).SetValue("about:blank");
                }
            }
            catch
            {
                // The address bar may already have gone away.
            }

            if (hwnd != IntPtr.Zero)
            {
                NativeMethods.PostMessage(hwnd, NativeMethods.WmKeyDown, (IntPtr)0x0D, IntPtr.Zero);
                NativeMethods.PostMessage(hwnd, NativeMethods.WmKeyUp, (IntPtr)0x0D, IntPtr.Zero);
            }
        });
    }

    public void RequestRead(IntPtr hwnd, TimeSpan delay)
    {
        var generation = Interlocked.Increment(ref _generation);
        _sta?.BeginInvoke(() => ReadAfter(hwnd, delay, generation));
    }

    public void Dispose()
    {
        try
        {
            _sta?.Invoke(Unsubscribe);
            _sta?.BeginInvokeShutdown(DispatcherPriority.Normal);
        }
        catch
        {
            // The address thread is background-only. Quitting does not wait on it.
        }
    }

    private async void ReadAfter(IntPtr hwnd, TimeSpan delay, int generation)
    {
        try
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay).ConfigureAwait(true);
            }

            if (generation != Volatile.Read(ref _generation))
            {
                return;
            }

            var location = Read(hwnd);
            _ = _ui.BeginInvoke(() => _publish(location));
        }
        catch (Exception ex)
        {
            if (generation != Volatile.Read(ref _generation))
            {
                return;
            }

            FileLog.Write("Address bar read failed: " + LogScrubber.Scrub(ex.Message));
            _ = _ui.BeginInvoke(() => _publish(ChromeLocation.Unreadable()));
        }
    }

    private ChromeLocation Read(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return ChromeLocation.Unreadable();
        }

        if (_hwnd != hwnd)
        {
            Unsubscribe();
            _hwnd = hwnd;
            _omnibox = null;
        }

        var element = CurrentOmnibox() ?? FindOmnibox(hwnd);
        if (element is null)
        {
            _omnibox = null;
            return ChromeLocation.Unreadable();
        }

        _omnibox = element;
        Subscribe(element);
        return ReadLocation(element);
    }

    private AutomationElement? CurrentOmnibox()
    {
        if (_omnibox is null)
        {
            return null;
        }

        try
        {
            _ = _omnibox.Current.ClassName;
            return _omnibox;
        }
        catch
        {
            Unsubscribe();
            _omnibox = null;
            return null;
        }
    }

    private static AutomationElement? FindOmnibox(IntPtr hwnd)
    {
        AutomationElement window;
        try
        {
            window = AutomationElement.FromHandle(hwnd);
        }
        catch
        {
            return null;
        }

        var byClass = window.FindFirst(
            TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ClassNameProperty, "OmniboxViewViews"));
        if (byClass is not null)
        {
            return byClass;
        }

        return window.FindFirst(
            TreeScope.Descendants,
            new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                new PropertyCondition(AutomationElement.NameProperty, "Address and search bar")));
    }

    private static ChromeLocation ReadLocation(AutomationElement element)
    {
        string? raw = null;
        try
        {
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern))
            {
                raw = ((ValuePattern)pattern).Current.Value;
            }
        }
        catch
        {
            return ChromeLocation.Unreadable();
        }

        var editing = false;
        try
        {
            editing = element.GetCurrentPropertyValue(AutomationElement.HasKeyboardFocusProperty) is true;
        }
        catch
        {
            editing = false;
        }

        var host = UrlPrivacy.TryGetHost(raw);
        raw = null;
        if (host is not null)
        {
            return ChromeLocation.Known(host);
        }

        return editing ? ChromeLocation.Editing() : ChromeLocation.Unreadable();
    }

    private void Subscribe(AutomationElement element)
    {
        if (_handler is not null)
        {
            return;
        }

        _handler = OnValueChanged;
        try
        {
            Automation.AddAutomationPropertyChangedEventHandler(
                element,
                TreeScope.Element,
                _handler,
                ValuePattern.ValueProperty);
        }
        catch
        {
            _handler = null;
        }
    }

    private void Unsubscribe()
    {
        if (_omnibox is null || _handler is null)
        {
            _handler = null;
            return;
        }

        try
        {
            Automation.RemoveAutomationPropertyChangedEventHandler(_omnibox, _handler);
        }
        catch
        {
            // The element may already have gone away with the Chrome window.
        }

        _handler = null;
    }

    private void OnValueChanged(object sender, AutomationPropertyChangedEventArgs args)
    {
        // The event payload can contain the address. It is not copied or logged.
        RequestRead(_hwnd, TimeSpan.FromMilliseconds(250));
    }
}
