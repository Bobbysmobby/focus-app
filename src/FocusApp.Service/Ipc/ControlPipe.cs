using System.Buffers.Binary;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using FocusApp.Core.Ipc;
using FocusApp.Core.Policy;
using FocusApp.Core.Unlock;

namespace FocusApp.Service.Ipc;

internal sealed class ControlPipe : IDisposable
{
    private readonly Func<PolicyDocument> _getPolicy;
    private readonly Func<PolicyDocument, PolicyDocument> _setPolicy;
    private readonly Func<IReadOnlyList<RunningAppInfo>> _listProcesses;
    private readonly Action<string>? _blockDomain;
    private readonly Func<IReadOnlyList<UnlockStatus>>? _unlocks;
    private readonly Action<string>? _cancelUnlock;
    private readonly Action? _requestUninstall;
    private readonly Func<bool>? _uninstallAllowed;
    private readonly CancellationTokenSource _cancel = new();
    private readonly List<Client> _clients = [];
    private Task? _accept;

    public ControlPipe(
        Func<PolicyDocument> getPolicy,
        Func<PolicyDocument, PolicyDocument> setPolicy,
        Func<IReadOnlyList<RunningAppInfo>> listProcesses,
        Action<string>? blockDomain = null,
        Func<IReadOnlyList<UnlockStatus>>? unlocks = null,
        Action<string>? cancelUnlock = null,
        Action? requestUninstall = null,
        Func<bool>? uninstallAllowed = null)
    {
        _getPolicy = getPolicy;
        _setPolicy = setPolicy;
        _listProcesses = listProcesses;
        _blockDomain = blockDomain;
        _unlocks = unlocks;
        _cancelUnlock = cancelUnlock;
        _requestUninstall = requestUninstall;
        _uninstallAllowed = uninstallAllowed;
    }

    public void PublishState()
    {
        Broadcast(StateJson("policy", _getPolicy()));
    }

    public void Start() => _accept = Task.Run(AcceptLoop);

    public void PublishNotice(string text)
    {
        Broadcast(JsonSerializer.Serialize(new FocusMessage
        {
            Type = "notice",
            DisplayName = text,
        }, PolicyJson.Options));
    }

    public void PublishBlocked(string displayName, string reason)
    {
        Broadcast(JsonSerializer.Serialize(new FocusMessage
        {
            Type = "blocked",
            DisplayName = displayName,
            Reason = reason,
        }, PolicyJson.Options));
    }

    private void Broadcast(string json)
    {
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
                        client.Send(StateJson("policy", _getPolicy()));
                        break;
                    case "setPolicy" when message.Policy is not null:
                        var saved = _setPolicy(message.Policy);
                        client.Send(StateJson("policyAccepted", saved));
                        break;
                    case "cancelUnlock" when !string.IsNullOrWhiteSpace(message.UnlockId):
                        _cancelUnlock?.Invoke(message.UnlockId);
                        client.Send(StateJson("policy", _getPolicy()));
                        break;
                    case "requestUninstall":
                        _requestUninstall?.Invoke();
                        client.Send(StateJson("policy", _getPolicy()));
                        break;
                    case "uninstallCheck":
                        client.Send(JsonSerializer.Serialize(new FocusMessage
                        {
                            Type = "uninstallAnswer",
                            UninstallAllowed = _uninstallAllowed?.Invoke() ?? false,
                        }, PolicyJson.Options));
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

    private string StateJson(string type, PolicyDocument policy) =>
        JsonSerializer.Serialize(new FocusMessage
        {
            Type = type,
            Policy = policy,
            Unlocks = _unlocks?.Invoke().ToList() ?? [],
        }, PolicyJson.Options);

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
