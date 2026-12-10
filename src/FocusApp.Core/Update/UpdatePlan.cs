using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FocusApp.Core.Update;

public readonly record struct UpdateOffer(Version Version, string SetupUrl, string ChecksumUrl);

/// <summary>
/// Decides whether a GitHub release is a Focus update this PC may install.
/// The file is only accepted from this repository, over HTTPS, and only when it is newer.
/// </summary>
public static class UpdatePlan
{
    public const string Owner = "Bobbysmobby";
    public const string Repo = "focus-app";
    public const string SetupName = "Focus-Setup.exe";
    public const string ChecksumName = "SHA256SUMS.txt";

    public static Version CurrentVersion()
    {
        var version = typeof(UpdatePlan).Assembly.GetName().Version ?? new Version(0, 0);
        return ThreePart(version);
    }

    public static Version ThreePart(Version version) =>
        new(version.Major, version.Minor, Math.Max(version.Build, 0));

    public static bool TryParseVersion(string? tag, out Version version)
    {
        version = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        var text = tag.Trim();
        if (text.StartsWith('v') || text.StartsWith('V'))
        {
            text = text[1..];
        }

        var dash = text.IndexOf('-');
        if (dash >= 0)
        {
            text = text[..dash];
        }

        if (!Version.TryParse(text, out var parsed))
        {
            return false;
        }

        version = ThreePart(parsed);
        return version > new Version(0, 0);
    }

    public static bool IsStrictlyNewer(Version current, Version candidate) =>
        ThreePart(candidate) > ThreePart(current);

    public static bool TryOffer(string? json, Version current, out UpdateOffer offer)
    {
        offer = default;
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (!root.TryGetProperty("tag_name", out var tag)
                || !TryParseVersion(tag.GetString(), out var version)
                || !IsStrictlyNewer(current, version)
                || !root.TryGetProperty("assets", out var assets))
            {
                return false;
            }

            string? setup = null;
            string? checksum = null;
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nameValue) ? nameValue.GetString() : null;
                var url = asset.TryGetProperty("browser_download_url", out var urlValue) ? urlValue.GetString() : null;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
                {
                    continue;
                }

                if (!IsAllowedStartUrl(url) || !url.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (string.Equals(name, SetupName, StringComparison.OrdinalIgnoreCase))
                {
                    setup = url;
                }
                else if (string.Equals(name, ChecksumName, StringComparison.OrdinalIgnoreCase))
                {
                    checksum = url;
                }
            }

            if (setup is null || checksum is null)
            {
                return false;
            }

            offer = new UpdateOffer(version, setup, checksum);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static bool IsAllowedStartUrl(string? url) =>
        TryDescribe(url, out var kind) && kind is UrlKind.ReleaseDownload;

    public static bool IsAllowedDuringDownload(string? url) =>
        TryDescribe(url, out var kind) && kind is not UrlKind.Rejected;

    public static string? ParseChecksum(string? text, string fileName)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim().TrimEnd('\r');
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var parts = line.Split((char[])null!, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
            {
                continue;
            }

            var hash = parts[0].ToLowerInvariant();
            var name = parts[^1].TrimStart('*');
            if (!name.Equals(fileName, StringComparison.OrdinalIgnoreCase) || !IsSha256Hex(hash))
            {
                continue;
            }

            return hash;
        }

        return null;
    }

    public static bool HashEquals(byte[] data, string expectedHex)
    {
        if (!IsSha256Hex(expectedHex))
        {
            return false;
        }

        var actual = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
        var expected = expectedHex.ToLowerInvariant();
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(actual),
            Encoding.ASCII.GetBytes(expected));
    }

    private static bool IsSha256Hex(string? value)
    {
        if (value is not { Length: 64 })
        {
            return false;
        }

        foreach (var ch in value)
        {
            var ok = ch is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F');
            if (!ok)
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryDescribe(string? url, out UrlKind kind)
    {
        kind = UrlKind.Rejected;
        if (string.IsNullOrWhiteSpace(url)
            || url.Contains("..", StringComparison.Ordinal)
            || url.Contains('%')
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || uri.Port is not 443 and not -1)
        {
            return false;
        }

        var path = Uri.UnescapeDataString(uri.AbsolutePath);
        if (path.Contains("..", StringComparison.Ordinal) || path.Contains('\\'))
        {
            return false;
        }

        var host = uri.IdnHost;
        var releasePrefix = $"/{Owner}/{Repo}/releases/download/";
        if (host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            && path.StartsWith(releasePrefix, StringComparison.OrdinalIgnoreCase))
        {
            kind = UrlKind.ReleaseDownload;
            return true;
        }

        if (host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase)
            && path.StartsWith($"/repos/{Owner}/{Repo}/releases/assets/", StringComparison.OrdinalIgnoreCase))
        {
            kind = UrlKind.ApiAsset;
            return true;
        }

        if (host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase))
        {
            kind = UrlKind.ReleaseCdn;
            return true;
        }

        return false;
    }

    private enum UrlKind
    {
        Rejected,
        ReleaseDownload,
        ApiAsset,
        ReleaseCdn,
    }
}
