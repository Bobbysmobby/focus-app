using System.Net;
using FocusApp.Core.Content;

namespace FocusApp.Core.Tests;

public class AdapterDnsPlanTests
{
    [Fact]
    public void An_adapter_already_using_focus_is_not_rewritten()
    {
        Assert.False(AdapterDnsPlan.NeedsIpv4Change([IPAddress.Loopback]));
        Assert.False(AdapterDnsPlan.NeedsIpv6Change([IPAddress.IPv6Loopback], listeningOnIpv6: true));
        Assert.False(AdapterDnsPlan.NeedsIpv6Change([], listeningOnIpv6: false));
        Assert.False(AdapterDnsPlan.NeedsIpv6Change([IPAddress.Parse("fe80::1")], listeningOnIpv6: false));
        Assert.False(AdapterDnsPlan.NeedsIpv6Change([IPAddress.Parse("2001:db8::1")], listeningOnIpv6: false));
    }

    [Fact]
    public void Dns_is_set_only_when_it_is_actually_wrong()
    {
        Assert.True(AdapterDnsPlan.NeedsIpv4Change([]));
        Assert.True(AdapterDnsPlan.NeedsIpv4Change([IPAddress.Parse("192.168.1.1")]));
        Assert.True(AdapterDnsPlan.NeedsIpv4Change([IPAddress.Loopback, IPAddress.Parse("8.8.8.8")]));
        Assert.True(AdapterDnsPlan.NeedsIpv6Change([], listeningOnIpv6: true));
        Assert.True(AdapterDnsPlan.NeedsIpv6Change([IPAddress.Parse("2001:db8::1")], listeningOnIpv6: true));
        Assert.True(AdapterDnsPlan.NeedsIpv6Change([IPAddress.IPv6Loopback], listeningOnIpv6: false));
    }
}
