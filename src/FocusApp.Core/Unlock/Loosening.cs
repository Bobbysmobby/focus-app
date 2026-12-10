using FocusApp.Core.Policy;

namespace FocusApp.Core.Unlock;

public sealed class UnlockChange
{
    public string Id { get; set; } = "";

    public string Summary { get; set; } = "";

    public string Kind { get; set; } = "";

    public string? Key { get; set; }

    public AppCategory? Category { get; set; }
}

public sealed class UnlockStatus
{
    public string Id { get; set; } = "";

    public string Summary { get; set; } = "";

    public long RemainingSeconds { get; set; }

    public bool Ready { get; set; }

    public bool NeedsTimeCheck { get; set; }
}

/// <summary>
/// Splits a saved policy into the part that may apply now and the part that must wait.
/// Blocking more is instant. Allowing more waits.
/// </summary>
public static class Loosening
{
    public static PolicyDocument Strict(PolicyDocument? policy)
    {
        var copy = PolicyDocument.Normalize(policy);
        copy.GrayscaleEnabled = true;
        copy.BlockingEnabled = true;
        copy.UseFamilyDns = true;
        copy.Apps.RemoveAll(rule => rule.Category == AppCategory.FullColor);
        copy.Sites.RemoveAll(rule => rule.Category == AppCategory.FullColor);
        return copy;
    }

    public static PolicyDocument WithTightening(PolicyDocument current, PolicyDocument proposed)
    {
        var before = PolicyDocument.Normalize(current);
        var next = PolicyDocument.Normalize(proposed);
        var tightened = PolicyDocument.Normalize(before);
        tightened.Backend = next.Backend;
        tightened.Chord = next.Chord;
        tightened.StartWithWindows = next.StartWithWindows;
        tightened.ImportedFromAgent = true;
        tightened.GrayscaleEnabled = before.GrayscaleEnabled || next.GrayscaleEnabled;
        tightened.BlockingEnabled = before.BlockingEnabled || next.BlockingEnabled;
        tightened.UseFamilyDns = before.UseFamilyDns || next.UseFamilyDns;

        foreach (var app in next.Apps)
        {
            var existing = FindApp(tightened, app.Key);
            if (existing is null)
            {
                if (Rank(app.Category) <= 1)
                {
                    tightened.Apps.Add(Clone(app));
                }

                continue;
            }

            if (Rank(app.Category) <= Rank(existing.Category))
            {
                existing.Category = app.Category;
                existing.DisplayName = app.DisplayName ?? existing.DisplayName;
            }
        }

        tightened.Apps.RemoveAll(app => FindApp(next, app.Key) is null && Rank(app.Category) >= 1);

        foreach (var site in next.Sites)
        {
            var existing = FindSite(tightened, site.Domain);
            if (existing is null)
            {
                if (Rank(site.Category) <= 1)
                {
                    tightened.Sites.Add(new SiteRule { Domain = site.Domain, Category = site.Category });
                }

                continue;
            }

            if (Rank(site.Category) <= Rank(existing.Category))
            {
                existing.Category = site.Category;
            }
        }

        tightened.Sites.RemoveAll(site => FindSite(next, site.Domain) is null && Rank(site.Category) >= 1);
        return tightened;
    }

    public static IReadOnlyList<UnlockChange> Find(PolicyDocument enforced, PolicyDocument proposed)
    {
        var current = PolicyDocument.Normalize(enforced);
        var next = PolicyDocument.Normalize(proposed);
        var changes = new List<UnlockChange>();
        if (current.GrayscaleEnabled && !next.GrayscaleEnabled)
        {
            changes.Add(new UnlockChange
            {
                Id = "grayscale",
                Kind = "grayscale",
                Summary = "Turn grayscale off",
            });
        }

        if (current.BlockingEnabled && !next.BlockingEnabled)
        {
            changes.Add(new UnlockChange
            {
                Id = "blocking",
                Kind = "blocking",
                Summary = "Turn app blocking off",
            });
        }

        if (current.UseFamilyDns && !next.UseFamilyDns)
        {
            changes.Add(new UnlockChange
            {
                Id = "family",
                Kind = "family",
                Summary = "Turn off Cloudflare for Families",
            });
        }

        foreach (var app in next.Apps)
        {
            var existing = FindApp(current, app.Key);
            var currentRank = existing is null ? 1 : Rank(existing.Category);
            if (Rank(app.Category) > currentRank)
            {
                changes.Add(new UnlockChange
                {
                    Id = "app:" + app.Key + ":" + app.Category,
                    Kind = "app",
                    Key = app.Key,
                    Category = app.Category,
                    Summary = "Allow " + Label(app) + " in " + AccessName(app.Category),
                });
            }
        }

        foreach (var app in current.Apps)
        {
            if (FindApp(next, app.Key) is null && Rank(app.Category) < 1)
            {
                changes.Add(new UnlockChange
                {
                    Id = "remove-app:" + app.Key,
                    Kind = "removeApp",
                    Key = app.Key,
                    Summary = "Unblock " + Label(app),
                });
            }
        }

        foreach (var site in next.Sites)
        {
            var existing = FindSite(current, site.Domain);
            var currentRank = existing is null ? 1 : Rank(existing.Category);
            if (Rank(site.Category) > currentRank)
            {
                changes.Add(new UnlockChange
                {
                    Id = "site:" + site.Domain + ":" + site.Category,
                    Kind = "site",
                    Key = site.Domain,
                    Category = site.Category,
                    Summary = "Allow " + site.Domain + " in " + AccessName(site.Category),
                });
            }
        }

        foreach (var site in current.Sites)
        {
            if (FindSite(next, site.Domain) is null && Rank(site.Category) < 1)
            {
                changes.Add(new UnlockChange
                {
                    Id = "remove-site:" + site.Domain,
                    Kind = "removeSite",
                    Key = site.Domain,
                    Summary = "Unblock " + site.Domain,
                });
            }
        }

        return changes;
    }

    public static bool Apply(PolicyDocument policy, UnlockChange change)
    {
        switch (change.Kind)
        {
            case "grayscale":
                policy.GrayscaleEnabled = false;
                return true;
            case "blocking":
                policy.BlockingEnabled = false;
                return true;
            case "family":
                policy.UseFamilyDns = false;
                return true;
            case "app" when change.Key is not null && change.Category is AppCategory category:
                var app = FindApp(policy, change.Key);
                if (app is null)
                {
                    if (Rank(category) <= 1)
                    {
                        return false;
                    }

                    policy.Apps.Add(new AppRule { Key = change.Key, Category = category });
                    return true;
                }

                if (Rank(category) <= Rank(app.Category))
                {
                    return false;
                }

                app.Category = category;
                return true;
            case "removeApp" when change.Key is not null:
                var blocked = FindApp(policy, change.Key);
                if (blocked is null || Rank(blocked.Category) >= 1)
                {
                    return false;
                }

                policy.Apps.Remove(blocked);
                return true;
            case "site" when change.Key is not null && change.Category is AppCategory siteCategory:
                var site = FindSite(policy, change.Key);
                if (site is null)
                {
                    if (Rank(siteCategory) <= 1)
                    {
                        return false;
                    }

                    policy.Sites.Add(new SiteRule { Domain = change.Key, Category = siteCategory });
                    return true;
                }

                if (Rank(siteCategory) <= Rank(site.Category))
                {
                    return false;
                }

                site.Category = siteCategory;
                return true;
            case "removeSite" when change.Key is not null:
                var blockedSite = FindSite(policy, change.Key);
                if (blockedSite is null || Rank(blockedSite.Category) >= 1)
                {
                    return false;
                }

                policy.Sites.Remove(blockedSite);
                return true;
            default:
                return false;
        }
    }

    public static string FormatRemaining(long seconds)
    {
        if (seconds < 0)
        {
            seconds = 0;
        }

        if (seconds >= 3600)
        {
            var hours = seconds / 3600;
            var minutes = (seconds % 3600) / 60;
            return hours + (hours == 1 ? " hour " : " hours ") + minutes + (minutes == 1 ? " minute" : " minutes");
        }

        if (seconds >= 60)
        {
            var minutes = seconds / 60;
            return minutes + (minutes == 1 ? " minute" : " minutes");
        }

        return seconds + (seconds == 1 ? " second" : " seconds");
    }

    private static int Rank(AppCategory category) => category switch
    {
        AppCategory.Blocked => 0,
        AppCategory.Grayscale => 1,
        _ => 2,
    };

    private static string AccessName(AppCategory category) => category switch
    {
        AppCategory.Blocked => "the blocked list",
        AppCategory.Grayscale => "gray",
        _ => "colour",
    };

    private static string Label(AppRule app) =>
        string.IsNullOrWhiteSpace(app.DisplayName) ? app.Key : app.DisplayName.Trim();

    private static AppRule? FindApp(PolicyDocument policy, string key) =>
        policy.Apps.FirstOrDefault(rule => string.Equals(rule.Key, key, StringComparison.OrdinalIgnoreCase));

    private static SiteRule? FindSite(PolicyDocument policy, string domain) =>
        policy.Sites.FirstOrDefault(rule => string.Equals(rule.Domain, domain, StringComparison.OrdinalIgnoreCase));

    private static AppRule Clone(AppRule app) => new()
    {
        Key = app.Key,
        Category = app.Category,
        DisplayName = app.DisplayName,
        OriginalFileName = app.OriginalFileName,
        Publisher = app.Publisher,
        Sha256 = app.Sha256,
        ProductName = app.ProductName,
    };
}
