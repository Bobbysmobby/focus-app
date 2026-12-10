namespace FocusApp.Core.Policy;

public static class DomainMatcher
{
    public static SiteRule? Match(IReadOnlyList<SiteRule> rules, string host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return null;
        }

        SiteRule? best = null;
        var bestLength = -1;
        foreach (var rule in rules)
        {
            if (string.IsNullOrWhiteSpace(rule.Domain) || !HostMatches(host, rule.Domain))
            {
                continue;
            }

            if (rule.Domain.Length > bestLength)
            {
                best = rule;
                bestLength = rule.Domain.Length;
            }
        }

        return best;
    }

    public static bool HostMatches(string host, string ruleDomain)
    {
        if (host.Equals(ruleDomain, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return host.EndsWith("." + ruleDomain, StringComparison.OrdinalIgnoreCase);
    }
}
