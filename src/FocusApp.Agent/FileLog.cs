using System.Globalization;
using FocusApp.Core.Config;
using FocusApp.Core.Logging;

namespace FocusApp.Agent;

internal static class FileLog
{
    private static readonly object Gate = new();

    public static void Write(string message)
    {
        try
        {
            var directory = FocusPaths.LogDirectory;
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "agent.log");
            var line = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                + " "
                + LogScrubber.Scrub(message)
                + Environment.NewLine;
            lock (Gate)
            {
                var info = new FileInfo(path);
                if (!info.Exists)
                {
                    File.WriteAllText(path, "Focus log. Website addresses are not recorded." + Environment.NewLine);
                }
                else if (info.Length > 256 * 1024)
                {
                    File.Copy(path, path + ".1", overwrite: true);
                    File.WriteAllText(path, "Focus log. Website addresses are not recorded." + Environment.NewLine);
                }

                File.AppendAllText(path, line);
            }
        }
        catch
        {
            // A log failure must not take the agent down.
        }
    }
}
