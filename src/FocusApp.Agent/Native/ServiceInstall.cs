using System.Diagnostics;
using FocusApp.Core.Config;
using FocusApp.Service.Content;
using Microsoft.Win32;

namespace FocusApp.Agent.Native;

internal static class ServiceInstall
{
    public static int Install()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
        {
            System.Windows.Forms.MessageBox.Show(
                "Focus could not find its own program file.",
                "Focus",
                System.Windows.Forms.MessageBoxButtons.OK,
                System.Windows.Forms.MessageBoxIcon.Warning);
            return 1;
        }

        // One quoted value: the exe path, then the service-mode argument.
        var binPath = "\"\\\"" + exe + "\\\" --service\"";
        Run("sc.exe", "stop Focus");
        var created = Run("sc.exe", "create Focus binPath= " + binPath + " start= auto obj= LocalSystem DisplayName= \"Focus\"");
        if (created != 0)
        {
            Run("sc.exe", "config Focus binPath= " + binPath + " start= auto obj= LocalSystem");
        }

        Run("sc.exe", "description Focus \"Keeps Focus running: gray screen, blocked apps, and site filtering.\"");
        Run("sc.exe", "failure Focus reset= 86400 actions= restart/3000/restart/3000/restart/3000");
        Run("sc.exe", "sdset Focus D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWLOCRRC;;;IU)(A;;CCLCSWLOCRRC;;;SU)");
        PointStartupHere(exe);
        return Run("sc.exe", "start Focus");
    }

    public static int Uninstall()
    {
        try
        {
            Directory.CreateDirectory(FocusPaths.ServiceDataDirectory);
            File.WriteAllText(FocusPaths.UninstallFlag, "1");
        }
        catch
        {
            // The service removes the SafeSearch lines itself when it can see this file.
        }

        Run("sc.exe", "stop Focus");
        Thread.Sleep(500);
        SafeSearchHostsUpdater.Remove();
        return Run("sc.exe", "delete Focus");
    }

    private static void PointStartupHere(string exe)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            key?.SetValue("Focus", $"\"{exe}\" --autostart");
        }
        catch
        {
            // The installer also writes this. Colour still works if it cannot be written here.
        }
    }

    private static int Run(string file, string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(file, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (process is null)
            {
                return 1;
            }

            process.WaitForExit(20000);
            return process.ExitCode;
        }
        catch
        {
            return 1;
        }
    }
}
