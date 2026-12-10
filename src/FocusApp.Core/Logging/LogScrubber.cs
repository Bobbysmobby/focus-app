using System.Text.RegularExpressions;

namespace FocusApp.Core.Logging;

public static partial class LogScrubber
{
    [GeneratedRegex(@"\b[a-z][a-z0-9+.-]*://\S+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Urls();

    public static string Scrub(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        return Urls().Replace(text, "[redacted]");
    }
}
