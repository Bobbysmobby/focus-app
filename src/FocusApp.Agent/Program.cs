using System.Windows;
using FocusApp.Agent.Native;
using FocusApp.Agent.Ui;
using FocusApp.Service;

namespace FocusApp.Agent;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Windows starts this same exe as LocalSystem. That process only closes apps.
        // The window, colour filter, and hotkey stay in the per-user process.
        if (FocusServiceHost.TryRun(args))
        {
            return;
        }

        if (HasArg(args, "--install-service"))
        {
            Environment.Exit(ServiceInstall.Install());
        }

        if (HasArg(args, "--uninstall-check"))
        {
            Environment.Exit(UninstallQuery.IsAllowed() ? 0 : 1);
        }

        if (HasArg(args, "--uninstall-service"))
        {
            Environment.Exit(ServiceInstall.Uninstall());
        }

        var autostart = HasArg(args, "--autostart");
        System.Windows.Forms.Application.EnableVisualStyles();

        using var mutex = new Mutex(true, @"Local\Focus.Agent", out var created);
        if (!created)
        {
            try
            {
                using var existing = EventWaitHandle.OpenExisting(@"Local\Focus.Agent.Show");
                existing.Set();
            }
            catch
            {
                // The first copy is still starting.
            }

            return;
        }

        using var show = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\Focus.Agent.Show");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new MainWindow(show);
        app.Startup += (_, _) =>
        {
            window.StartAgent();
            if (autostart)
            {
                window.NotifyAutostart();
            }
            else
            {
                window.Show();
            }
        };

        app.Run();
        GC.KeepAlive(mutex);
    }

    private static bool HasArg(string[] args, string name) =>
        args.Any(arg => string.Equals(arg, name, StringComparison.OrdinalIgnoreCase));
}
