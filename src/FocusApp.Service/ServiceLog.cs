using System.Globalization;
using FocusApp.Core.Config;
using FocusApp.Core.Logging;

namespace FocusApp.Service;

internal static class ServiceLog
{
    private static readonly object Gate = new();

    public static void Write(string message)
    {
        try
        {
            var directory = FocusPaths.ServiceLogDirectory;
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "service.log");
            var line = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                + " "
                + LogScrubber.Scrub(message)
                + Environment.NewLine;
            lock (Gate)
            {
                var info = new FileInfo(path);
                if (info.Exists && info.Length > 256 * 1024)
                {
                    File.Copy(path, path + ".1", overwrite: true);
                    File.WriteAllText(path, "");
                }

                File.AppendAllText(path, line);
            }
        }
        catch
        {
            // The blocker must keep running if the log cannot be written.
        }
    }
}
