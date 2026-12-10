using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;
using FocusApp.Core.Ipc;
using FocusApp.Core.Policy;
using FocusApp.Core.Unlock;

namespace FocusApp.Agent;

internal sealed class BlockingClient : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Action _onConnection;
    private readonly Action<PolicyDocument, IReadOnlyList<UnlockStatus>> _onPolicy;
    private readonly Action<string> _onBlocked;
    private readonly Action<string>? _onNotice;
    private readonly object _write = new();
    private CancellationTokenSource? _cancel;
    private NamedPipeClientStream? _pipe;
    private int _connected;

    public BlockingClient(
        Dispatcher dispatcher,
        Action onConnection,
        Action<PolicyDocument, IReadOnlyList<UnlockStatus>> onPolicy,
        Action<string> onBlocked,
        Action<string>? onNotice = null)
    {
        _dispatcher = dispatcher;
        _onConnection = onConnection;
        _onPolicy = onPolicy;
        _onBlocked = onBlocked;
        _onNotice = onNotice;
    }

    public bool IsConnected => Volatile.Read(ref _connected) == 1;

    public void Start()
    {
        _cancel = new CancellationTokenSource();
        _ = Task.Run(() => Loop(_cancel.Token));
    }

    public void ReportSite(string host)
    {
        var name = UrlPrivacy.TryGetHost(host);
        if (name is null)
        {
            return;
        }

        Send(new FocusMessage { Type = "blockDomain", Domain = name });
    }

    public void RequestUninstall() => Send(new FocusMessage { Type = "requestUninstall" });

    public void CancelUnlock(string id) => Send(new FocusMessage { Type = "cancelUnlock", UnlockId = id });

    public void SendPolicy(PolicyDocument policy)
    {
        Send(new FocusMessage { Type = "setPolicy", Policy = policy });
    }

    public void Dispose()
    {
        try
        {
            _cancel?.Cancel();
        }
        catch
        {
            // Already disposed.
        }

        lock (_write)
        {
            _pipe?.Dispose();
            _pipe = null;
        }
    }

    private async Task Loop(CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            NamedPipeClientStream? pipe = null;
            try
            {
                pipe = new NamedPipeClientStream(".", FocusPipe.Name, PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(1500, cancel);
                lock (_write)
                {
                    _pipe = pipe;
                }

                Volatile.Write(ref _connected, 1);
                _ = _dispatcher.BeginInvoke(_onConnection);
                Send(new FocusMessage { Type = "hello" });
                while (!cancel.IsCancellationRequested)
                {
                    var json = await ReadAsync(pipe, cancel);
                    if (json is null)
                    {
                        break;
                    }

                    Handle(json);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // The service is not installed yet, or it is restarting.
            }
            finally
            {
                var was = Interlocked.Exchange(ref _connected, 0) == 1;
                lock (_write)
                {
                    if (ReferenceEquals(_pipe, pipe))
                    {
                        _pipe = null;
                    }
                }

                pipe?.Dispose();
                if (was)
                {
                    _ = _dispatcher.BeginInvoke(_onConnection);
                }
            }

            try
            {
                await Task.Delay(4000, cancel);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void Handle(string json)
    {
        FocusMessage? message;
        try
        {
            message = JsonSerializer.Deserialize<FocusMessage>(json, PolicyJson.Options);
        }
        catch
        {
            return;
        }

        if (message is null)
        {
            return;
        }

        if ((message.Type is "policy" or "policyAccepted") && message.Policy is not null)
        {
            var policy = message.Policy;
            var unlocks = message.Unlocks ?? [];
            _ = _dispatcher.BeginInvoke(() => _onPolicy(policy, unlocks));
        }
        else if (message.Type == "notice" && !string.IsNullOrWhiteSpace(message.DisplayName))
        {
            var text = message.DisplayName;
            _ = _dispatcher.BeginInvoke(() => _onNotice?.Invoke(text));
        }
        else if (message.Type == "blocked" && !string.IsNullOrWhiteSpace(message.DisplayName))
        {
            var name = message.DisplayName;
            _ = _dispatcher.BeginInvoke(() => _onBlocked(name));
        }
    }

    private void Send(FocusMessage message)
    {
        var json = JsonSerializer.Serialize(message, PolicyJson.Options);
        var body = Encoding.UTF8.GetBytes(json);
        var frame = new byte[4 + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, body.Length);
        body.CopyTo(frame, 4);
        lock (_write)
        {
            if (_pipe is not { IsConnected: true })
            {
                return;
            }

            _pipe.Write(frame);
            _pipe.Flush();
        }
    }

    private static async Task<string?> ReadAsync(Stream stream, CancellationToken cancel)
    {
        var header = new byte[4];
        if (!await ReadExact(stream, header, cancel))
        {
            return null;
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > 1024 * 256)
        {
            return null;
        }

        var body = new byte[length];
        if (!await ReadExact(stream, body, cancel))
        {
            return null;
        }

        return Encoding.UTF8.GetString(body);
    }

    private static async Task<bool> ReadExact(Stream stream, byte[] buffer, CancellationToken cancel)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset), cancel);
            if (read == 0)
            {
                return false;
            }

            offset += read;
        }

        return true;
    }
}
