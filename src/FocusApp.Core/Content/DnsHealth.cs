namespace FocusApp.Core.Content;

/// <summary>
/// A local DNS answer is useful when it is a real reply, not a failure or a timeout.
/// Two working lookups out of three means the resolver is healthy.
/// </summary>
public static class DnsHealth
{
    public static bool ResponseIsUseful(ReadOnlySpan<byte> response)
    {
        if (response.Length < 12)
        {
            return false;
        }

        var rcode = response[3] & 0x0F;
        var answers = (response[6] << 8) | response[7];
        return rcode == 0 && answers > 0;
    }

    public static bool IsHealthy(int usefulAnswers, int asked) =>
        asked > 0 && usefulAnswers >= 2;
}
