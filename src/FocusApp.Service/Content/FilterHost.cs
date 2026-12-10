using System.Net;
using System.Net.Sockets;
using FocusApp.Core.Content;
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
    private Timer? _health;
    private int _familyNotified;
    private bool _hadCache;
    private bool _hijacked;
    private DateTime _retryAt = DateTime.MinValue;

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
        if (!_systemDns.Apply(_listener.IPv6Ready) || !ProbeLocal())
        {
            _hijacked = false;
            _retryAt = DateTime.UtcNow.AddMinutes(5);
            _systemDns.FailOpen();
            Notice("Content filter paused");
            ServiceLog.Write("Site filter did not answer a test lookup. Browsing was left open.");
        }
        else
        {
            _hijacked = true;
        }

        _health = new Timer(_ => Health(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
        BrowserPolicies.Apply();
        _policies = new Timer(_ => BrowserPolicies.Apply(), null, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10));
        _ = Task.Run(() => Refresh(_cancel.Token));
        _lists = new Timer(_ => _ = Refresh(_cancel.Token), null, TimeSpan.FromHours(6), TimeSpan.FromHours(6));
        ServiceLog.Write(policy.UseFamilyDns
            ? "Allowed website lookups are sent to Cloudflare for Families."
            : "Cloudflare for Families is off. Local site lists still apply.");
        return true;
    }

    public void Reapply()
    {
        if (!_hijacked)
        {
            return;
        }

        _systemDns?.Reapply();
    }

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
        _health?.Dispose();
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

    private void Health()
    {
        if (_cancel.IsCancellationRequested || _listener is null || _systemDns is null)
        {
            return;
        }

        try
        {
            if (!_hijacked)
            {
                if (DateTime.UtcNow < _retryAt)
                {
                    return;
                }

                if (_listener.IPv4Ready && _systemDns.Apply(_listener.IPv6Ready) && ProbeLocal())
                {
                    _hijacked = true;
                    ServiceLog.Write("Site filter is answering again.");
                    return;
                }

                _systemDns.FailOpen();
                _retryAt = DateTime.UtcNow.AddMinutes(5);
                return;
            }

            if (ProbeLocal())
            {
                return;
            }

            _hijacked = false;
            _retryAt = DateTime.UtcNow.AddMinutes(5);
            _systemDns.FailOpen();
            Notice("Content filter paused");
        }
        catch (Exception ex)
        {
            ServiceLog.Write("DNS health check failed: " + ex.GetType().Name);
            _hijacked = false;
            _systemDns.FailOpen();
            _retryAt = DateTime.UtcNow.AddMinutes(5);
        }
    }

    private static bool ProbeLocal()
    {
        var names = new[] { "one.one.one.one", "www.microsoft.com", "github.com" };
        var useful = 0;
        foreach (var name in names)
        {
            if (AskLocal(name))
            {
                useful++;
            }
        }

        return DnsHealth.IsHealthy(useful, names.Length);
    }

    private static bool AskLocal(string name)
    {
        try
        {
            var query = DnsWire.BuildQuery(0x4F63, name);
            using var client = new UdpClient();
            client.Client.ReceiveTimeout = 1500;
            client.Client.SendTimeout = 1500;
            client.Connect(IPAddress.Loopback, 53);
            client.Send(query, query.Length);
            var remote = new IPEndPoint(IPAddress.Any, 0);
            var response = client.Receive(ref remote);
            return DnsHealth.ResponseIsUseful(response);
        }
        catch
        {
            return false;
        }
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
