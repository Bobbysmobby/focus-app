namespace FocusApp.Core.Content;

/// <summary>
/// Hosts-file lines that send search to the locked SafeSearch servers.
/// YouTube is pinned to moderate Restricted Mode. The lines stay in place when the DNS filter steps aside.
/// Video servers and other sites are not listed.
/// </summary>
public static class SafeSearchHosts
{
    public const string Begin = "# Focus SafeSearch begin";
    public const string End = "# Focus SafeSearch end";

    public const string GoogleTarget = "forcesafesearch.google.com";
    public const string YouTubeTarget = "restrictmoderate.youtube.com";
    public const string BingTarget = "strict.bing.com";

    public static IReadOnlyList<string> Targets { get; } = [GoogleTarget, YouTubeTarget, BingTarget];

    public static IReadOnlyDictionary<string, string[]> FallbackAddresses { get; } =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [GoogleTarget] = ["216.239.38.120"],
            [YouTubeTarget] = ["216.239.38.119"],
            [BingTarget] = ["150.171.27.16", "150.171.28.16"],
        };

    /// <summary>Addresses used when a SafeSearch CNAME must also carry A and AAAA records.</summary>
    public static IReadOnlyList<System.Net.IPAddress> KnownAddresses(string target)
    {
        if (!AddressFallbacks.TryGetValue(target, out var texts))
        {
            return [];
        }

        var addresses = new List<System.Net.IPAddress>();
        foreach (var text in texts)
        {
            if (System.Net.IPAddress.TryParse(text, out var address) && !address.IsIPv4MappedToIPv6)
            {
                addresses.Add(address);
            }
        }

        return addresses;
    }

    private static readonly Dictionary<string, string[]> AddressFallbacks = new(StringComparer.Ordinal)
    {
        [GoogleTarget] = ["216.239.38.120", "2001:4860:4802:32::78"],
        [YouTubeTarget] = ["216.239.38.119"],
        [BingTarget] = ["150.171.27.16", "150.171.28.16", "2620:1ec:33:1::16", "2620:1ec:33::16"],
        ["safe.duckduckgo.com"] = ["52.149.247.1"],
    };

    private static readonly (string Name, string Target)[] Mappings =
    [
        ("google.com", GoogleTarget),
        ("www.google.com", GoogleTarget),
        ("google.com.sg", GoogleTarget),
        ("www.google.com.sg", GoogleTarget),
        ("google.co.uk", GoogleTarget),
        ("www.google.co.uk", GoogleTarget),
        ("google.com.au", GoogleTarget),
        ("www.google.com.au", GoogleTarget),
        ("google.ca", GoogleTarget),
        ("www.google.ca", GoogleTarget),
        ("google.de", GoogleTarget),
        ("www.google.de", GoogleTarget),
        ("google.co.in", GoogleTarget),
        ("www.google.co.in", GoogleTarget),
        ("images.google.com", GoogleTarget),
        ("www.youtube.com", YouTubeTarget),
        ("m.youtube.com", YouTubeTarget),
        ("youtube.googleapis.com", YouTubeTarget),
        ("youtubei.googleapis.com", YouTubeTarget),
        ("www.youtube-nocookie.com", YouTubeTarget),
        ("www.bing.com", BingTarget),
        ("bing.com", BingTarget),
    ];

    public static bool Includes(string host) =>
        Mappings.Any(mapping => mapping.Name.Equals(host, StringComparison.OrdinalIgnoreCase));

    public static string Render(IReadOnlyDictionary<string, IReadOnlyList<string>>? resolved)
    {
        var lines = new List<string> { Begin };
        foreach (var (name, target) in Mappings)
        {
            var addresses = AddressesFor(target, resolved);
            foreach (var address in addresses)
            {
                lines.Add(address + " " + name + " # Focus SafeSearch");
            }
        }

        lines.Add(End);
        return string.Join("\n", lines);
    }

    public static string Merge(string? hosts, string block)
    {
        var bare = Remove(hosts);
        if (bare.Length > 0)
        {
            bare += "\n";
        }

        return bare + block.Trim() + "\n";
    }

    public static string Remove(string? hosts)
    {
        if (string.IsNullOrEmpty(hosts))
        {
            return "";
        }

        var lines = hosts.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var kept = new List<string>();
        var skipping = false;
        foreach (var line in lines)
        {
            var trim = line.Trim();
            if (trim.Equals(Begin, StringComparison.Ordinal))
            {
                skipping = true;
                continue;
            }

            if (trim.Equals(End, StringComparison.Ordinal))
            {
                skipping = false;
                continue;
            }

            if (skipping || trim.Contains("Focus SafeSearch", StringComparison.Ordinal))
            {
                continue;
            }

            kept.Add(line);
        }

        while (kept.Count > 0 && kept[^1].Trim().Length == 0)
        {
            kept.RemoveAt(kept.Count - 1);
        }

        return string.Join("\n", kept);
    }

    private static IReadOnlyList<string> AddressesFor(string target, IReadOnlyDictionary<string, IReadOnlyList<string>>? resolved)
    {
        if (resolved is not null
            && resolved.TryGetValue(target, out var found)
            && found is { Count: > 0 }
            && found.All(address => address.Contains('.', StringComparison.Ordinal)))
        {
            return found;
        }

        return FallbackAddresses[target];
    }
}
