namespace FocusApp.Service.Unlock;

internal static class NetworkTime
{
    private static readonly string[] Urls =
    [
        "https://www.cloudflare.com/",
        "https://www.microsoft.com/",
        "https://www.google.com/",
    ];

    public static async Task<long?> UnixSeconds(CancellationToken cancel)
    {
        var samples = new List<long>();
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        foreach (var url in Urls)
        {
            try
            {
                using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel);
                if (response.Headers.Date is { } date)
                {
                    samples.Add(date.ToUnixTimeSeconds());
                }
            }
            catch
            {
                // One site being unreachable is not a clock.
            }
        }

        if (samples.Count < 2)
        {
            return null;
        }

        samples.Sort();
        var median = samples[samples.Count / 2];
        if (samples.Any(sample => Math.Abs(sample - median) > 300))
        {
            return null;
        }

        return median;
    }
}
