namespace FocusApp.Core.Content;

/// <summary>
/// Videos stay blocked from 00:00:00 through 11:59:59 in Singapore (UTC+8), every day.
/// The PC's time zone is not used. The same internet-time check as YouTube Restricted Mode applies.
/// If the time cannot be trusted, videos stay blocked. There is no user toggle.
/// </summary>
public static class VideoSchedule
{
    public const string Notice = "Videos are blocked until 12:00pm";

    public static readonly TimeSpan SingaporeOffset = YouTubeSchedule.SingaporeOffset;

    public static bool IsBlockedAt(DateTimeOffset instant) =>
        instant.ToOffset(SingaporeOffset).Hour < 12;

    /// <summary>
    /// True when videos must stay blocked. A missing or implausible clock defaults to blocked.
    /// A Windows clock more than five minutes from network time loses to the network time.
    /// </summary>
    public static bool Choose(DateTimeOffset systemUtc, DateTimeOffset? networkUtc)
    {
        try
        {
            var networkOk = networkUtc is not null && YouTubeSchedule.IsPlausible(networkUtc.Value);
            var systemOk = YouTubeSchedule.IsPlausible(systemUtc);
            if (!networkOk && !systemOk)
            {
                return true;
            }

            if (networkOk && systemOk)
            {
                var skew = (networkUtc!.Value - systemUtc).Duration();
                if (skew > YouTubeSchedule.TamperLimit)
                {
                    return IsBlockedAt(networkUtc.Value);
                }
            }

            if (!networkOk)
            {
                return IsBlockedAt(systemUtc);
            }

            return IsBlockedAt(YouTubeSchedule.TrustedUtc(systemUtc, networkUtc));
        }
        catch
        {
            return true;
        }
    }
}
