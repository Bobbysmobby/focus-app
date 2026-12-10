using System.Buffers.Binary;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using FocusApp.Core.Ipc;
using FocusApp.Core.Policy;

namespace FocusApp.Service.Ipc;

internal sealed class ControlPipe : IDisposable
{
    private readonly Func<PolicyDocument> _getPolicy;
    private readonly Action<PolicyDocument> _setPolicy;
    private readonly Func<IReadOnlyList<RunningAppInfo>> _listProcesses;
    private readonly Action<string>? _blockDomain;
    private readonly CancellationTokenSource _cancel = new();
    private readonly List<Client> _clients = [];
    private Task? _accept;

    public ControlPipe(
        Func<PolicyDocument> getPolicy,
        Action<PolicyDocument> setPolicy,
        Func<IReadOnlyList<RunningAppInfo>> listProcesses,
        Action<string>? blockDomain = null)
    {
        _getPolicy = getPolicy;
        _setPolicy = setPolicy;
        _listProcesses = listProcesses;
        _blockDomain = blockDomain;
    }

    public void Start() => _accept = Task.Run(AcceptLoop);

    public void PublishBlocked(string displayName, string reason)
    {
        var json = JsonSerializer.Serialize(new FocusMessage
        {
            Type = "blocked",
            DisplayName = displayName,
            Reason = reason,
        }, PolicyJson.Options);
        List<Client> clients;
        lock (_clients)
        {
            clients = _clients.ToList();
        }

        foreach (var client in clients)
        {
            try
            {
                client.Send(json);
            }
            catch
            {
                // The window will reconnect.
            }
        }
    }

    public void Dispose()
    {
        _cancel.Cancel();
        lock (_clients)
        {
            foreach (var client in _clients)
            {
                client.Dispose();
            }

            _clients.Clear();
        }
    }

    private async Task AcceptLoop()
    {
        while (!_cancel.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = CreatePipe();
                await pipe.WaitForConnectionAsync(_cancel.Token);
                var client = new Client(pipe);
                pipe = null;
                lock (_clients)
                {
                    _clients.Add(client);
                }

                _ = Task.Run(() => Serve(client));
            }
            catch (OperationCanceledException)
            {
                pipe?.Dispose();
                break;
            }
            catch (Exception ex)
            {
                pipe?.Dispose();
                ServiceLog.Write("Pipe accept failed: " + ex.Message);
                await Task.Delay(500, CancellationToken.None);
            }
        }
    }

    private async Task Serve(Client client)
    {
        try
        {
            while (!_cancel.IsCancellationRequested)
            {
                var json = await client.ReadAsync(_cancel.Token);
                if (json is null)
                {
                    break;
                }

                FocusMessage? message;
                try
                {
                    message = JsonSerializer.Deserialize<FocusMessage>(json, PolicyJson.Options);
                }
                catch
                {
                    continue;
                }

                if (message is null)
                {
                    continue;
                }

                switch (message.Type)
                {
                    case "hello":
                    case "getPolicy":
                        client.Send(PolicyJsonOf("policy", _getPolicy()));
                        break;
                    case "setPolicy" when message.Policy is not null:
                        var saved = PolicyDocument.Normalize(message.Policy);
                        saved.ImportedFromAgent = true;
                        _setPolicy(saved);
                        client.Send(PolicyJsonOf("policyAccepted", saved));
                        break;
                    case "blockDomain":
                        var host = UrlPrivacy.TryGetHost(message.Domain);
                        if (host is not null)
                        {
                            _blockDomain?.Invoke(host);
                        }

                        break;
                    case "listProcesses":
                        client.Send(JsonSerializer.Serialize(new FocusMessage
                        {
                            Type = "processes",
                            Running = _listProcesses().ToList(),
                        }, PolicyJson.Options));
                        break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException)
        {
            // The window closed its side of the pipe.
        }
        finally
        {
            lock (_clients)
            {
                _clients.Remove(client);
            }

            client.Dispose();
        }
    }

    private static string PolicyJsonOf(string type, PolicyDocument policy) =>
        JsonSerializer.Serialize(new FocusMessage { Type = type, Policy = policy }, PolicyJson.Options);

    private static NamedPipeServerStream CreatePipe()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(
            FocusPipe.Name,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            65536,
            65536,
            security);
    }

    private sealed class Client : IDisposable
    {
        private readonly NamedPipeServerStream _pipe;
        private readonly object _write = new();

        public Client(NamedPipeServerStream pipe) => _pipe = pipe;

        public void Send(string json)
        {
            var body = Encoding.UTF8.GetBytes(json);
            var frame = new byte[4 + body.Length];
            BinaryPrimitives.WriteInt32LittleEndian(frame, body.Length);
            body.CopyTo(frame, 4);
            lock (_write)
            {
                _pipe.Write(frame);
                _pipe.Flush();
            }
        }

        public async Task<string?> ReadAsync(CancellationToken cancel)
        {
            var header = new byte[4];
            if (!await ReadExact(header, cancel))
            {
                return null;
            }

            var length = BinaryPrimitives.ReadInt32LittleEndian(header);
            if (length <= 0 || length > 1024 * 256)
            {
                return null;
            }

            var body = new byte[length];
            if (!await ReadExact(body, cancel))
            {
                return null;
            }

            return Encoding.UTF8.GetString(body);
        }

        public void Dispose() => _pipe.Dispose();

        private async Task<bool> ReadExact(byte[] buffer, CancellationToken cancel)
        {
            var offset = 0;
            while (offset < buffer.Length)
            {
                var read = await _pipe.ReadAsync(buffer.AsMemory(offset), cancel);
                if (read == 0)
                {
                    return false;
                }

                offset += read;
            }

            return true;
        }
    }
}
