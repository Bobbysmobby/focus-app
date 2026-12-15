using System.Net;
using System.Net.Sockets;
using FocusApp.Core.Content;

namespace FocusApp.Service.Content;

/// <summary>
/// Reads the Date header over HTTPS. Name lookup uses the system resolver, which still
/// works on a network that blocks 1.1.1.1. A loopback answer is not used.
/// </summary>
internal static class NetworkClock
{
    private static readonly string[] Hosts = ["www.microsoft.com", "github.com"];

    public static async Task<DateTimeOffset?> TryReadAsync(CancellationToken token)
    {
        foreach (var host in Hosts)
        {
            try
            {
                var when = await ReadHost(host, token);
                if (when is not null && YouTubeSchedule.IsPlausible(when.Value))
                {
                    return when;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return null;
            }
            catch
            {
                // The next host may still answer.
            }
        }

        return null;
    }

    private static async Task<DateTimeOffset?> ReadHost(string host, CancellationToken token)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectCallback = async (context, connectToken) =>
            {
                var ip = await Resolve(context.DnsEndPoint.Host, connectToken);
                if (ip is null)
                {
                    throw new HttpRequestException("No address.");
                }

                var socket = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                await socket.ConnectAsync(ip, context.DnsEndPoint.Port, connectToken);
                return new NetworkStream(socket, ownsSocket: true);
            },
        };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(4) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://" + host + "/");
        request.Headers.UserAgent.ParseAdd("Focus");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        return response.Headers.Date;
    }

    private static async Task<IPAddress?> Resolve(string host, CancellationToken token)
    {
        if (IPAddress.TryParse(host, out var literal))
        {
            return IPAddress.IsLoopback(literal) ? null : literal;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(3));
        var entries = await Dns.GetHostAddressesAsync(host, limit.Token);
        return entries.FirstOrDefault(address => !IPAddress.IsLoopback(address));
    }
}
