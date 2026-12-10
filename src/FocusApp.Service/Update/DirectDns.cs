using System.Net;
using System.Net.Sockets;
using FocusApp.Core.Update;

namespace FocusApp.Service.Update;

/// <summary>
/// Looks up names by talking to 1.1.1.1 directly, so an update still downloads
/// when the PC's own DNS is broken.
/// </summary>
internal static class DirectDns
{
    private static readonly IPAddress Cloudflare = IPAddress.Parse("1.1.1.1");
    private static readonly IPAddress Google = IPAddress.Parse("8.8.8.8");

    public static async Task<IPAddress?> Resolve(string host, CancellationToken cancel)
    {
        if (IPAddress.TryParse(host, out var literal))
        {
            return literal;
        }

        var viaDoh = await QueryDoh(host, cancel);
        if (viaDoh is not null)
        {
            return viaDoh;
        }

        return QueryUdp(host, Cloudflare) ?? QueryUdp(host, Google);
    }

    private static async Task<IPAddress?> QueryDoh(string host, CancellationToken cancel)
    {
        try
        {
            var handler = new SocketsHttpHandler
            {
                ConnectCallback = async (_, token) =>
                {
                    var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                    await socket.ConnectAsync(Cloudflare, 443, token);
                    return new NetworkStream(socket, ownsSocket: true);
                },
            };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                "https://cloudflare-dns.com/dns-query?name=" + Uri.EscapeDataString(host) + "&type=A");
            request.Headers.Accept.ParseAdd("application/dns-json");
            using var response = await client.SendAsync(request, cancel);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            return DohAnswer.FirstIPv4(await response.Content.ReadAsStringAsync(cancel));
        }
        catch
        {
            return null;
        }
    }

    private static IPAddress? QueryUdp(string host, IPAddress upstream)
    {
        try
        {
            var query = FocusApp.Core.Content.DnsWire.BuildQuery(0x5100, host);
            using var client = new UdpClient();
            client.Client.ReceiveTimeout = 1500;
            client.Client.SendTimeout = 1500;
            client.Connect(upstream, 53);
            client.Send(query, query.Length);
            var remote = new IPEndPoint(IPAddress.Any, 0);
            var response = client.Receive(ref remote);
            return FirstAnswer(response);
        }
        catch
        {
            return null;
        }
    }

    private static IPAddress? FirstAnswer(byte[] response)
    {
        if (!FocusApp.Core.Content.DnsHealth.ResponseIsUseful(response))
        {
            return null;
        }

        // Walk labels until the first A record. Compression pointers are followed once.
        var offset = 12;
        if (!SkipName(response, ref offset) || offset + 4 > response.Length)
        {
            return null;
        }

        offset += 4;
        var answers = (response[6] << 8) | response[7];
        for (var i = 0; i < answers && offset + 12 <= response.Length; i++)
        {
            if (!SkipName(response, ref offset) || offset + 10 > response.Length)
            {
                return null;
            }

            var type = (response[offset] << 8) | response[offset + 1];
            var length = (response[offset + 8] << 8) | response[offset + 9];
            offset += 10;
            if (offset + length > response.Length)
            {
                return null;
            }

            if (type == 1 && length == 4)
            {
                return new IPAddress(response.AsSpan(offset, 4));
            }

            offset += length;
        }

        return null;
    }

    private static bool SkipName(byte[] packet, ref int offset)
    {
        var hops = 0;
        while (offset < packet.Length && hops < 16)
        {
            var length = packet[offset];
            if (length == 0)
            {
                offset++;
                return true;
            }

            if ((length & 0xC0) == 0xC0)
            {
                offset += 2;
                return offset <= packet.Length;
            }

            offset += 1 + length;
            hops++;
        }

        return false;
    }
}
