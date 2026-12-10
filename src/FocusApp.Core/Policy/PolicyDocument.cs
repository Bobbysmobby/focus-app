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
        };

        foreach (var app in source.Apps ?? [])
        {
            if (!AppRuleKey.TryParse(app.Key, out var match) || !Enum.IsDefined(app.Category))
            {
                continue;
            }

            var key = AppRuleKey.Format(match);
            normalized.Apps.RemoveAll(existing => string.Equals(existing.Key, key, StringComparison.OrdinalIgnoreCase));
            normalized.Apps.Add(new AppRule { Key = key, Category = app.Category });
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
