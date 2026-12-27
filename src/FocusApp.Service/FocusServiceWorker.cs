using System.Diagnostics;
using FocusApp.Core.Config;
using FocusApp.Core.Ipc;
using FocusApp.Core.Policy;
using FocusApp.Service.Blocking;
using FocusApp.Service.Content;
using FocusApp.Service.Ipc;
using FocusApp.Service.Native;
using FocusApp.Service.Session;
using FocusApp.Service.Unlock;
using FocusApp.Service.Update;
using Microsoft.Extensions.Hosting;

namespace FocusApp.Service;

public sealed class FocusServiceWorker : BackgroundService
{
    private readonly BlockEnforcer _enforcer = new();
    private ProcessStartWatcher? _watcher;
    private ControlPipe? _pipe;
    private FilterHost? _filter;
    private AgentSupervisor? _agents;
    private UnlockHost? _unlock;
    private SelfUpdate? _updates;
    private Timer? _videoScan;
    private readonly PolicyStore _store = new(FocusPaths.ServicePolicyFile);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var policy = _store.Load();
        _enforcer.ReplacePolicy(policy);
        // Write Chrome and Edge policy before anything else, including the Incognito lock.
        BrowserPolicies.Apply(YouTubeEnforcement.Shared);
        _enforcer.Blocked += OnBlocked;
        UnlockHost? unlock = null;
        _pipe = new ControlPipe(
            GetPolicy,
            policy => unlock!.AcceptPolicy(policy),
            ListProcesses,
            BlockHost,
            () => unlock?.Statuses() ?? [],
            id => unlock?.Cancel(id),
            () => unlock?.RequestUninstall(),
            () => unlock?.UninstallAllowed() ?? false);
        _unlock = new UnlockHost(_store, _enforcer, () => _filter);
        unlock = _unlock;
        _pipe.Start();
        _unlock.Start(() => _pipe.PublishState());
        _watcher = new ProcessStartWatcher((pid, path) => _enforcer.InspectAndClose(pid, path));
        _watcher.Start();
        ServiceLog.Write("Focus service is watching for blocked apps.");
        ScanRunning();
        _filter = new FilterHost(_pipe);
        _filter.Start(policy);
        YouTubeEnforcement.VideosBecameBlocked += ScanRunning;
        ScanRunning();
        _videoScan = new Timer(_ =>
        {
            if (YouTubeEnforcement.SharedVideosBlocked)
            {
                ScanRunning();
            }
        }, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
        _agents = new AgentSupervisor();
        _agents.Start();
        _updates = new SelfUpdate(_pipe, _agents);
        _updates.Start();

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            if (File.Exists(FocusPaths.UninstallFlag))
            {
                SafeSearchHostsUpdater.Remove();
                try
                {
                    File.Delete(FocusPaths.UninstallFlag);
                }
                catch
                {
                    // The uninstaller also removes the SafeSearch lines.
                }
            }

            YouTubeEnforcement.VideosBecameBlocked -= ScanRunning;
            _videoScan?.Dispose();
            _updates?.Dispose();
            _unlock?.Dispose();
            _agents?.Dispose();
            _filter?.Dispose();
            _watcher.Dispose();
            _pipe.Dispose();
            ServiceLog.Write("Focus service stopped.");
        }
    }

    private PolicyDocument GetPolicy() => _enforcer.Policy;

    private void BlockHost(string host) => _filter?.BlockHost(host);

    private void OnBlocked(BlockDecision decision) =>
        _pipe?.PublishBlocked(decision.DisplayName, decision.Reason.ToString());

    private void ScanRunning()
    {
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                var path = ProcessNative.QueryPath(process.Id);
                if (!string.IsNullOrWhiteSpace(path))
                {
                    _enforcer.InspectAndClose(process.Id, path);
                }
            }
            catch
            {
                // A process can exit while the list is being read.
            }
            finally
            {
                process.Dispose();
            }
        }
    }

    private static IReadOnlyList<RunningAppInfo> ListProcesses()
    {
        var items = new List<RunningAppInfo>();
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                var path = ProcessNative.QueryPath(process.Id);
                if (string.IsNullOrWhiteSpace(path))
                {
                    continue;
                }

                items.Add(new RunningAppInfo
                {
                    Name = process.ProcessName,
                    Path = path,
                });
            }
            catch
            {
                // Skip processes we cannot see.
            }
            finally
            {
                process.Dispose();
            }
        }

        return items
            .GroupBy(item => item.Path, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
