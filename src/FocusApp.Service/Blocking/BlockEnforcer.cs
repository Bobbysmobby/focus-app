using FocusApp.Core.Policy;
using FocusApp.Service.Content;
using FocusApp.Service.Native;

namespace FocusApp.Service.Blocking;

internal sealed class BlockEnforcer
{
    private readonly object _gate = new();
    private readonly NotificationGate _notifications = new();
    private readonly Dictionary<string, string> _hashes = new(StringComparer.OrdinalIgnoreCase);
    private PolicyDocument _policy = new();

    public event Action<BlockDecision>? Blocked;

    public PolicyDocument Policy
    {
        get
        {
            lock (_gate)
            {
                return _policy;
            }
        }
    }

    public void ReplacePolicy(PolicyDocument policy)
    {
        lock (_gate)
        {
            _policy = policy;
            _hashes.Clear();
        }
    }

    public void InspectAndClose(int processId, string? path)
    {
        PolicyDocument policy;
        lock (_gate)
        {
            policy = _policy;
        }

        var videosBlocked = YouTubeEnforcement.SharedVideosBlocked;
        if (!policy.BlockingEnabled && !videosBlocked)
        {
            return;
        }

        var dos = ProcessNative.ToDosPath(path);
        var fingerprint = new AppFingerprint
        {
            ImagePath = string.IsNullOrWhiteSpace(dos) ? null : dos,
            FileName = string.IsNullOrWhiteSpace(dos) ? path : Path.GetFileName(dos),
        };

        // Names we already know are browsers are closed before any file is read.
        if (!BrowserGuard.IsProtectedComponent(fingerprint)
            && !BrowserGuard.IsChromeFamily(fingerprint)
            && BrowserGuard.IsKnownBrowserFile(fingerprint))
        {
            if (policy.BlockingEnabled)
            {
                Close(processId, BlockEvaluator.Evaluate(policy, fingerprint, videosBlocked));
            }

            return;
        }

        if (!string.IsNullOrWhiteSpace(dos) && File.Exists(dos))
        {
            fingerprint = AppInspector.Read(dos) with
            {
                PackageFamilyName = ProcessNative.QueryPackageFamily(processId),
            };
            if (NeedsHash(policy))
            {
                fingerprint = CachedHash(fingerprint);
            }
        }
        else
        {
            fingerprint = fingerprint with { PackageFamilyName = ProcessNative.QueryPackageFamily(processId) };
        }

        var decision = BlockEvaluator.Evaluate(policy, fingerprint, videosBlocked);
        if (!policy.BlockingEnabled && decision.Reason != BlockReason.VideoHours)
        {
            return;
        }

        if (decision.Block)
        {
            Close(processId, decision);
        }
    }

    private void Close(int processId, BlockDecision decision)
    {
        if (!decision.Block)
        {
            return;
        }

        var closed = ProcessNative.TryKill(processId);
        ServiceLog.Write((closed ? "Closed " : "Could not close ") + decision.DisplayName + ".");
        if (!closed)
        {
            return;
        }

        if (_notifications.ShouldNotify(decision.NotifyKey, DateTimeOffset.UtcNow))
        {
            Blocked?.Invoke(decision);
        }
    }

    private static bool NeedsHash(PolicyDocument policy) =>
        policy.Apps.Any(rule => !string.IsNullOrWhiteSpace(rule.Sha256));

    private AppFingerprint CachedHash(AppFingerprint fingerprint)
    {
        var path = fingerprint.ImagePath;
        if (string.IsNullOrWhiteSpace(path))
        {
            return fingerprint;
        }

        try
        {
            var info = new FileInfo(path);
            var stamp = info.Length + ":" + info.LastWriteTimeUtc.Ticks;
            lock (_gate)
            {
                if (_hashes.TryGetValue(path, out var cached) && cached.StartsWith(stamp + "=", StringComparison.Ordinal))
                {
                    return fingerprint with { Sha256 = cached[(stamp.Length + 1)..] };
                }
            }

            var hashed = AppInspector.WithHash(fingerprint);
            if (hashed.Sha256 is null)
            {
                return fingerprint;
            }

            lock (_gate)
            {
                _hashes[path] = stamp + "=" + hashed.Sha256;
            }

            return hashed;
        }
        catch
        {
            return fingerprint;
        }
    }
}
