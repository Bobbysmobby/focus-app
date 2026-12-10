using System.Text.Json;
using System.Text.Json.Serialization;

namespace FocusApp.Core.Policy;

public sealed class PolicyDocument
{
    public const int CurrentSchemaVersion = 1;

    /// <summary>The 15-second reveal is fixed in stage 1. The one-hour break is a later feature.</summary>
    public const int StageOneRevealSeconds = 15;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public GrayscaleBackendKind Backend { get; set; } = GrayscaleBackendKind.Magnification;

    public int RevealDurationSeconds { get; set; } = StageOneRevealSeconds;

    public ChordKeys Chord { get; set; } = new();

    public bool StartWithWindows { get; set; } = true;

    /// <summary>
    /// When this is on, domain lookups that Focus allows are sent to Cloudflare for Families.
    /// Turning it off waits 24 hours. Turning it on is immediate.
    /// </summary>
    public bool UseFamilyDns { get; set; } = true;

    /// <summary>Turning this off waits 24 hours. The screen stays gray until the wait finishes.</summary>
    public bool GrayscaleEnabled { get; set; } = true;

    /// <summary>Turning this off waits 24 hours. Closing blocked apps stays on until the wait finishes.</summary>
    public bool BlockingEnabled { get; set; } = true;

    /// <summary>
    /// Set once the service has accepted the agent's lists, so an empty block list
    /// is not filled again from an old copy. Later stages can ignore a tampered file.
    /// </summary>
    public bool ImportedFromAgent { get; set; }

    public List<AppRule> Apps { get; set; } = [];

    public List<SiteRule> Sites { get; set; } = [];

    public static PolicyDocument Normalize(PolicyDocument? document)
    {
        var source = document ?? new PolicyDocument();
        var normalized = new PolicyDocument
        {
            SchemaVersion = CurrentSchemaVersion,
            Backend = Enum.IsDefined(source.Backend) ? source.Backend : GrayscaleBackendKind.Magnification,
            // Stage 1 always reveals for 15 seconds. A hand-edited JSON file cannot turn this into the later one-hour break.
            RevealDurationSeconds = StageOneRevealSeconds,
            Chord = source.Chord is { IsValid: true } chord ? chord : new ChordKeys(),
            StartWithWindows = source.StartWithWindows,
            UseFamilyDns = source.UseFamilyDns,
            GrayscaleEnabled = source.GrayscaleEnabled,
            BlockingEnabled = source.BlockingEnabled,
            ImportedFromAgent = source.ImportedFromAgent,
        };

        foreach (var app in source.Apps ?? [])
        {
            if (!AppRuleKey.TryParse(app.Key, out var match) || !Enum.IsDefined(app.Category))
            {
                continue;
            }

            var key = AppRuleKey.Format(match);
            normalized.Apps.RemoveAll(existing => string.Equals(existing.Key, key, StringComparison.OrdinalIgnoreCase));
            normalized.Apps.Add(new AppRule
            {
                Key = key,
                Category = app.Category,
                DisplayName = CleanLabel(app.DisplayName),
                OriginalFileName = Browsers.Exe(app.OriginalFileName),
                Publisher = PublisherName.Simplify(app.Publisher),
                Sha256 = HashText.Normalize(app.Sha256),
                ProductName = CleanLabel(app.ProductName),
            });
        }

        foreach (var site in source.Sites ?? [])
        {
            var host = UrlPrivacy.TryGetHost(site.Domain);
            if (host is null || !Enum.IsDefined(site.Category))
            {
                continue;
            }

            normalized.Sites.RemoveAll(existing => string.Equals(existing.Domain, host, StringComparison.OrdinalIgnoreCase));
            normalized.Sites.Add(new SiteRule { Domain = host, Category = site.Category });
        }

        return normalized;
    }

    private static string? CleanLabel(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        return text.Length > 120 ? text[..120] : text;
    }
}

public static class PolicyJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };
}
