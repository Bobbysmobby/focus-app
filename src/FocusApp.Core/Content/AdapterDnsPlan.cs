using System.Net;
using System.Net.Sockets;

namespace FocusApp.Core.Content;

/// <summary>
/// Decides whether Focus may run netsh against an adapter. Repeating the same DNS
/// command resets some Wi-Fi drivers, so a correct adapter is left alone.
/// </summary>
public static class AdapterDnsPlan
{
    public static bool NeedsIpv4Change(IReadOnlyList<IPAddress> current) =>
        current.Count != 1 || !IPAddress.Loopback.Equals(current[0]);

    /// <summary>
    /// IPv6 is changed only to point at Focus while it is listening, or to clear a leftover
    /// ::1 when it is not. Any other IPv6 DNS is left as Windows set it.
    /// </summary>
    public static bool NeedsIpv6Change(IReadOnlyList<IPAddress> current, bool listeningOnIpv6)
    {
        var pinnedToUs = current.Count == 1 && IPAddress.IPv6Loopback.Equals(current[0]);
        if (listeningOnIpv6)
        {
            return !pinnedToUs;
        }

        return pinnedToUs;
    }

    public static List<IPAddress> Ipv4(IEnumerable<IPAddress> addresses) =>
        addresses.Where(address => address.AddressFamily == AddressFamily.InterNetwork).ToList();

    public static List<IPAddress> Ipv6(IEnumerable<IPAddress> addresses) =>
        addresses.Where(address => address.AddressFamily == AddressFamily.InterNetworkV6 && !address.IsIPv4MappedToIPv6).ToList();
}
