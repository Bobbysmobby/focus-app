using System.Diagnostics;
using System.Windows.Threading;
using Microsoft.Win32;
using FocusApp.Core.Config;
using FocusApp.Core.Content;
using FocusApp.Core.Grayscale;
using FocusApp.Core.Logging;
using FocusApp.Core.Policy;
using FocusApp.Core.State;
using FocusApp.Core.Time;
using FocusApp.Core.Unlock;
using FocusApp.Agent.Native;

namespace FocusApp.Agent;

internal sealed class AgentController : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly IClock _clock = new SystemClock();
    private readonly PolicyStore _store;
    private readonly PolicyEngine _engine = new();
    private readonly FocusStateMachine _machine;
    private readonly MagnificationSwitch _magnification = new();
    private readonly ColorFilterSwitch _colorFilters = new();
    private readonly GrayscaleCoordinator _coordinator;
    private readonly WindowEvents _events;
    private readonly ChromeAddressReader _chrome;
    private readonly ChordHook _chord;
    private readonly DispatcherTimer _safety;
    private readonly DispatcherTimer _countdown;
    private DispatcherTimer? _revealEnd;
    private readonly BlockingClient _blocking;
    private PolicyDocument _policy;
    private PolicyDocument _enforced;
    private List<UnlockStatus> _unlocks = [];
    private bool _authoritative;
    private LiveWindow? _current;
    private bool _applyingRemote;
    private int _foregroundVersion;
    private bool _disposed;

    public AgentController(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _store = new PolicyStore(FocusPaths.PolicyFile);
        _policy = _store.Load();
        _enforced = Loosening.Strict(_policy);
        _machine = new FocusStateMachine(_engine, TimeSpan.FromSeconds(_policy.RevealDurationSeconds));
        _coordinator = new GrayscaleCoordinator(_magnification, _colorFilters, _policy.Backend);
        _events = new WindowEvents(dispatcher, OnForegroundSignal, OnChromeSignal);
        _chrome = new ChromeAddressReader(dispatcher, OnChromeLocation);
        _chord = new ChordHook(dispatcher, () => (_policy.Chord.PrimaryVirtualKey, _policy.Chord.SecondaryVirtualKey), OnChord, OnChordRecorded);
        _safety = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _safety.Tick += (_, _) => SafetyNet();
        _countdown = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _countdown.Tick += (_, _) => OnCountdownTick();
        _blocking = new BlockingClient(dispatcher, () => Changed?.Invoke(), OnRemotePolicy, OnAppBlocked, OnUpdateNotice);
    }

    public event Action? Changed;

    public SessionState State => _machine.State;

    public PolicyDocument Policy => _enforced;

    public IReadOnlyList<UnlockStatus> Unlocks => _unlocks;

    public GrayscaleBackendKind Backend => _coordinator.ActiveKind;

    public string? LastError => _coordinator.LastError;

    public bool RecordingChord { get; private set; }

    public bool ChordHookInstalled => _chord.Installed;

    public IntPtr ForegroundHwnd => _current?.Hwnd ?? IntPtr.Zero;

    public IReadOnlyList<LatencySample> LastComparison { get; private set; } = [];

    public LatencySample? LastLatency =>
        _coordinator.Latency.Recent.Count == 0 ? null : _coordinator.Latency.Recent[^1];

    public bool BlockingOn => _blocking.IsConnected;

    public string? LastBlocked { get; private set; }

    public string? LastUpdate { get; private set; }

    public string VersionLabel { get; } = FormatVersion();

    public void Start()
    {
        FileLog.Write("Focus starting. Method " + _policy.Backend + ".");
        if (_policy.StartWithWindows)
        {
            Autostart.Set(true);
        }

        _events.Start();
        _chord.Start();
        if (!_chord.Installed)
        {
            FileLog.Write("The colour-reveal keys could not be installed.");
        }

        try
        {
            SystemEvents.SessionSwitch += OnSession;
            SystemEvents.PowerModeChanged += OnPower;
        }
        catch (Exception ex)
        {
            FileLog.Write("Could not watch sign-in and sleep: " + LogScrubber.Scrub(ex.Message));
        }
        _colorFilters.LockHotkey();
        _colorFilters.Watch(OnColorFilterRegistryChanged);
        HandleForeground(ForegroundProbe.Capture(), initial: true);
        _safety.Start();
        _blocking.Start();
    }

    public void SetBackend(GrayscaleBackendKind kind)
    {
        if (kind == _coordinator.ActiveKind)
        {
            return;
        }

        _coordinator.Use(kind, Shown(_machine.State.Color));
        _policy.Backend = kind;
        _enforced.Backend = kind;
        _store.Save(_policy);
        PublishPolicy();
        FileLog.Write("Method is now " + kind + ".");
        Changed?.Invoke();
    }

    public IReadOnlyList<LatencySample> Compare()
    {
        LastComparison = _coordinator.MeasureBoth(_machine.State.Color);
        Changed?.Invoke();
        return LastComparison;
    }

    public bool TryAddCurrentApp(AppCategory category, out string? error)
    {
        var file = CurrentFile();
        if (file is null)
        {
            error = "Focus cannot see an app in front yet.";
            return false;
        }

        if (Browsers.IsChrome(file) || Browsers.IsNonChromeBrowser(file))
        {
            error = "Chrome follows the site list. Other browsers stay gray in this version.";
            return false;
        }

        return TryAddApp(file, category, out error);
    }

    public bool TryAddApp(string text, AppCategory category, out string? error)
    {
        if (!PolicyEdits.TryAddApp(_policy, text, category, out error))
        {
            return false;
        }

        SaveAndRecompute();
        return true;
    }

    public bool TryAddCurrentSite(AppCategory category, out string? error)
    {
        if (_machine.State.Host is not { Length: > 0 } host)
        {
            error = "Focus cannot read a Chrome site right now.";
            return false;
        }

        return TryAddSite(host, category, out error);
    }

    public bool TryAddSite(string text, AppCategory category, out string? error)
    {
        if (!PolicyEdits.TryAddSite(_policy, text, category, out error))
        {
            return false;
        }

        SaveAndRecompute();
        return true;
    }

    public void RemoveApp(string key)
    {
        PolicyEdits.RemoveApp(_policy, key);
        SaveAndRecompute();
    }

    public void RemoveSite(string domain)
    {
        PolicyEdits.RemoveSite(_policy, domain);
        SaveAndRecompute();
    }

    public void SetStartWithWindows(bool enabled)
    {
        _policy.StartWithWindows = enabled;
        Autostart.Set(enabled);
        _store.Save(_policy);
        PublishPolicy();
        Changed?.Invoke();
    }

    public bool TryAddProgram(string path, AppCategory category, out string? error)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            error = "That program was not found.";
            return false;
        }

        var fingerprint = AppInspector.WithHash(AppInspector.Read(path));
        if (BrowserGuard.IsProtectedComponent(fingerprint))
        {
            error = "That is part of Windows, so Focus will not close it.";
            return false;
        }

        if (BrowserGuard.IsNonChromeBrowser(fingerprint) && category != AppCategory.Blocked)
        {
            error = BrowserGuard.FriendlyName(fingerprint) + " is always closed. Chrome is the browser that stays available.";
            return false;
        }

        PolicyEdits.AddFingerprint(_policy, fingerprint, category);
        SaveAndRecompute();
        error = null;
        return true;
    }

    public void BeginInstallBlocking() => RunElevated("--install-service");

    public void BeginUninstallBlocking() => RunElevated("--uninstall-service");

    public void BeginChordRecording()
    {
        RecordingChord = true;
        _chord.SetRecording(true);
        Changed?.Invoke();
    }

    public void Shutdown()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _safety.Stop();
        _countdown.Stop();
        _revealEnd?.Stop();
        try
        {
            SystemEvents.SessionSwitch -= OnSession;
            SystemEvents.PowerModeChanged -= OnPower;
        }
        catch
        {
            // SystemEvents can throw if the message window is already gone.
        }

        _events.Dispose();
        _chord.Dispose();
        _chrome.Dispose();
        _blocking.Dispose();
        _colorFilters.Dispose();
        try
        {
            _magnification.Release();
        }
        catch (Exception ex)
        {
            FileLog.Write("Release failed: " + LogScrubber.Scrub(ex.Message));
        }

        FileLog.Write("Focus stopped.");
    }

    public void SetFamilyDns(bool enabled)
    {
        _policy.UseFamilyDns = enabled;
        SaveAndRecompute();
    }

    public void RequestGrayscaleOff()
    {
        _policy.GrayscaleEnabled = false;
        SaveAndRecompute();
    }

    public void RequestBlockingOff()
    {
        _policy.BlockingEnabled = false;
        SaveAndRecompute();
    }

    public void RequestUninstall() => _blocking.RequestUninstall();

    public void CancelUnlock(string id) => _blocking.CancelUnlock(id);

    public void TickUnlockDisplay()
    {
        var changed = false;
        foreach (var unlock in _unlocks)
        {
            if (unlock.RemainingSeconds > 0)
            {
                unlock.RemainingSeconds--;
                changed = true;
            }
        }

        if (changed)
        {
            Changed?.Invoke();
        }
    }

    private void ConsiderSite(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return;
        }

        string? title = null;
        try
        {
            if (_current is not null)
            {
                title = WindowTitle.Read(_current.Hwnd);
            }
        }
        catch
        {
            title = null;
        }

        var decision = ContentFilter.Decide(host, title, new FilterSnapshot
        {
            UserBlocks = new DomainBlocklist(
                _enforced.Sites.Where(site => site.Category == AppCategory.Blocked).Select(site => site.Domain)),
        });
        title = null;
        if (decision.Action != ContentAction.Block)
        {
            return;
        }

        _chrome.GoBlank();
        if (_blocking.IsConnected)
        {
            _blocking.ReportSite(host);
            return;
        }

        LastBlocked = "An inappropriate site";
        Changed?.Invoke();
    }

    public void Dispose() => Shutdown();

    private void OnRemotePolicy(PolicyDocument remote, IReadOnlyList<UnlockStatus> unlocks)
    {
        if (_disposed)
        {
            return;
        }

        var incoming = PolicyDocument.Normalize(remote);
        if (!incoming.ImportedFromAgent && incoming.Apps.Count == 0 && _policy.Apps.Count > 0)
        {
            _policy.ImportedFromAgent = true;
            _store.Save(_policy);
            _blocking.SendPolicy(_policy);
            Changed?.Invoke();
            return;
        }

        _unlocks = unlocks.ToList();
        _authoritative = true;
        _policy = incoming;
        _enforced = PolicyDocument.Normalize(remote);
        _applyingRemote = true;
        try
        {
            var step = _machine.OnPolicyChanged(_enforced, _clock.UtcNow);
            Apply(step.State.Color, force: !_enforced.GrayscaleEnabled || step.ColorChanged);
            _store.Save(_policy);
            Changed?.Invoke();
        }
        finally
        {
            _applyingRemote = false;
        }
    }

    private void OnUpdateNotice(string text)
    {
        LastUpdate = text;
        Changed?.Invoke();
    }

    private static string FormatVersion()
    {
        var info = (System.Reflection.Assembly.GetExecutingAssembly()
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .FirstOrDefault() as System.Reflection.AssemblyInformationalVersionAttribute)
            ?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            var plus = info.IndexOf('+', StringComparison.Ordinal);
            return plus > 0 ? info[..plus] : info;
        }

        var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        return version is null ? "" : version.ToString(3);
    }

    private void OnAppBlocked(string name)
    {
        LastBlocked = name;
        Changed?.Invoke();
    }

    private void PublishPolicy()
    {
        if (!_applyingRemote)
        {
            _blocking.SendPolicy(_policy);
        }
    }

    private void RunElevated(string argument)
    {
        var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Focus.exe");
        Task.Run(() =>
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo(exe, argument)
                {
                    UseShellExecute = true,
                    Verb = "runas",
                });
                process?.WaitForExit();
            }
            catch (Exception ex)
            {
                FileLog.Write("The admin step was not completed: " + ex.Message);
            }

            _dispatcher.BeginInvoke(() => Changed?.Invoke());
        });
    }

    private void SaveAndRecompute()
    {
        _store.Save(_policy);
        _enforced = _authoritative
            ? Loosening.WithTightening(_enforced, _policy)
            : Loosening.Strict(_policy);
        var step = _machine.OnPolicyChanged(_enforced, _clock.UtcNow);
        if (step.ColorChanged || !_enforced.GrayscaleEnabled)
        {
            Apply(step.State.Color, force: !_enforced.GrayscaleEnabled);
        }

        if (!_applyingRemote)
        {
            PublishPolicy();
        }

        Changed?.Invoke();
    }

    private void OnForegroundSignal()
    {
        var version = Interlocked.Increment(ref _foregroundVersion);
        _ = DebouncedForeground(version);
    }

    private async Task DebouncedForeground(int version)
    {
        try
        {
            await Task.Delay(50).ConfigureAwait(true);
            if (version != Volatile.Read(ref _foregroundVersion) || _disposed)
            {
                return;
            }

            HandleForeground(ForegroundProbe.Capture(), initial: false);
        }
        catch (Exception ex)
        {
            FileLog.Write("Foreground update failed: " + LogScrubber.Scrub(ex.Message));
        }
    }

    private void OnChromeSignal()
    {
        if (_disposed || _current is null || !IsChrome(_current.Snapshot))
        {
            return;
        }

        _chrome.RequestRead(_current.Hwnd, TimeSpan.FromMilliseconds(250));
    }

    private void OnChromeLocation(ChromeLocation location)
    {
        if (_disposed)
        {
            return;
        }

        if (location.Kind == ChromeLocationKind.KnownHost)
        {
            ConsiderSite(location.Host);
        }

        var step = _machine.OnChromeLocation(location, _enforced, _clock.UtcNow);
        if (step.ColorChanged)
        {
            Apply(step.State.Color, force: false);
            FileLog.Write($"Colour {step.State.Color} because {step.State.Reason} for {step.State.ProcessName}");
        }

        if (step.StateChanged)
        {
            Changed?.Invoke();
        }
    }

    private void OnChord()
    {
        if (_disposed || RecordingChord)
        {
            return;
        }

        var previousEnd = _machine.State.RevealEndsAt;
        var step = _machine.OnRevealChord(_enforced, _clock.UtcNow);
        if (step.ColorChanged)
        {
            Apply(step.State.Color, force: false);
        }

        if (_machine.State.RevealEndsAt != previousEnd)
        {
            ArmReveal();
        }

        if (step.StateChanged)
        {
            Changed?.Invoke();
        }
    }

    private void OnChordRecorded(int primary, int secondary)
    {
        RecordingChord = false;
        _chord.SetRecording(false);
        _policy.Chord.PrimaryVirtualKey = primary;
        _policy.Chord.SecondaryVirtualKey = secondary;
        _store.Save(_policy);
        PublishPolicy();
        FileLog.Write("Colour reveal keys changed.");
        Changed?.Invoke();
    }

    private void HandleForeground(LiveWindow? live, bool initial)
    {
        if (_disposed)
        {
            return;
        }

        if (live is null)
        {
            if (initial)
            {
                Apply(_machine.State.Color, force: true);
                Changed?.Invoke();
            }

            return;
        }

        var step = _machine.OnForeground(live.Snapshot, _enforced, _clock.UtcNow);
        if (!WindowFilter.IsTransient(live.Snapshot))
        {
            _current = live;
            if (IsChrome(live.Snapshot))
            {
                _events.WatchChrome(live.ProcessId);
                _chrome.RequestRead(live.Hwnd, TimeSpan.FromMilliseconds(80));
            }
            else
            {
                _events.StopChrome();
            }
        }

        if (step.ColorChanged || initial)
        {
            Apply(_machine.State.Color, force: initial);
            FileLog.Write($"Colour {_machine.State.Color} because {_machine.State.Reason} for {_machine.State.ProcessName}");
        }

        if (step.StateChanged || initial)
        {
            ArmReveal();
            Changed?.Invoke();
        }
    }

    private void OnCountdownTick()
    {
        if (_machine.State.RevealEndsAt is { } ends && _clock.UtcNow >= ends)
        {
            OnRevealDeadline();
            return;
        }

        Changed?.Invoke();
    }

    private void OnRevealDeadline()
    {
        var step = _machine.OnTime(_enforced, _clock.UtcNow);
        if (_machine.State.RevealActive)
        {
            ArmReveal();
            return;
        }

        _countdown.Stop();
        if (step.ColorChanged)
        {
            Apply(step.State.Color, force: false);
            FileLog.Write($"Colour {step.State.Color} because {step.State.Reason} for {step.State.ProcessName}");
        }

        Changed?.Invoke();
    }

    private void ArmReveal()
    {
        _revealEnd?.Stop();
        if (_machine.State.RevealEndsAt is not { } ends)
        {
            _countdown.Stop();
            return;
        }

        var due = ends - _clock.UtcNow;
        if (due < TimeSpan.FromMilliseconds(1))
        {
            due = TimeSpan.FromMilliseconds(1);
        }

        var timer = new DispatcherTimer { Interval = due };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            OnRevealDeadline();
        };
        _revealEnd = timer;
        timer.Start();
        if (!_countdown.IsEnabled)
        {
            _countdown.Start();
        }
    }

    private void SafetyNet()
    {
        if (_disposed)
        {
            return;
        }

        var live = ForegroundProbe.Capture();
        if (live is not null
            && !WindowFilter.IsTransient(live.Snapshot)
            && (_current is null || live.ProcessId != _current.ProcessId))
        {
            HandleForeground(live, initial: false);
        }

        var wantGray = _machine.State.Color == DesiredColor.Grayscale;
        if (_coordinator.ActiveKind == GrayscaleBackendKind.Magnification)
        {
            if (_magnification.TryReadIsGrayscale(out var actual) && actual != wantGray)
            {
                Apply(_machine.State.Color, force: true);
            }

            if (_colorFilters.TryReadIsGrayscale(out var filterOn) && filterOn)
            {
                _ = _colorFilters.Apply(false);
            }
        }
        else
        {
            if (_colorFilters.TryReadIsGrayscale(out var actual) && actual != wantGray)
            {
                Apply(_machine.State.Color, force: true);
            }

            if (_magnification.TryReadIsGrayscale(out var magOn) && magOn)
            {
                _ = _magnification.Apply(false);
            }
        }

        if (_current is not null && IsChrome(_current.Snapshot))
        {
            _chrome.RequestRead(_current.Hwnd, TimeSpan.FromMilliseconds(50));
        }
    }

    private void OnColorFilterRegistryChanged()
    {
        _dispatcher.BeginInvoke(() =>
        {
            if (_disposed)
            {
                return;
            }

            if (_authoritative && !_enforced.GrayscaleEnabled)
            {
                return;
            }

            _colorFilters.LockHotkey();
            var wantGray = Shown(_machine.State.Color) == DesiredColor.Grayscale;
            if (_coordinator.ActiveKind != GrayscaleBackendKind.ColorFilters)
            {
                if (_colorFilters.TryReadIsGrayscale(out var on) && on)
                {
                    _ = _colorFilters.Apply(false);
                }

                return;
            }

            if (_colorFilters.TryReadIsGrayscale(out var actual) && actual != wantGray)
            {
                Apply(_machine.State.Color, force: true);
            }
        });
    }

    private void OnSession(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.SessionLogon)
        {
            _dispatcher.BeginInvoke(ReapplyAfterSleep);
        }
    }

    private void OnPower(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            _dispatcher.BeginInvoke(ReapplyAfterSleep);
        }
    }

    private void ReapplyAfterSleep()
    {
        if (_disposed)
        {
            return;
        }

        Apply(_machine.State.Color, force: true);
        HandleForeground(ForegroundProbe.Capture(), initial: false);
    }

    private DesiredColor Shown(DesiredColor color)
    {
        if (_authoritative && !_enforced.GrayscaleEnabled)
        {
            return DesiredColor.FullColor;
        }

        if (!_authoritative && _machine.State.Reason != DecisionReason.RevealActive)
        {
            return DesiredColor.Grayscale;
        }

        return color;
    }

    private void Apply(DesiredColor color, bool force)
    {
        var result = _coordinator.Apply(Shown(color), force);
        if (!result.Success)
        {
            FileLog.Write("Colour change failed: " + LogScrubber.Scrub(result.Error));
        }
    }

    private string? CurrentFile()
    {
        if (!string.IsNullOrWhiteSpace(_machine.State.ProcessPath))
        {
            return Path.GetFileName(_machine.State.ProcessPath);
        }

        return string.IsNullOrWhiteSpace(_machine.State.ProcessName) ? null : _machine.State.ProcessName;
    }

    private static bool IsChrome(ForegroundSnapshot snapshot) =>
        Browsers.IsChrome(snapshot.ProcessName) || Browsers.IsChrome(snapshot.ProcessPath);
}
