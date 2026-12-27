using System.Text.Json;
using FocusApp.Core.Config;
using FocusApp.Core.Policy;
using FocusApp.Core.Unlock;
using FocusApp.Service.Blocking;
using FocusApp.Service.Content;

namespace FocusApp.Service.Unlock;

internal sealed class UnlockHost : IDisposable
{
    private readonly object _gate = new();
    private readonly PolicyStore _store;
    private readonly BlockEnforcer _enforcer;
    private readonly Func<FilterHost?> _filter;
    private readonly List<StoredUnlock> _pending = [];
    private readonly CancellationTokenSource _cancel = new();
    private UnlockClock? _uninstallWindow;
    private Timer? _timer;
    private Action? _publish;
    private int _ticks;

    public UnlockHost(PolicyStore store, BlockEnforcer enforcer, Func<FilterHost?> filter)
    {
        _store = store;
        _enforcer = enforcer;
        _filter = filter;
        Load();
    }

    public void Start(Action publish)
    {
        _publish = publish;
        HostsGuard.EnsureSnapshot();
        Protection.Tighten();
        Protection.SetUninstallHidden(!UninstallAllowed());
        _timer = new Timer(_ => _ = Tick(), null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(20));
    }

    public PolicyDocument AcceptPolicy(PolicyDocument proposed)
    {
        PolicyDocument enforced;
        lock (_gate)
        {
            var normalized = PolicyDocument.Normalize(proposed);
            normalized.ImportedFromAgent = true;
            DropSuperseded(normalized);
            enforced = Loosening.WithTightening(_enforcer.Policy, normalized);
            foreach (var change in Loosening.Find(enforced, normalized))
            {
                if (_pending.Any(item => item.Id == change.Id))
                {
                    continue;
                }

                var clock = new UnlockClock();
                clock.Observe(MonotonicTime.Seconds(), null);
                _pending.Add(StoredUnlock.From(change, clock));
                ServiceLog.Write("A 24-hour change was requested.");
            }

            Commit(enforced);
        }

        Publish();
        return enforced;
    }

    public void RequestUninstall()
    {
        lock (_gate)
        {
            if (_pending.Any(item => item.Id == "uninstall") || _uninstallWindow is not null)
            {
                return;
            }

            var clock = new UnlockClock();
            clock.Observe(MonotonicTime.Seconds(), null);
            _pending.Add(new StoredUnlock
            {
                Id = "uninstall",
                Kind = "uninstall",
                Summary = "Uninstall Focus",
                Clock = clock,
            });
            Persist();
            ServiceLog.Write("Uninstall was requested. It waits 24 hours.");
        }

        Publish();
    }

    public void Cancel(string id)
    {
        lock (_gate)
        {
            if (id == "uninstall-open")
            {
                _uninstallWindow = null;
                Protection.Tighten();
                Protection.SetUninstallHidden(true);
            }
            else
            {
                _pending.RemoveAll(item => item.Id == id);
            }

            Persist();
            ServiceLog.Write("A 24-hour change was cancelled.");
        }

        Publish();
    }

    public bool UninstallAllowed()
    {
        lock (_gate)
        {
            return _uninstallWindow is not null;
        }
    }

    public IReadOnlyList<UnlockStatus> Statuses()
    {
        lock (_gate)
        {
            return StatusesLocked();
        }
    }

    public void Dispose()
    {
        _cancel.Cancel();
        _timer?.Dispose();
        lock (_gate)
        {
            Persist();
        }
    }

    private async Task Tick()
    {
        if (_cancel.IsCancellationRequested)
        {
            return;
        }

        long? network = null;
        var sampleNetwork = _ticks++ % 6 == 0;
        if (sampleNetwork)
        {
            try
            {
                network = await NetworkTime.UnixSeconds(_cancel.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                ServiceLog.Write("The time check failed: " + ex.Message);
            }
        }

        var mono = MonotonicTime.Seconds();
        var changed = false;
        lock (_gate)
        {
            foreach (var item in _pending)
            {
                item.Clock.Observe(mono, network);
            }

            if (_uninstallWindow is not null)
            {
                _uninstallWindow.Observe(mono, network);
                if (_uninstallWindow.MonotonicElapsed >= UnlockClock.UninstallWindowSeconds)
                {
                    _uninstallWindow = null;
                    changed = true;
                    ServiceLog.Write("The uninstall window closed.");
                    Protection.Tighten();
                    Protection.SetUninstallHidden(true);
                }
            }

            var due = _pending.Where(item => item.Clock.IsDue(UnlockClock.WaitSeconds)).ToList();
            if (due.Count > 0)
            {
                var policy = _enforcer.Policy;
                foreach (var item in due)
                {
                    _pending.Remove(item);
                    if (item.Kind == "uninstall")
                    {
                        OpenUninstall();
                    }
                    else if (Loosening.Apply(policy, item.ToChange()))
                    {
                        ServiceLog.Write("A 24-hour change took effect.");
                    }
                }

                Commit(policy);
                changed = true;
            }
            else
            {
                Persist();
            }
        }

        if (changed || _ticks % 3 == 0)
        {
            Maintain();
        }

        Publish();
    }

    private void OpenUninstall()
    {
        _uninstallWindow = new UnlockClock();
        _uninstallWindow.Observe(MonotonicTime.Seconds(), null);
        Protection.RelaxForUninstall();
        ServiceLog.Write("Uninstall is allowed for one hour of running time.");
    }

    private void Maintain()
    {
        try
        {
            if (!UninstallAllowed())
            {
                Protection.Tighten();
                Protection.SetUninstallHidden(true);
            }

            HostsGuard.RestoreIfChanged();
            var youtube = YouTubeEnforcement.Shared;
            SafeSearchHostsUpdater.Ensure(youtube, YouTubeEnforcement.SharedVideosBlocked);
            _filter()?.Reapply();
            BrowserPolicies.Apply(youtube);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Protection check failed: " + ex.Message);
        }
    }

    private void DropSuperseded(PolicyDocument proposed)
    {
        _pending.RemoveAll(item =>
        {
            if (item.Kind is "app" or "site" && item.Key is not null && item.Category is AppCategory category)
            {
                var rank = category == AppCategory.Blocked ? 0 : category == AppCategory.Grayscale ? 1 : 2;
                if (item.Kind == "app")
                {
                    var rule = proposed.Apps.FirstOrDefault(app => string.Equals(app.Key, item.Key, StringComparison.OrdinalIgnoreCase));
                    if (rule is not null)
                    {
                        var proposedRank = rule.Category == AppCategory.Blocked ? 0 : rule.Category == AppCategory.Grayscale ? 1 : 2;
                        return proposedRank < rank;
                    }
                }
                else
                {
                    var rule = proposed.Sites.FirstOrDefault(site => string.Equals(site.Domain, item.Key, StringComparison.OrdinalIgnoreCase));
                    if (rule is not null)
                    {
                        var proposedRank = rule.Category == AppCategory.Blocked ? 0 : rule.Category == AppCategory.Grayscale ? 1 : 2;
                        return proposedRank < rank;
                    }
                }
            }

            if (item.Kind == "removeApp" && item.Key is not null)
            {
                return proposed.Apps.Any(app =>
                    string.Equals(app.Key, item.Key, StringComparison.OrdinalIgnoreCase)
                    && app.Category == AppCategory.Blocked);
            }

            if (item.Kind == "removeSite" && item.Key is not null)
            {
                return proposed.Sites.Any(site =>
                    string.Equals(site.Domain, item.Key, StringComparison.OrdinalIgnoreCase)
                    && site.Category == AppCategory.Blocked);
            }

            return false;
        });
    }

    private void Commit(PolicyDocument policy)
    {
        _store.Save(policy);
        var saved = _store.Load();
        _enforcer.ReplacePolicy(saved);
        _filter()?.ApplyPolicy(saved);
        Persist();
    }

    private List<UnlockStatus> StatusesLocked()
    {
        var list = _pending.Select(item => new UnlockStatus
        {
            Id = item.Id,
            Summary = item.Summary,
            RemainingSeconds = item.Clock.RemainingSeconds(UnlockClock.WaitSeconds),
            NeedsTimeCheck = item.Clock.NeedsTimeCheck,
        }).ToList();
        if (_uninstallWindow is not null)
        {
            var left = UnlockClock.UninstallWindowSeconds - _uninstallWindow.MonotonicElapsed;
            list.Add(new UnlockStatus
            {
                Id = "uninstall-open",
                Summary = "You can uninstall Focus now",
                RemainingSeconds = left < 0 ? 0 : left,
                Ready = true,
            });
        }

        return list;
    }

    private void Publish()
    {
        try
        {
            _publish?.Invoke();
        }
        catch
        {
            // The window will ask again.
        }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(FocusPaths.UnlockFile))
            {
                return;
            }

            var file = JsonSerializer.Deserialize<UnlockFile>(File.ReadAllText(FocusPaths.UnlockFile), PolicyJson.Options);
            if (file is null)
            {
                return;
            }

            _pending.AddRange(file.Pending ?? []);
            _uninstallWindow = file.UninstallWindow;
        }
        catch (Exception ex)
        {
            ServiceLog.Write("The 24-hour wait could not be read. Nothing was unlocked. " + ex.Message);
        }
    }

    private void Persist()
    {
        try
        {
            Directory.CreateDirectory(FocusPaths.ServiceDataDirectory);
            var path = FocusPaths.UnlockFile;
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new UnlockFile
            {
                Pending = _pending,
                UninstallWindow = _uninstallWindow,
            }, PolicyJson.Options));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("The 24-hour wait could not be saved: " + ex.Message);
        }
    }

    private sealed class UnlockFile
    {
        public List<StoredUnlock>? Pending { get; set; }

        public UnlockClock? UninstallWindow { get; set; }
    }

    private sealed class StoredUnlock
    {
        public string Id { get; set; } = "";

        public string Summary { get; set; } = "";

        public string Kind { get; set; } = "";

        public string? Key { get; set; }

        public AppCategory? Category { get; set; }

        public UnlockClock Clock { get; set; } = new();

        public static StoredUnlock From(UnlockChange change, UnlockClock clock) => new()
        {
            Id = change.Id,
            Summary = change.Summary,
            Kind = change.Kind,
            Key = change.Key,
            Category = change.Category,
            Clock = clock,
        };

        public UnlockChange ToChange() => new()
        {
            Id = Id,
            Summary = Summary,
            Kind = Kind,
            Key = Key,
            Category = Category,
        };
    }
}
