using System.Diagnostics;

namespace FocusApp.Agent.Native;

internal static class ServiceInstall
{
    public static int Install()
    {
        var serviceExe = Path.Combine(AppContext.BaseDirectory, "FocusService.exe");
        if (!File.Exists(serviceExe))
        {
            System.Windows.Forms.MessageBox.Show(
                "FocusService.exe is not in this folder. Unzip the whole download, then try again.",
                "Focus",
                System.Windows.Forms.MessageBoxButtons.OK,
                System.Windows.Forms.MessageBoxIcon.Warning);
            return 1;
        }

        Run("sc.exe", "stop Focus");
        var created = Run("sc.exe", $"create Focus binPath= \"{serviceExe}\" start= auto obj= LocalSystem DisplayName= \"Focus\"");
        if (created != 0)
        {
            Run("sc.exe", $"config Focus binPath= \"{serviceExe}\" start= auto obj= LocalSystem");
        }

        Run("sc.exe", "description Focus \"Closes blocked apps. The colour controls stay in the Focus window.\"");
        Run("sc.exe", "failure Focus reset= 86400 actions= restart/3000/restart/3000/restart/3000");
        var started = Run("sc.exe", "start Focus");
        return started == 0 ? 0 : started;
    }

    public static int Uninstall()
    {
        Run("sc.exe", "stop Focus");
        return Run("sc.exe", "delete Focus");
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
