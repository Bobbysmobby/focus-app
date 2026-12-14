namespace FocusApp.Core.Update;

/// <summary>
/// The first look is 20 seconds after start. If the network is not up yet, the next looks
/// are soon, then the gap grows. A Wi-Fi change should not have to wait four hours.
/// </summary>
public static class UpdateSchedule
{
    public static TimeSpan NextDelay(int attempt)
    {
        if (attempt < 1)
        {
            return TimeSpan.FromSeconds(20);
        }

        return attempt switch
        {
            1 => TimeSpan.FromMinutes(1),
            2 => TimeSpan.FromMinutes(2),
            3 => TimeSpan.FromMinutes(5),
            4 => TimeSpan.FromMinutes(10),
            _ => TimeSpan.FromHours(4),
        };
    }
}
