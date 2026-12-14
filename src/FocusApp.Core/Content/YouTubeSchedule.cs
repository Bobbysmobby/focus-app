namespace FocusApp.Core.Content;

public enum YouTubeRestriction
{
    Strict,
    Moderate,
}

/// <summary>
/// YouTube is moderate only from Saturday 00:00 through Sunday 23:59:59 in Singapore (UTC+8).
/// The PC's time zone is not used. A network time more than five minutes from the Windows clock wins.
/// </summary>
public static class YouTubeSchedule
{
    public const string StrictHost = "restrict.youtube.com";
    public const string ModerateHost = "restrictmoderate.youtube.com";
    public const string StrictAddress = "216.239.38.120";
    public const string ModerateAddress = "216.239.38.119";

    public static readonly TimeSpan SingaporeOffset = TimeSpan.FromHours(8);
    public static readonly TimeSpan TamperLimit = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan RememberedNetwork = TimeSpan.FromMinutes(15);

    public static string Host(YouTubeRestriction mode) =>
        mode == YouTubeRestriction.Moderate ? ModerateHost : StrictHost;

    public static string Address(YouTubeRestriction mode) =>
        mode == YouTubeRestriction.Moderate ? ModerateAddress : StrictAddress;

    /// <summary>Chrome and Edge ForceYouTubeRestrict. 1 is moderate. 2 is strict.</summary>
    public static int PolicyValue(YouTubeRestriction mode) =>
        mode == YouTubeRestriction.Moderate ? 1 : 2;

    public static YouTubeRestriction ForUtc(DateTimeOffset instant)
    {
        var singapore = instant.ToOffset(SingaporeOffset);
        return singapore.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday
            ? YouTubeRestriction.Moderate
            : YouTubeRestriction.Strict;
    }

    public static bool IsPlausible(DateTimeOffset instant) => instant.Year is >= 2024 and <= 2100;

    /// <summary>
    /// A fresh network time replaces a remembered one. A remembered sample is kept only while it is still recent.
    /// </summary>
    public static DateTimeOffset? CarryNetwork(DateTimeOffset? sampledUtc, TimeSpan age, DateTimeOffset? freshUtc)
    {
        if (freshUtc is not null && IsPlausible(freshUtc.Value))
        {
            return freshUtc;
        }

        if (sampledUtc is null || !IsPlausible(sampledUtc.Value) || age < TimeSpan.Zero || age > RememberedNetwork)
        {
            return null;
        }

        return sampledUtc.Value + age;
    }

    public static DateTimeOffset TrustedUtc(DateTimeOffset systemUtc, DateTimeOffset? networkUtc)
    {
        if (networkUtc is null || !IsPlausible(networkUtc.Value))
        {
            return systemUtc;
        }

        var skew = (networkUtc.Value - systemUtc).Duration();
        return skew > TamperLimit ? networkUtc.Value : systemUtc;
    }

    public static YouTubeRestriction Choose(DateTimeOffset systemUtc, DateTimeOffset? networkUtc)
    {
        try
        {
            return ForUtc(TrustedUtc(systemUtc, networkUtc));
        }
        catch
        {
            return YouTubeRestriction.Strict;
        }
    }
}
