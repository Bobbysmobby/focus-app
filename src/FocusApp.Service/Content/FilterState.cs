using FocusApp.Core.Content;
using FocusApp.Core.Policy;

namespace FocusApp.Service.Content;

internal sealed class FilterState
{
    private readonly object _gate = new();
    private PolicyDocument _policy = new();
    private DomainBlocklist _lists = new(Array.Empty<string>());
    private bool _listsLoaded;
    private readonly HashSet<string> _runtime = new(StringComparer.Ordinal);
    private volatile bool _broken;
    private volatile bool _family = true;
    private int _youtube;
    private int _videosBlocked = 1;

    public bool Family => _family;

    public void SetPolicy(PolicyDocument policy)
    {
        var normalized = PolicyDocument.Normalize(policy);
        lock (_gate)
        {
            _policy = normalized;
            _family = normalized.UseFamilyDns;
        }
    }

    public void SetLists(IEnumerable<string> domains)
    {
        var list = new DomainBlocklist(domains);
        lock (_gate)
        {
            _lists = list;
            _listsLoaded = list.Count > 0;
        }

        ServiceLog.Write(_listsLoaded
            ? "Site lists are loaded (" + list.Count + " names)."
            : "Site lists are empty. Safe search and the built-in names stay on.");
    }

    public void AddRuntime(string host)
    {
        var normalized = BlocklistParser.NormalizeDomain(host);
        if (normalized is null)
        {
            return;
        }

        lock (_gate)
        {
            _runtime.Add(normalized);
        }
    }

    public void SetYouTube(YouTubeRestriction mode) =>
        Volatile.Write(ref _youtube, mode == YouTubeRestriction.Moderate ? 1 : 0);

    public void SetVideosBlocked(bool blocked) =>
        Volatile.Write(ref _videosBlocked, blocked ? 1 : 0);

    public void MarkBroken() => _broken = true;

    public FilterSnapshot Snapshot()
    {
        lock (_gate)
        {
            var extra = new List<string>(_runtime);
            foreach (var site in _policy.Sites)
            {
                if (site.Category == AppCategory.Blocked && !string.IsNullOrWhiteSpace(site.Domain))
                {
                    extra.Add(site.Domain);
                }
            }

            return new FilterSnapshot
            {
                Broken = _broken,
                ListsLoaded = _listsLoaded,
                Lists = _lists,
                UserBlocks = new DomainBlocklist(extra),
                YouTube = Volatile.Read(ref _youtube) == 1
                    ? YouTubeRestriction.Moderate
                    : YouTubeRestriction.Strict,
                VideosBlocked = Volatile.Read(ref _videosBlocked) == 1,
            };
        }
    }
}
