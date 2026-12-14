using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using FocusApp.Core.Config;
using FocusApp.Core.Update;
using FocusApp.Service.Ipc;
using FocusApp.Service.Session;

namespace FocusApp.Service.Update;

/// <summary>
/// Checks GitHub for a newer Focus-Setup.exe and runs that one installer.
/// This is the same Focus.exe service. There is no second updater program.
/// </summary>
internal sealed class SelfUpdate : IDisposable
{
    private const long MaxBytes = 120L * 1024 * 1024;

    private readonly ControlPipe _pipe;
    private readonly AgentSupervisor _agents;
    private readonly CancellationTokenSource _cancel = new();
    private int _running;
    private int _networkGeneration;
    private string? _notice;
    private volatile bool _launched;

    public SelfUpdate(ControlPipe pipe, AgentSupervisor agents)
    {
        _pipe = pipe;
        _agents = agents;
    }

    public void Start()
    {
        Announce();
        TryDeleteDirectory(FocusPaths.UpdateDirectory);
        NetworkChange.NetworkAddressChanged += OnNetwork;
        _ = Task.Run(RetryLoop);
    }

    public void Dispose()
    {
        NetworkChange.NetworkAddressChanged -= OnNetwork;
        _cancel.Cancel();
    }

    private async Task RetryLoop()
    {
        var attempt = 0;
        while (!_cancel.IsCancellationRequested && !_launched)
        {
            try
            {
                await Task.Delay(UpdateSchedule.NextDelay(attempt), _cancel.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (await Check())
            {
                return;
            }

            attempt++;
        }
    }

    private void OnNetwork(object? sender, EventArgs e)
    {
        var generation = Interlocked.Increment(ref _networkGeneration);
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(15), _cancel.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (generation != Volatile.Read(ref _networkGeneration) || _launched)
            {
                return;
            }

            ServiceLog.Write("Update check started after a network change.");
            await Check();
        });
    }

    private void Announce()
    {
        try
        {
            if (!File.Exists(FocusPaths.UpdateNoticeFile))
            {
                return;
            }

            var text = File.ReadAllText(FocusPaths.UpdateNoticeFile).Trim();
            File.Delete(FocusPaths.UpdateNoticeFile);
            if (!UpdatePlan.TryParseVersion(text, out var version))
            {
                return;
            }

            if (version != UpdatePlan.CurrentVersion())
            {
                return;
            }

            _notice = "Updated to v" + version.ToString(3);
            ServiceLog.Write(_notice);
            _pipe.PublishNotice(_notice);
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(8), _cancel.Token);
                    if (_notice is not null)
                    {
                        _pipe.PublishNotice(_notice);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Shutting down.
                }
            });
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Could not show the update note: " + ex.GetType().Name);
        }
    }

    private async Task<bool> Check()
    {
        if (_cancel.IsCancellationRequested || _launched || Interlocked.Exchange(ref _running, 1) == 1)
        {
            return _launched;
        }

        var launched = false;
        try
        {
            ServiceLog.Write("Update check started.");
            launched = await TryUpdate();
            if (launched)
            {
                _launched = true;
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Update failed. The current version stays. " + ex.GetType().Name);
        }
        finally
        {
            if (!launched)
            {
                TryDelete(FocusPaths.UpdateNoticeFile);
                TryDeleteDirectory(FocusPaths.UpdateDirectory);
            }

            Interlocked.Exchange(ref _running, 0);
        }

        return launched;
    }

    private async Task<bool> TryUpdate()
    {
        string json;
        try
        {
            json = await GetLatestJson();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            ServiceLog.Write("Update check skipped. GitHub could not be reached.");
            return false;
        }

        if (!UpdatePlan.TryOffer(json, UpdatePlan.CurrentVersion(), out var offer))
        {
            if (!string.IsNullOrWhiteSpace(json))
            {
                ServiceLog.Write("Update check: this copy is already current.");
            }

            return false;
        }

        Directory.CreateDirectory(FocusPaths.UpdateDirectory);
        var checksumPath = Path.Combine(FocusPaths.UpdateDirectory, UpdatePlan.ChecksumName);
        var setupPath = Path.Combine(FocusPaths.UpdateDirectory, UpdatePlan.SetupName);
        if (!await Download(offer.ChecksumUrl, checksumPath) || !await Download(offer.SetupUrl, setupPath))
        {
            ServiceLog.Write("Update download failed. The current version stays.");
            return false;
        }

        string? expected;
        try
        {
            expected = UpdatePlan.ParseChecksum(await File.ReadAllTextAsync(checksumPath), UpdatePlan.SetupName);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Update checksum could not be read. The current version stays. " + ex.GetType().Name);
            return false;
        }

        if (expected is null)
        {
            ServiceLog.Write("Update checksum did not name the setup file. The current version stays.");
            return false;
        }

        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(setupPath);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Update file could not be read. The current version stays. " + ex.GetType().Name);
            return false;
        }

        if (!UpdatePlan.HashEquals(bytes, expected))
        {
            ServiceLog.Write("Update was discarded because the checksum did not match. The current version stays.");
            return false;
        }

        var versionText = offer.Version.ToString(3);
        await File.WriteAllTextAsync(FocusPaths.UpdateNoticeFile, versionText);
        _agents.PauseLaunches();
        if (!StopUserCopies())
        {
            _agents.ResumeLaunches();
            ServiceLog.Write("Update waited because Focus was still open. The current version stays.");
            return false;
        }

        if (!StartInstaller(setupPath))
        {
            _agents.ResumeLaunches();
            ServiceLog.Write("Update could not be started. The current version stays.");
            return false;
        }

        ServiceLog.Write("Installing Focus " + versionText + ".");
        _ = WatchInstaller();
        return true;
    }

    private async Task WatchInstaller()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), _cancel.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        var stillRunning = false;
        foreach (var process in Process.GetProcessesByName("Focus-Setup"))
        {
            stillRunning = true;
            process.Dispose();
        }

        if (stillRunning)
        {
            return;
        }

        ServiceLog.Write("The update installer stopped before replacing Focus. The current version stays.");
        TryDelete(FocusPaths.UpdateNoticeFile);
        _agents.ResumeLaunches();
    }

    private static async Task<string> GetLatestJson()
    {
        using var client = CreateClient(TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "https://api.github.com/repos/Bobbysmobby/focus-app/releases/latest");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await client.SendAsync(request);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            ServiceLog.Write("Update check: GitHub did not show a release.");
            return "";
        }

        if (!response.IsSuccessStatusCode)
        {
            ServiceLog.Write("Update check failed (HTTP " + (int)response.StatusCode + "). The current version stays.");
            return "";
        }

        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<bool> Download(string url, string destination)
    {
        if (!UpdatePlan.IsAllowedStartUrl(url))
        {
            return false;
        }

        var current = url;
        using var client = CreateClient(TimeSpan.FromMinutes(3));
        for (var hop = 0; hop < 5; hop++)
        {
            if (!UpdatePlan.IsAllowedDuringDownload(current))
            {
                return false;
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            var code = (int)response.StatusCode;
            if (code is 301 or 302 or 303 or 307 or 308)
            {
                var next = response.Headers.Location;
                if (next is null)
                {
                    return false;
                }

                if (!next.IsAbsoluteUri)
                {
                    next = new Uri(new Uri(current), next);
                }

                current = next.AbsoluteUri;
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            if (response.Content.Headers.ContentLength is > MaxBytes)
            {
                return false;
            }

            var partial = destination + ".partial";
            await using (var stream = await response.Content.ReadAsStreamAsync())
            await using (var file = File.Create(partial))
            {
                var buffer = new byte[81920];
                long total = 0;
                while (true)
                {
                    var read = await stream.ReadAsync(buffer);
                    if (read == 0)
                    {
                        break;
                    }

                    total += read;
                    if (total > MaxBytes)
                    {
                        return false;
                    }

                    await file.WriteAsync(buffer.AsMemory(0, read));
                }
            }

            File.Move(partial, destination, overwrite: true);
            return true;
        }

        return false;
    }

    private static HttpClient CreateClient(TimeSpan timeout)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = System.Net.DecompressionMethods.All,
            ConnectCallback = async (context, token) =>
            {
                var ip = await ResolveForUpdate(context.DnsEndPoint.Host, token);
                if (ip is null)
                {
                    throw new HttpRequestException("Focus could not look up a host for the update.");
                }

                var socket = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                await socket.ConnectAsync(ip, context.DnsEndPoint.Port, token);
                return new NetworkStream(socket, ownsSocket: true);
            },
        };
        var client = new HttpClient(handler) { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Focus");
        return client;
    }

    private static async Task<IPAddress?> ResolveForUpdate(string host, CancellationToken token)
    {
        if (IPAddress.TryParse(host, out var literal))
        {
            return literal;
        }

        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(3));
            var entries = await Dns.GetHostAddressesAsync(host, limit.Token);
            var ordinary = entries.FirstOrDefault(address =>
                address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address));
            if (ordinary is not null)
            {
                return ordinary;
            }
        }
        catch
        {
            // The network DNS is down or still pointing at a filter that is not answering.
        }

        return await DirectDns.Resolve(host, token);
    }

    private static bool StopUserCopies()
    {
        var self = Environment.ProcessId;
        foreach (var process in Process.GetProcessesByName("Focus"))
        {
            try
            {
                if (process.Id != self)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // It may already have exited.
            }
            finally
            {
                process.Dispose();
            }
        }

        var until = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < until)
        {
            var alive = false;
            foreach (var process in Process.GetProcessesByName("Focus"))
            {
                try
                {
                    if (process.Id != self && !process.HasExited)
                    {
                        alive = true;
                    }
                }
                catch
                {
                    // Gone.
                }
                finally
                {
                    process.Dispose();
                }
            }

            if (!alive)
            {
                return true;
            }

            Thread.Sleep(200);
        }

        return false;
    }

    private static bool StartInstaller(string setupPath)
    {
        var command = new StringBuilder(520);
        command.Append('"').Append(setupPath).Append("\" /VERYSILENT /NORESTART /SUPPRESSMSGBOXES /SP- /NOCANCEL /FORCECLOSEAPPLICATIONS");
        var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>() };
        var flags = 0x00000200u | 0x01000000u;
        if (!CreateProcess(setupPath, command, IntPtr.Zero, IntPtr.Zero, false, flags, IntPtr.Zero, FocusPaths.UpdateDirectory, ref startup, out var info))
        {
            flags = 0x00000200u;
            if (!CreateProcess(setupPath, command, IntPtr.Zero, IntPtr.Zero, false, flags, IntPtr.Zero, FocusPaths.UpdateDirectory, ref startup, out info))
            {
                return false;
            }
        }

        CloseHandle(info.thread);
        CloseHandle(info.process);
        return true;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // The next start will try again.
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // A file may still be open.
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int cb;
        public string? reserved;
        public string? desktop;
        public string? title;
        public int x;
        public int y;
        public int width;
        public int height;
        public int charsX;
        public int charsY;
        public int fill;
        public int flags;
        public short show;
        public short reserved2;
        public IntPtr reserved3;
        public IntPtr stdin;
        public IntPtr stdout;
        public IntPtr stderr;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr process;
        public IntPtr thread;
        public int processId;
        public int threadId;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcess(
        string application,
        StringBuilder command,
        IntPtr processAttributes,
        IntPtr threadAttributes,
        bool inherit,
        uint flags,
        IntPtr environment,
        string directory,
        ref StartupInfo startup,
        out ProcessInformation information);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}
