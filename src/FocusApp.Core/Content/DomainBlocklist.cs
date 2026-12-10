namespace FocusApp.Core.Content;

public sealed class DomainBlocklist
{
    private readonly HashSet<string> _domains;

    public DomainBlocklist(IEnumerable<string>? domains)
    {
        _domains = new HashSet<string>(StringComparer.Ordinal);
        if (domains is null)
        {
            return;
        }

        foreach (var domain in domains)
        {
            var normalized = BlocklistParser.NormalizeDomain(domain);
            if (normalized is not null)
            {
                _domains.Add(normalized);
            }
        }
    }

    public int Count => _domains.Count;

    public bool ContainsHost(string? host)
    {
        var normalized = BlocklistParser.NormalizeDomain(host);
        if (normalized is null)
        {
            // Hosts like "sex.com" normalize. A host that failed because it is too short is not listed.
            if (string.IsNullOrWhiteSpace(host))
            {
                return false;
            }

            normalized = host.Trim().Trim('.').ToLowerInvariant();
            if (normalized.StartsWith("www.", StringComparison.Ordinal))
            {
                normalized = normalized[4..];
            }
        }

        var current = normalized;
        while (!string.IsNullOrEmpty(current))
        {
            if (_domains.Contains(current))
            {
                return true;
            }

            var dot = current.IndexOf('.');
            if (dot < 0 || dot >= current.Length - 1)
            {
                break;
            }

            var parent = current[(dot + 1)..];
            if (!parent.Contains('.', StringComparison.Ordinal))
            {
                break;
            }

            current = parent;
        }

        return false;
    }
}
