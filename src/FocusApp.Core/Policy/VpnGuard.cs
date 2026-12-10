namespace FocusApp.Core.Policy;

/// <summary>
/// Known VPN programs. A VPN that only looks like ordinary web traffic cannot be spotted this way.
/// </summary>
public static class VpnGuard
{
    private static readonly string[] Tokens =
    [
        "nordvpn",
        "expressvpn",
        "protonvpn",
        "surfshark",
        "windscribe",
        "cyberghost",
        "mullvad",
        "openvpn",
        "wireguard",
        "tunnelbear",
        "atlasvpn",
        "urbanvpn",
        "privateinternetaccess",
        "hotspotshield",
        "hideme",
    ];

    public static bool IsKnownClient(AppFingerprint app)
    {
        if (BrowserGuard.IsProtectedComponent(app) || BrowserGuard.IsChromeFamily(app))
        {
            return false;
        }

        var blob = string.Join(
            ' ',
            new[] { app.FileName, app.OriginalFileName, app.ProductName }
                .Where(part => !string.IsNullOrWhiteSpace(part))).ToLowerInvariant();
        if (blob.Length == 0)
        {
            return false;
        }

        return Tokens.Any(token => blob.Contains(token, StringComparison.Ordinal));
    }
}
