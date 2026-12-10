using System.Diagnostics;
using FocusApp.Core.Config;
using FocusApp.Core.Ipc;
using FocusApp.Core.Policy;
using FocusApp.Service.Blocking;
using FocusApp.Service.Ipc;
using FocusApp.Service.Native;
using Microsoft.Extensions.Hosting;

namespace FocusApp.Service;

public sealed class FocusServiceWorker : BackgroundService
{
    private readonly BlockEnforcer _enforcer = new();
    private ProcessStartWatcher? _watcher;
    private ControlPipe? _pipe;
    private readonly PolicyStore _store = new(FocusPaths.ServicePolicyFile);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var policy = _store.Load();
        _enforcer.ReplacePolicy(policy);
        _enforcer.Blocked += OnBlocked;
        _pipe = new ControlPipe(GetPolicy, SetPolicy, ListProcesses);
        _pipe.Start();
        _watcher = new ProcessStartWatcher((pid, path) => _enforcer.InspectAndClose(pid, path));
        _watcher.Start();
        ServiceLog.Write("Focus service is watching for blocked apps.");
        ScanRunning();

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            _watcher.Dispose();
            _pipe.Dispose();
            ServiceLog.Write("Focus service stopped.");
        }
    }

    private PolicyDocument GetPolicy() => _enforcer.Policy;

    private void SetPolicy(PolicyDocument policy)
    {
        _store.Save(policy);
        _enforcer.ReplacePolicy(_store.Load());
        ServiceLog.Write("Block list updated.");
    }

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
