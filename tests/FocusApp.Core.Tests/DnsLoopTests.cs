using System.Net;
using System.Net.Sockets;
using FocusApp.Core.Content;

namespace FocusApp.Core.Tests;

public class DnsLoopTests
{
    [Fact]
    public void Shutdown_errors_stop_the_loop_and_resets_do_not()
    {
        Assert.True(DnsLoopGuard.ShouldStop(new OperationCanceledException(), canceled: false));
        Assert.True(DnsLoopGuard.ShouldStop(new ObjectDisposedException("udp"), canceled: false));
        Assert.True(DnsLoopGuard.ShouldStop(null, canceled: true));
        Assert.False(DnsLoopGuard.ShouldStop(new SocketException((int)SocketError.ConnectionReset), canceled: false));
        Assert.False(DnsLoopGuard.ShouldStop(new SocketException((int)SocketError.MessageSize), canceled: false));
        Assert.True(DnsLoopGuard.IsConnectionReset(new SocketException((int)SocketError.ConnectionReset)));
        Assert.False(DnsLoopGuard.ShouldDelay(new SocketException((int)SocketError.ConnectionReset), 5));
        Assert.True(DnsLoopGuard.ShouldDelay(new SocketException((int)SocketError.MessageSize), 2));
        Assert.False(DnsLoopGuard.ShouldDelay(new SocketException((int)SocketError.MessageSize), 1));
    }

    [Fact]
    public async Task Connection_reset_does_not_stop_the_next_answer()
    {
        var query = DnsWire.BuildQuery(0x2222, "pornhub.com");
        var remote = new IPEndPoint(IPAddress.Loopback, 53000);
        var calls = 0;
        UdpReceiveResult? answered = null;
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(3));

        var loop = DnsUdpLoop.RunAsync(
            async token =>
            {
                var n = Interlocked.Increment(ref calls);
                if (n == 1)
                {
                    throw new SocketException((int)SocketError.ConnectionReset);
                }

                if (n == 2)
                {
                    return new UdpReceiveResult(query, remote);
                }

                await Task.Delay(Timeout.Infinite, token);
                throw new OperationCanceledException(token);
            },
            received => answered = received,
            cancel.Token);

        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (answered is null && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        cancel.Cancel();
        await loop;

        Assert.NotNull(answered);
        Assert.Equal(query, answered.Value.Buffer);
        Assert.True(calls >= 2);
        var reply = DnsWire.NameError(answered.Value.Buffer);
        Assert.Equal(3, DnsWire.ResponseCode(reply));
    }

    [Fact]
    public async Task A_closed_client_port_still_leaves_later_queries_answered()
    {
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        DnsLoopGuard.DisableUdpConnReset(server.Client);
        var port = ((IPEndPoint)server.Client.LocalEndPoint!).Port;
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var loop = DnsUdpLoop.RunAsync(
            server,
            received =>
            {
                var reply = DnsWire.NameError(received.Buffer);
                if (reply.Length > 0)
                {
                    server.Send(reply, reply.Length, received.RemoteEndPoint);
                }
            },
            cancel.Token);

        var query = DnsWire.BuildQuery(0x3333, "chess.com");
        using (var closed = new UdpClient())
        {
            closed.Send(query, query.Length, new IPEndPoint(IPAddress.Loopback, port));
        }

        await Task.Delay(80);

        using var client = new UdpClient();
        client.Client.ReceiveTimeout = 2000;
        client.Send(query, query.Length, new IPEndPoint(IPAddress.Loopback, port));
        var from = new IPEndPoint(IPAddress.Any, 0);
        var response = client.Receive(ref from);

        cancel.Cancel();
        try
        {
            await loop;
        }
        catch (OperationCanceledException)
        {
        }

        Assert.Equal(0x33, response[0]);
        Assert.Equal(0x33, response[1]);
        Assert.Equal(3, DnsWire.ResponseCode(response));
    }
}
