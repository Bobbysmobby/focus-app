using FocusApp.Core.Content;

namespace FocusApp.Core.Tests;

public class YouTubeScheduleTests
{
    private static readonly TimeSpan Singapore = TimeSpan.FromHours(8);

    [Fact]
    public void Weekend_boundaries_use_singapore_time()
    {
        Assert.Equal(YouTubeRestriction.Strict, Mode(2026, 12, 18, 23, 59, 59));
        Assert.Equal(YouTubeRestriction.Moderate, Mode(2026, 12, 19, 0, 0, 0));
        Assert.Equal(YouTubeRestriction.Moderate, Mode(2026, 12, 19, 12, 0, 0));
        Assert.Equal(YouTubeRestriction.Moderate, Mode(2026, 12, 20, 23, 59, 59));
        Assert.Equal(YouTubeRestriction.Strict, Mode(2026, 12, 21, 0, 0, 0));
        Assert.Equal(YouTubeRestriction.Strict, Mode(2026, 12, 16, 15, 0, 0));
    }

    [Fact]
    public void The_pc_timezone_does_not_choose_the_day()
    {
        // Friday 09:00 in UTC-7 is Saturday 00:00 in Singapore.
        var pacific = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.FromHours(-7));

        Assert.Equal(DayOfWeek.Friday, pacific.DayOfWeek);
        Assert.Equal(YouTubeRestriction.Moderate, YouTubeSchedule.ForUtc(pacific));
        Assert.Equal(YouTubeRestriction.Strict, YouTubeSchedule.ForUtc(pacific.AddSeconds(-1)));
    }

    [Fact]
    public void A_clock_more_than_five_minutes_off_loses_to_network_time()
    {
        var saturday = At(2026, 12, 19, 0, 3, 0);
        var friday = At(2026, 12, 18, 23, 50, 0);
        var monday = At(2026, 12, 21, 0, 3, 0);
        var sunday = At(2026, 12, 20, 23, 50, 0);

        Assert.Equal(YouTubeRestriction.Strict, YouTubeSchedule.Choose(saturday, friday));
        Assert.Equal(YouTubeRestriction.Moderate, YouTubeSchedule.Choose(monday, sunday));
        Assert.Equal(YouTubeRestriction.Moderate, YouTubeSchedule.Choose(saturday, saturday.AddMinutes(5)));
        Assert.Equal(YouTubeRestriction.Strict, YouTubeSchedule.Choose(monday, null));
        Assert.Equal(YouTubeRestriction.Moderate, YouTubeSchedule.Choose(saturday, null));
    }

    [Fact]
    public void A_missing_or_old_network_time_falls_back_to_the_system_clock()
    {
        var saturday = At(2026, 12, 19, 0, 0, 0);
        var wednesday = At(2026, 12, 16, 12, 0, 0);

        Assert.Null(YouTubeSchedule.CarryNetwork(null, TimeSpan.FromMinutes(1), null));
        Assert.Null(YouTubeSchedule.CarryNetwork(saturday, TimeSpan.FromMinutes(16), null));
        Assert.Null(YouTubeSchedule.CarryNetwork(saturday, TimeSpan.FromMinutes(-1), null));
        Assert.Equal(saturday.AddMinutes(10), YouTubeSchedule.CarryNetwork(saturday, TimeSpan.FromMinutes(10), null));

        var remembered = YouTubeSchedule.CarryNetwork(saturday, TimeSpan.FromMinutes(10), null);
        Assert.Equal(YouTubeRestriction.Moderate, YouTubeSchedule.Choose(wednesday, remembered));
        Assert.Equal(YouTubeRestriction.Strict, YouTubeSchedule.Choose(wednesday, YouTubeSchedule.CarryNetwork(saturday, TimeSpan.FromMinutes(16), null)));
        Assert.Equal(YouTubeRestriction.Strict, YouTubeSchedule.Choose(wednesday, new DateTimeOffset(1999, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        Assert.Equal(YouTubeRestriction.Moderate, YouTubeSchedule.Choose(saturday, new DateTimeOffset(1999, 1, 1, 0, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void The_check_is_at_least_every_minute_and_modes_keep_their_addresses()
    {
        Assert.True(YouTubeSchedule.CheckInterval <= TimeSpan.FromMinutes(1));
        Assert.Equal(1, YouTubeSchedule.PolicyValue(YouTubeRestriction.Moderate));
        Assert.Equal(2, YouTubeSchedule.PolicyValue(YouTubeRestriction.Strict));
        Assert.Equal("216.239.38.119", YouTubeSchedule.Address(YouTubeRestriction.Moderate));
        Assert.Equal("216.239.38.120", YouTubeSchedule.Address(YouTubeRestriction.Strict));
        Assert.Equal("restrictmoderate.youtube.com", YouTubeSchedule.Host(YouTubeRestriction.Moderate));
        Assert.Equal("restrict.youtube.com", YouTubeSchedule.Host(YouTubeRestriction.Strict));
    }

    private static YouTubeRestriction Mode(int year, int month, int day, int hour, int minute, int second) =>
        YouTubeSchedule.ForUtc(At(year, month, day, hour, minute, second));

    private static DateTimeOffset At(int year, int month, int day, int hour, int minute, int second) =>
        new(year, month, day, hour, minute, second, Singapore);
}
