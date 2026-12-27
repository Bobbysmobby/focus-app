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
    private YouTubeEnforcement? _youtube;

    public FilterHost(ControlPipe pipe) => _pipe = pipe;

    public bool Start(PolicyDocument policy)
    {
        _state.SetPolicy(policy);
        _youtube = new YouTubeEnforcement(_state);
        _youtube.Start();
        _hadCache = ListUpdater.TryLoadCache(_state);
        _listener = new DnsListener(_state, OnBlocked, OnFamilyFallback);
        if (!_listener.Start())
        {
            _state.MarkBroken();
            _listener.Dispose();
            _listener = null;
            Notice("Content filter paused");
            ServiceLog.Write("Fail-open: the site filter could not start. Browsing was left open. SafeSearch hosts and browser policies stay on.");
            return false;
        }

        _systemDns = new SystemDns();
        if (!_systemDns.Apply(_listener.IPv6Ready) || !ProbeLocal())
        {
            _hijacked = false;
            _retryAt = DateTime.UtcNow.AddMinutes(5);
            _systemDns.FailOpen();
            Notice("Content filter paused");
            ServiceLog.Write("Fail-open: a test lookup failed at startup. System DNS was restored. SafeSearch hosts and browser policies stay on.");
        }
        else
        {
            _hijacked = true;
        }

        _health = new Timer(_ => Health(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
        YouTubeEnforcement.Reassert();
        _policies = new Timer(_ => YouTubeEnforcement.Reassert(), null, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10));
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
        OnBlocked("user");
    }

    public void Dispose()
    {
        _cancel.Cancel();
        _lists?.Dispose();
        _policies?.Dispose();
        _health?.Dispose();
        _youtube?.Dispose();
        _listener?.Dispose();
        _systemDns?.Restore();
    }

    private void OnBlocked(string reason)
    {
        if (reason == "video-hours")
        {
            if (_notices.ShouldNotify("video-hours", DateTimeOffset.UtcNow))
            {
                Notice(VideoSchedule.Notice);
            }

            return;
        }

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
            YouTubeEnforcement.Reassert();
            if (!_hijacked)
            {
                if (DateTime.UtcNow < _retryAt)
                {
                    return;
                }

                if (_listener.IPv4Ready && _systemDns.Apply(_listener.IPv6Ready) && ProbeLocal())
                {
                    _hijacked = true;
                    ServiceLog.Write("Recovered: the site filter is answering. System DNS points at Focus again.");
                    return;
                }

                _systemDns.FailOpen(alreadyOpen: true);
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
            ServiceLog.Write("Fail-open: ordinary names stopped resolving. System DNS was restored. SafeSearch hosts and browser policies stay on.");
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Fail-open: DNS health check failed (" + ex.GetType().Name + "). System DNS was restored. SafeSearch hosts and browser policies stay on.");
            _hijacked = false;
            _systemDns.FailOpen(alreadyOpen: true);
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
