namespace FocusApp.Core.Policy;

/// <summary>
/// Turns whatever Chrome shows in the address bar into a hostname.
/// The path, query, and fragment are dropped immediately. Nothing here is written to disk.
/// </summary>
public static class UrlPrivacy
{
    public static string? TryGetHost(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var text = raw.Trim().TrimStart('.');
        if (text.Length == 0
            || text.Contains(' ', StringComparison.Ordinal)
            || text.Contains('\t', StringComparison.Ordinal)
            || text.Contains('\r', StringComparison.Ordinal)
            || text.Contains('\n', StringComparison.Ordinal))
        {
            return null;
        }

        if (text.StartsWith("chrome://", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("edge://", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("about:", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("view-source:", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("devtools:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var withScheme = text.Contains("://", StringComparison.Ordinal)
            ? text
            : "https://" + text;

        if (!Uri.TryCreate(withScheme, UriKind.Absolute, out var uri))
        {
            return null;
        }

        if (!uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var host = uri.IdnHost.Trim('.').ToLowerInvariant();
        if (host.Length == 0)
        {
            return null;
        }

        // A single word in the address bar is a search, not a website.
        if (!host.Contains('.', StringComparison.Ordinal) && !host.Equals("localhost", StringComparison.Ordinal))
        {
            return null;
        }

        return host;
    }
}
