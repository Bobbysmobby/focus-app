namespace FocusApp.Core.Content;

/// <summary>
/// Reads hosts files, dnsmasq <c>local=/domain/</c> lines, plain domain lists, and Adblock <c>||domain^</c> rules.
/// </summary>
public static class BlocklistParser
{
    public static IEnumerable<string> Parse(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            yield break;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rawLine in text.Split('\n'))
        {
            var domain = ParseLine(rawLine);
            if (domain is null || !seen.Add(domain))
            {
                continue;
            }

            yield return domain;
        }
    }

    public static string? ParseLine(string? rawLine)
    {
        if (string.IsNullOrWhiteSpace(rawLine))
        {
            return null;
        }

        var line = rawLine.Trim();
        if (line.Length == 0 || line[0] is '#' or '!')
        {
            return null;
        }

        var comment = line.IndexOf('#');
        if (comment >= 0)
        {
            line = line[..comment].Trim();
        }

        if (line.Length == 0)
        {
            return null;
        }

        if (line.StartsWith("local=/", StringComparison.OrdinalIgnoreCase) && line.EndsWith('/'))
        {
            line = line["local=/".Length..^1];
        }
        else if (line.StartsWith("||", StringComparison.Ordinal) && line.EndsWith('^'))
        {
            line = line[2..^1];
        }
        else if (line.StartsWith("0.0.0.0 ", StringComparison.Ordinal) || line.StartsWith("127.0.0.1 ", StringComparison.Ordinal))
        {
            var parts = line.Split((char[])null!, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
            {
                return null;
            }

            line = parts[1];
        }
        else if (line.Contains(' ') || line.Contains('\t'))
        {
            return null;
        }

        return NormalizeDomain(line);
    }

    public static string? NormalizeDomain(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var domain = value.Trim().Trim('.').ToLowerInvariant();
        if (domain.StartsWith("www.", StringComparison.Ordinal))
        {
            domain = domain[4..];
        }

        if (domain.Length is < 4 or > 253 || !domain.Contains('.', StringComparison.Ordinal))
        {
            return null;
        }

        if (domain is "localhost" or "local" or "invalid")
        {
            return null;
        }

        foreach (var label in domain.Split('.'))
        {
            if (label.Length is 0 or > 63)
            {
                return null;
            }

            foreach (var ch in label)
            {
                var ok = ch is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-';
                if (!ok)
                {
                    return null;
                }
            }
        }

        var labels = domain.Split('.');
        if (labels.Length == 2
            && labels[0] is "co" or "com" or "org" or "net" or "ac" or "gov" or "edu"
            && labels[1].Length <= 3)
        {
            return null;
        }

        return domain;
    }
}
