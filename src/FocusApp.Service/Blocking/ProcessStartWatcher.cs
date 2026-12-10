using System.Threading.Channels;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;

namespace FocusApp.Service.Blocking;

internal sealed class ProcessStartWatcher : IDisposable
{
    private const string SessionName = "Focus-ProcessWatch";
    private static readonly Guid KernelProcess = new("22fb2cd6-0e7b-422b-a0c7-2fad1fd0e716");

    private readonly Action<int, string?> _onStart;
    private readonly Channel<(int Pid, string? Path)> _queue = Channel.CreateBounded<(int, string?)>(
        new BoundedChannelOptions(256) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    private readonly CancellationTokenSource _cancel = new();
    private Thread? _trace;
    private Task? _reader;
    private TraceEventSession? _session;

    public ProcessStartWatcher(Action<int, string?> onStart) => _onStart = onStart;

    public void Start()
    {
        _reader = Task.Run(ReadQueue);
        _trace = new Thread(TraceLoop)
        {
            IsBackground = true,
            Name = "Focus-ProcessWatch",
        };
        _trace.Start();
    }

    public void Dispose()
    {
        _cancel.Cancel();
        _queue.Writer.TryComplete();
        try
        {
            _session?.Stop(noThrow: true);
        }
        catch
        {
            // The session is already gone.
        }
    }

    private async Task ReadQueue()
    {
        try
        {
            await foreach (var item in _queue.Reader.ReadAllAsync(_cancel.Token))
            {
                try
                {
                    _onStart(item.Pid, item.Path);
                }
                catch (Exception ex)
                {
                    ServiceLog.Write("Block check failed: " + ex.Message);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }

    private void TraceLoop()
    {
        while (!_cancel.IsCancellationRequested)
        {
            try
            {
                StopLeftoverSession();
                using var session = new TraceEventSession(SessionName);
                _session = session;
                session.StopOnDispose = true;
                // Keyword 0x10 is process start/stop only, so this stays quiet.
                session.EnableProvider(KernelProcess, TraceEventLevel.Informational, 0x10);
                session.Source.Dynamic.All += OnEvent;
                session.Source.Process();
            }
            catch (Exception ex) when (!_cancel.IsCancellationRequested)
            {
                ServiceLog.Write("Process watch stopped: " + ex.Message);
                Thread.Sleep(2000);
            }
            finally
            {
                _session = null;
            }
        }
    }

    private void OnEvent(TraceEvent data)
    {
        if (data.ProviderGuid != KernelProcess)
        {
            return;
        }

        var name = data.EventName ?? "";
        if (!name.Contains("ProcessStart", StringComparison.OrdinalIgnoreCase) && (int)data.ID != 1)
        {
            return;
        }

        var pid = PayloadInt(data, "ProcessID");
        if (pid <= 4)
        {
            return;
        }

        var image = data.PayloadByName("ImageName") as string;
        _queue.Writer.TryWrite((pid, image));
    }

    private static int PayloadInt(TraceEvent data, string name)
    {
        var value = data.PayloadByName(name);
        return value switch
        {
            int number => number,
            uint unsigned => unchecked((int)unsigned),
            long longer => (int)longer,
            _ => 0,
        };
    }

    private static void StopLeftoverSession()
    {
        try
        {
            if (!TraceEventSession.GetActiveSessionNames().Contains(SessionName))
            {
                return;
            }

            using var existing = TraceEventSession.GetActiveSession(SessionName);
            existing?.Stop(noThrow: true);
        }
        catch
        {
            // A new session can still be created if the old name is already free.
        }
    }
}
