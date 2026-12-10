namespace FocusApp.Core.Unlock;

/// <summary>
/// 24-hour wait that ignores the Windows clock. Time counts only while it is observed
/// on a monotonic clock, and only as far as an internet time check agrees.
/// Moving the clock forward or back does not finish the wait early.
/// </summary>
public sealed class UnlockClock
{
    public const long WaitSeconds = 24 * 60 * 60;

    public const long UninstallWindowSeconds = 60 * 60;

    public long AccumulatedSeconds { get; set; }

    public long SegmentStart { get; set; }

    public long LastMonotonic { get; set; }

    public bool Started { get; set; }

    public long TrustedNetworkSeconds { get; set; }

    public long? NetworkAnchorUnix { get; set; }

    public long NetworkAnchorMonotonic { get; set; }

    public long MonotonicElapsed =>
        Started ? AccumulatedSeconds + Math.Max(0, LastMonotonic - SegmentStart) : 0;

    public long RemainingSeconds(long required)
    {
        var done = Math.Min(MonotonicElapsed, TrustedNetworkSeconds);
        var left = required - done;
        return left < 0 ? 0 : left;
    }

    public bool IsDue(long required) =>
        MonotonicElapsed >= required && TrustedNetworkSeconds >= required;

    public bool NeedsTimeCheck => TrustedNetworkSeconds + 90 < MonotonicElapsed;

    /// <summary>
    /// <paramref name="monotonicNow"/> is seconds from a clock that resets on boot and does not follow the wall clock.
    /// A value lower than the last sample is a reboot. The gap while the PC was off is not counted.
    /// <paramref name="networkUnix"/> is seconds from an HTTPS Date header, or null when the check failed.
    /// </summary>
    public void Observe(long monotonicNow, long? networkUnix)
    {
        if (!Started)
        {
            Started = true;
            SegmentStart = monotonicNow;
            LastMonotonic = monotonicNow;
            NetworkAnchorUnix = networkUnix;
            NetworkAnchorMonotonic = monotonicNow;
            return;
        }

        if (monotonicNow < LastMonotonic)
        {
            AccumulatedSeconds += Math.Max(0, LastMonotonic - SegmentStart);
            SegmentStart = monotonicNow;
            LastMonotonic = monotonicNow;
            NetworkAnchorUnix = networkUnix;
            NetworkAnchorMonotonic = monotonicNow;
            return;
        }

        LastMonotonic = monotonicNow;
        if (networkUnix is not long unix)
        {
            return;
        }

        if (NetworkAnchorUnix is not long anchor)
        {
            NetworkAnchorUnix = unix;
            NetworkAnchorMonotonic = monotonicNow;
            return;
        }

        if (unix < anchor)
        {
            return;
        }

        var monoDelta = monotonicNow - NetworkAnchorMonotonic;
        if (monoDelta <= 0)
        {
            return;
        }

        var credit = Math.Min(unix - anchor, monoDelta);
        TrustedNetworkSeconds += credit;
        NetworkAnchorUnix = anchor + credit;
        NetworkAnchorMonotonic = monotonicNow;
    }
}
