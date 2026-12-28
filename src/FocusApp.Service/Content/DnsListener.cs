using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using FocusApp.Core.Content;

namespace FocusApp.Service.Content;

internal sealed class DnsListener : IDisposable
{
    private static readonly IPAddress FamilyA = IPAddress.Parse("1.1.1.3");
    private static readonly IPAddress FamilyB = IPAddress.Parse("1.0.0.3");
    private static readonly IPAddress Regular = IPAddress.Parse("1.1.1.1");
    private static readonly IPAddress RegularB = IPAddress.Parse("1.0.0.1");
    private static readonly IPAddress Google = IPAddress.Parse("8.8.8.8");

    private readonly FilterState _state;
    private readonly Action<string> _onBlocked;
    private readonly Action _onFamilyFallback;
    private readonly CancellationTokenSource _cancel = new();
    private readonly List<UdpClient> _udp = [];
    private readonly List<TcpListener> _tcp = [];
    private readonly SemaphoreSlim _slots = new(48);

    public DnsListener(FilterState state, Action<string> onBlocked, Action onFamilyFallback)
    {
        _state = state;
        _onBlocked = onBlocked;
        _onFamilyFallback = onFamilyFallback;
    }

    public bool IPv4Ready { get; private set; }

    public bool IPv6Ready { get; private set; }

    public bool Start()
    {
        IPv4Ready = TryUdp(IPAddress.Loopback);
        IPv6Ready = TryUdp(IPAddress.IPv6Loopback);
        TryTcp(IPAddress.Loopback);
        if (IPv6Ready)
        {
            TryTcp(IPAddress.IPv6Loopback);
        }

        if (!IPv4Ready)
        {
            Dispose();
            return false;
        }

        return true;
    }

    public void Dispose()
    {
        _cancel.Cancel();
        foreach (var client in _udp)
        {
            try
            {
                client.Dispose();
            }
            catch
            {
                // Already closed.
            }
        }

        foreach (var listener in _tcp)
        {
            try
            {
                listener.Stop();
            }
            catch
            {
                // Already closed.
            }
        }

        _slots.Dispose();
    }

    private bool TryUdp(IPAddress address)
    {
        try
        {
            var client = new UdpClient(address.AddressFamily);
            if (address.AddressFamily == AddressFamily.InterNetworkV6)
            {
                client.Client.DualMode = false;
            }

            client.Client.ExclusiveAddressUse = true;
            DnsLoopGuard.DisableUdpConnReset(client.Client);
            client.Client.Bind(new IPEndPoint(address, 53));
            _udp.Add(client);
            _ = Task.Run(() => UdpLoop(client));
            return true;
        }
        catch (Exception ex)
        {
            ServiceLog.Write("DNS port 53 could not be opened: " + ex.Message);
            return false;
        }
    }

    private bool TryTcp(IPAddress address)
    {
        try
        {
            var listener = new TcpListener(address, 53);
            listener.Start();
            _tcp.Add(listener);
            _ = Task.Run(() => TcpLoop(listener));
            return true;
        }
        catch (Exception ex)
        {
            ServiceLog.Write("DNS port 53 (TCP) could not be opened: " + ex.Message);
            return false;
        }
    }

    private Task UdpLoop(UdpClient client) =>
        DnsUdpLoop.RunAsync(client, received => HandleUdp(client, received), _cancel.Token, ServiceLog.Write);

    private void HandleUdp(UdpClient client, UdpReceiveResult received)
    {
        if (!_slots.Wait(0))
        {
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                var reply = Answer(received.Buffer);
                if (reply.Length > 0 && !_cancel.IsCancellationRequested)
                {
                    client.Send(reply, reply.Length, received.RemoteEndPoint);
                }
            }
            catch
            {
                // A closed client port or a disposed socket must not stop the filter.
            }
            finally
            {
                try
                {
                    _slots.Release();
                }
                catch (ObjectDisposedException)
                {
                    // The listener is shutting down.
                }
            }
        });
    }

    private async Task TcpLoop(TcpListener listener)
    {
        var logger = new DnsLoopLog(ServiceLog.Write);
        var consecutiveFailures = 0;
        while (!_cancel.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(_cancel.Token);
                consecutiveFailures = 0;
            }
            catch (Exception ex)
            {
                if (DnsLoopGuard.ShouldStop(ex, _cancel.IsCancellationRequested))
                {
                    break;
                }

                logger.Write("DNS TCP accept recovered: " + ex.GetType().Name + ".");
                consecutiveFailures++;
                if (consecutiveFailures >= 2)
                {
                    try
                    {
                        await Task.Delay(50, _cancel.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }

                continue;
            }

            _ = Task.Run(() => ServeTcp(client));
        }
    }

    private void ServeTcp(TcpClient client)
    {
        using (client)
        {
            try
            {
                using var stream = client.GetStream();
                var lengthBytes = new byte[2];
                if (!ReadExact(stream, lengthBytes))
                {
                    return;
                }

                var length = BinaryPrimitives.ReadUInt16BigEndian(lengthBytes);
                if (length is 0 or > 4096)
                {
                    return;
                }

                var query = new byte[length];
                if (!ReadExact(stream, query))
                {
                    return;
                }

                var reply = Answer(query);
                if (reply.Length == 0 || reply.Length > 4096)
                {
                    return;
                }

                var prefix = new byte[2];
                BinaryPrimitives.WriteUInt16BigEndian(prefix, (ushort)reply.Length);
                stream.Write(prefix);
                stream.Write(reply);
            }
            catch
            {
                // The browser closed the connection.
            }
        }
    }

    private byte[] Answer(byte[] query)
    {
        if (!DnsWire.TryReadQuestion(query, out var name, out _))
        {
            return [];
        }

        var decision = ContentFilter.Decide(name, null, _state.Snapshot());
        if (decision.Action == ContentAction.Block)
        {
            _onBlocked(decision.Reason);
            return DnsWire.NameError(query);
        }

        if (decision.Action == ContentAction.Rewrite && !string.IsNullOrWhiteSpace(decision.RewriteTarget))
        {
            var synthesized = DnsWire.Alias(query, decision.RewriteTarget, AddressesFor(decision.RewriteTarget));
            if (synthesized.Length > 0)
            {
                return synthesized;
            }

            // A CNAME with no address does not resolve on Windows. Use the upstream reply as-is.
            return Forward(query);
        }

        return Forward(query);
    }

    private List<IPAddress> AddressesFor(string target)
    {
        var found = new List<IPAddress>();
        Collect(target, 1, found);
        Collect(target, 28, found);
        foreach (var known in SafeSearchHosts.KnownAddresses(target))
        {
            if (!found.Any(address => address.Equals(known)))
            {
                var haveFamily = found.Any(address => address.AddressFamily == known.AddressFamily);
                if (!haveFamily)
                {
                    found.Add(known);
                }
            }
        }

        return found;
    }

    private void Collect(string name, ushort type, List<IPAddress> into)
    {
        var query = DnsWire.BuildQuery(0x5101, name, type);
        var response = Forward(query);
        if (response.Length == 0)
        {
            return;
        }

        foreach (var address in DnsWire.ReadAddresses(response))
        {
            if (!address.IsIPv4MappedToIPv6 && !into.Any(existing => existing.Equals(address)))
            {
                into.Add(address);
            }
        }
    }

    private byte[] Forward(byte[] query)
    {
        var family = _state.Family;
        var upstreams = family
            ? new[] { FamilyA, FamilyB, Regular, Google }
            : new[] { Regular, RegularB, Google };
        var familyFailed = false;
        foreach (var upstream in upstreams)
        {
            var response = Ask(upstream, query);
            if (response is not { Length: >= 12 })
            {
                if (family && (upstream.Equals(FamilyA) || upstream.Equals(FamilyB)))
                {
                    familyFailed = true;
                }

                continue;
            }

            if (family && familyFailed && upstream.Equals(Regular))
            {
                _onFamilyFallback();
            }

            return response;
        }

        return ServFail(query);
    }

    private static byte[]? Ask(IPAddress upstream, byte[] query)
    {
        try
        {
            using var client = new UdpClient();
            client.Client.SendTimeout = 1500;
            client.Client.ReceiveTimeout = 1500;
            client.Connect(upstream, 53);
            client.Send(query, query.Length);
            var remote = new IPEndPoint(IPAddress.Any, 0);
            var response = client.Receive(ref remote);
            if (response.Length < 12 || response[0] != query[0] || response[1] != query[1])
            {
                return null;
            }

            return response;
        }
        catch
        {
            return null;
        }
    }

    private static byte[] ServFail(byte[] query)
    {
        if (!DnsWire.TryReadQuestion(query, out _, out var end))
        {
            return [];
        }

        var response = query[..end].ToArray();
        response[2] = (byte)(0x80 | (response[2] & 0x01));
        response[3] = 0x82;
        return response;
    }

    private static bool ReadExact(Stream stream, byte[] buffer)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = stream.Read(buffer, offset, buffer.Length - offset);
            if (read == 0)
            {
                return false;
            }

            offset += read;
        }

        return true;
    }
}
