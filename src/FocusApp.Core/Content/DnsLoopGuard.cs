using System.Net.Sockets;

namespace FocusApp.Core.Content;

/// <summary>
/// Windows reports ICMP port-unreachable as WSAECONNRESET on the next UDP receive.
/// That error must not stop the DNS listener. Only shutdown should end the loop.
/// </summary>
public static class DnsLoopGuard
{
    /// <summary>SIO_UDP_CONNRESET. Clears the Windows UDP connection-reset behavior.</summary>
    public const int SioUdpConnReset = -1744830452;

    public static void DisableUdpConnReset(Socket socket)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            socket.IOControl((IOControlCode)SioUdpConnReset, [0, 0, 0, 0], null);
        }
        catch
        {
            // Startup must continue even if this ioctl is unavailable.
        }
    }

    public static bool ShouldStop(Exception? error, bool canceled)
    {
        if (canceled)
        {
            return true;
        }

        return error is OperationCanceledException or ObjectDisposedException;
    }

    public static bool IsConnectionReset(Exception error) =>
        error is SocketException socket
        && socket.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionRefused;

    public static bool ShouldDelay(Exception error, int consecutiveNonReset) =>
        !IsConnectionReset(error) && consecutiveNonReset >= 2;
}

/// <summary>Writes a DNS loop error at most once every 30 seconds.</summary>
public sealed class DnsLoopLog
{
    private readonly Action<string>? _write;
    private DateTime _next = DateTime.MinValue;

    public DnsLoopLog(Action<string>? write) => _write = write;

    public void Write(string message)
    {
        var now = DateTime.UtcNow;
        if (now < _next)
        {
            return;
        }

        _next = now.AddSeconds(30);
        _write?.Invoke(message);
    }
}
