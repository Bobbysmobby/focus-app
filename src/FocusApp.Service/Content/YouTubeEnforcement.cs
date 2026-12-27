using FocusApp.Core.Content;

namespace FocusApp.Service.Content;

/// <summary>
/// Checks Singapore weekend YouTube mode and the before-noon video block at least every minute.
/// A change rewrites the hosts file, the browser policy, and the DNS cache.
/// DNS answers read the same mode from the filter state.
/// </summary>
internal sealed class YouTubeEnforcement : IDisposable
{
    private readonly FilterState _state;
    private readonly object _gate = new();
    private Timer? _timer;
    private YouTubeRestriction? _applied;
    private bool? _videosApplied;
    private DateTimeOffset? _sampledNetwork;
    private long _sampledTick;
    private int _busy;

    public YouTubeEnforcement(FilterState state) => _state = state;

    public YouTubeRestriction Current { get; private set; } = YouTubeRestriction.Strict;

    public static YouTubeRestriction Shared =>
        Volatile.Read(ref SharedValue) == 1 ? YouTubeRestriction.Moderate : YouTubeRestriction.Strict;

    public static bool SharedVideosBlocked => Volatile.Read(ref SharedVideos) == 1;

    public static event Action? VideosBecameBlocked;

    private static int SharedValue;
    private static int SharedVideos;

    public static void Reassert()
    {
        var mode = Shared;
        SafeSearchHostsUpdater.Ensure(mode, SharedVideosBlocked);
        BrowserPolicies.Apply(mode);
    }

    public void Start()
    {
        Tick();
        _timer = new Timer(_ => Tick(), null, YouTubeSchedule.CheckInterval, YouTubeSchedule.CheckInterval);
    }

    public void Dispose() => _timer?.Dispose();

    private void Tick()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1)
        {
            return;
        }

        try
        {
            var fresh = ReadNetwork();
            DateTimeOffset? network;
            lock (_gate)
            {
                if (fresh is not null)
                {
                    _sampledNetwork = fresh;
                    _sampledTick = Environment.TickCount64;
                    network = fresh;
                }
                else
                {
                    var age = _sampledNetwork is null
                        ? TimeSpan.Zero
                        : TimeSpan.FromMilliseconds(Environment.TickCount64 - _sampledTick);
                    network = YouTubeSchedule.CarryNetwork(_sampledNetwork, age, fresh);
                }
            }

            var now = DateTimeOffset.UtcNow;
            var mode = YouTubeSchedule.Choose(now, network);
            var videosBlocked = VideoSchedule.Choose(now, network);
            Apply(mode, videosBlocked);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("YouTube mode check failed (" + ex.GetType().Name + ").");
            if (_applied is null || _videosApplied is null)
            {
                Apply(YouTubeRestriction.Strict, videosBlocked: true);
            }
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
        }
    }

    private void Apply(YouTubeRestriction mode, bool videosBlocked)
    {
        Current = mode;
        Volatile.Write(ref SharedValue, mode == YouTubeRestriction.Moderate ? 1 : 0);
        Volatile.Write(ref SharedVideos, videosBlocked ? 1 : 0);
        _state.SetYouTube(mode);
        _state.SetVideosBlocked(videosBlocked);
        var youtubeChanged = _applied != mode;
        var videosChanged = _videosApplied != videosBlocked;
        SafeSearchHostsUpdater.Ensure(mode, videosBlocked);
        BrowserPolicies.Apply(mode);
        if (!youtubeChanged && !videosChanged)
        {
            return;
        }

        var enteredVideoBlock = videosBlocked && _videosApplied != true;
        _applied = mode;
        _videosApplied = videosBlocked;
        SystemDns.FlushCache();
        if (youtubeChanged)
        {
            ServiceLog.Write(mode == YouTubeRestriction.Moderate
                ? "YouTube Restricted Mode is moderate."
                : "YouTube Restricted Mode is strict.");
        }

        if (videosChanged)
        {
            ServiceLog.Write(videosBlocked
                ? "Videos are blocked until 12:00pm Singapore time."
                : "The before-noon video block is off.");
        }

        if (enteredVideoBlock)
        {
            VideosBecameBlocked?.Invoke();
        }
    }

    private static DateTimeOffset? ReadNetwork()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            var task = NetworkClock.TryReadAsync(cancel.Token);
            task.Wait(cancel.Token);
            return task.Result;
        }
        catch
        {
            return null;
        }
    }
}
