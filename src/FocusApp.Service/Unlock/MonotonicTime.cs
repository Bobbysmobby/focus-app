using System.Runtime.InteropServices;

namespace FocusApp.Service.Unlock;

internal static class MonotonicTime
{
    public static long Seconds()
    {
        try
        {
            if (QueryInterruptTime(out var ticks))
            {
                return (long)(ticks / 10_000_000);
            }
        }
        catch
        {
            // Fall through to the tick count.
        }

        return Environment.TickCount64 / 1000;
    }

    [DllImport("kernel32.dll")]
    private static extern bool QueryInterruptTime(out ulong time);
}
