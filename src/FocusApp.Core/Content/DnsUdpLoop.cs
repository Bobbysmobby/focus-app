using System.Net.Sockets;

namespace FocusApp.Core.Content;

/// <summary>
/// UDP receive loop that keeps answering after a closed client port or a transient socket error.
/// </summary>
public static class DnsUdpLoop
{
    public static Task RunAsync(
        UdpClient client,
        Action<UdpReceiveResult> onPacket,
        CancellationToken cancel,
        Action<string>? log = null)
    {
        DnsLoopGuard.DisableUdpConnReset(client.Client);
        return RunAsync(token => client.ReceiveAsync(token).AsTask(), onPacket, cancel, log);
    }

    public static async Task RunAsync(
        Func<CancellationToken, Task<UdpReceiveResult>> receive,
        Action<UdpReceiveResult> onPacket,
        CancellationToken cancel,
        Action<string>? log = null)
    {
        var logger = new DnsLoopLog(log);
        var consecutiveNonReset = 0;
        while (!cancel.IsCancellationRequested)
        {
            UdpReceiveResult received;
            try
            {
                received = await receive(cancel).ConfigureAwait(false);
                consecutiveNonReset = 0;
            }
            catch (Exception ex)
            {
                if (DnsLoopGuard.ShouldStop(ex, cancel.IsCancellationRequested))
                {
                    break;
                }

                logger.Write("DNS UDP receive recovered: " + ex.GetType().Name + ".");
                if (!DnsLoopGuard.IsConnectionReset(ex))
                {
                    consecutiveNonReset++;
                    if (DnsLoopGuard.ShouldDelay(ex, consecutiveNonReset))
                    {
                        try
                        {
                            await Task.Delay(50, cancel).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException)
                        {
                            break;
                        }
                    }
                }

                continue;
            }

            try
            {
                onPacket(received);
            }
            catch
            {
                // One bad packet must not stop the filter.
            }
        }
    }
}
