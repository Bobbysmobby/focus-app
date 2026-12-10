using FocusApp.Core.Policy;
using FocusApp.Service.Ipc;

namespace FocusApp.Service.Content;

internal sealed class FilterHost : IDisposable
{
    private readonly ControlPipe _pipe;
    private readonly NotificationGate _notices = new();
    private readonly FilterState _state = new();
    private readonly CancellationTokenSource _cancel = new();
    private DnsListener? _listener;
    private SystemDns? _systemDns;
    private Timer? _lists;
    private Timer? _policies;
    private int _familyNotified;
    private bool _hadCache;

    public FilterHost(ControlPipe pipe) => _pipe = pipe;

    public bool Start(PolicyDocument policy)
    {
        _state.SetPolicy(policy);
        _hadCache = ListUpdater.TryLoadCache(_state);
        _listener = new DnsListener(_state, OnBlocked, OnFamilyFallback);
        if (!_listener.Start())
        {
            _state.MarkBroken();
            _listener.Dispose();
            _listener = null;
            Notice("Content filter paused");
            ServiceLog.Write("Content filter is off. Browsing was left open.");
            return false;
        }

        _systemDns = new SystemDns();
        if (!_systemDns.Apply())
        {
            _state.MarkBroken();
            _listener.Dispose();
            _listener = null;
            _systemDns.Dispose();
            _systemDns = null;
            Notice("Content filter paused");
            return false;
        }

        BrowserPolicies.Apply();
        _policies = new Timer(_ => BrowserPolicies.Apply(), null, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10));
        _ = Task.Run(() => Refresh(_cancel.Token));
        _lists = new Timer(_ => _ = Refresh(_cancel.Token), null, TimeSpan.FromHours(6), TimeSpan.FromHours(6));
        ServiceLog.Write(policy.UseFamilyDns
            ? "Allowed website lookups are sent to Cloudflare for Families."
            : "Cloudflare for Families is off. Local site lists still apply.");
        return true;
    }

    public void Reapply() => _systemDns?.Reapply();

    public void ApplyPolicy(PolicyDocument policy)
    {
        _state.SetPolicy(policy);
        ServiceLog.Write(policy.UseFamilyDns
            ? "Cloudflare for Families is on."
            : "Cloudflare for Families is off. Local site lists still apply.");
    }

    public void BlockHost(string host)
    {
        _state.AddRuntime(host);
        OnBlocked();
    }

    public void Dispose()
    {
        _cancel.Cancel();
        _lists?.Dispose();
        _policies?.Dispose();
        _listener?.Dispose();
        _systemDns?.Restore();
    }

    private void OnBlocked()
    {
        if (_notices.ShouldNotify("site", DateTimeOffset.UtcNow))
        {
            Notice("An inappropriate site");
        }
    }

    private void OnFamilyFallback()
    {
        if (Interlocked.Exchange(ref _familyNotified, 1) == 1)
        {
            return;
        }

        ServiceLog.Write("Cloudflare for Families could not be reached. Lookups are using regular Cloudflare.");
        Notice("Family DNS is unreachable");
    }

    private void Notice(string text) => _pipe.PublishBlocked(text, "site");

    private async Task Refresh(CancellationToken cancel)
    {
        try
        {
            await ListUpdater.RefreshAsync(_state, _hadCache, cancel);
            _hadCache = true;
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Site list refresh failed: " + ex.Message);
        }
    }
}
