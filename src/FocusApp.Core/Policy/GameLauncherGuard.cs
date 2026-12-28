namespace FocusApp.Core.Policy;

/// <summary>
/// PC game launchers, game clients, and torrent programs closed at every hour.
/// Chrome, Focus, Zoom, Teams, WhatsApp, Notion, and Windows stay open.
/// A renamed copy still closes when the original file name, product name, package, or install path is known.
/// </summary>
public static class GameLauncherGuard
{
    private static readonly HashSet<string> FileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "steam.exe",
        "steamwebhelper.exe",
        "epicgameslauncher.exe",
        "riotclientservices.exe",
        "riotclientux.exe",
        "valorant.exe",
        "valorant-win64-shipping.exe",
        "leagueclient.exe",
        "leagueclientux.exe",
        "battle.net.exe",
        "eadesktop.exe",
        "origin.exe",
        "upc.exe",
        "ubisoftconnect.exe",
        "galaxyclient.exe",
        "robloxplayerbeta.exe",
        "robloxplayerlauncher.exe",
        "robloxstudiobeta.exe",
        "minecraft.exe",
        "minecraftlauncher.exe",
        "prismlauncher.exe",
        "multimc.exe",
        "curseforge.exe",
        "overwolf.exe",
        "xboxpcapp.exe",
        "playnite.desktopapp.exe",
        "itch.exe",
        "chessbase.exe",
        "qbittorrent.exe",
        "utorrent.exe",
        "bittorrent.exe",
        "transmission-qt.exe",
        "deluge.exe",
        "tixati.exe",
        "vuze.exe",
        "biglybt.exe",
        "picotorrent.exe",
    };

    private static readonly string[] ProductTokens =
    [
        "steam",
        "epic games launcher",
        "epic games",
        "riot client",
        "valorant",
        "league of legends",
        "battle.net",
        "ea app",
        "ea desktop",
        "origin",
        "ubisoft connect",
        "ubisoft game launcher",
        "gog galaxy",
        "roblox",
        "minecraft launcher",
        "minecraft",
        "prism launcher",
        "multimc",
        "curseforge",
        "overwolf",
        "xbox",
        "playnite",
        "itch.io",
        "chessbase",
        "xbox app",
        "xbox pc",
        "qbittorrent",
        "utorrent",
        "bittorrent",
        "transmission",
        "deluge",
        "tixati",
        "vuze",
        "biglybt",
        "picotorrent",
    ];

    private static readonly string[] PathTokens =
    [
        "\\steam\\",
        "\\epic games\\",
        "\\riot games\\",
        "\\roblox\\",
        "\\qbittorrent\\",
        "\\utorrent\\",
        "\\bittorrent\\",
        "\\gog galaxy\\",
        "\\ubisoft\\ubisoft game launcher\\",
        "\\electronic arts\\ea desktop\\",
        "\\origin\\",
        "\\battle.net\\",
        "\\minecraft launcher\\",
        "\\prismlauncher\\",
        "\\multimc\\",
        "\\curseforge\\",
        "\\overwolf\\",
        "\\itch\\",
        "\\chessbase\\",
        "\\transmission\\",
        "\\deluge\\",
    ];

    private static readonly string[] PackageTokens =
    [
        "microsoft.gamingapp",
        "microsoft.xboxapp",
        "microsoft.minecraft",
        "robloxcorporation.roblox",
        "king.minecraft",
    ];

    public static bool IsKnownLauncher(AppFingerprint app)
    {
        if (IsExcluded(app))
        {
            return false;
        }

        if (Names(app).Any(FileNames.Contains))
        {
            return true;
        }

        if (PackageLooksLikeLauncher(app.PackageFamilyName) || PackageLooksLikeLauncher(app.Aumid))
        {
            return true;
        }

        if (PathLooksLikeLauncher(app.ImagePath))
        {
            return true;
        }

        var product = app.ProductName?.Trim() ?? "";
        if (product.Length == 0)
        {
            return false;
        }

        return ProductTokens.Any(token => ProductMatches(product, token));
    }

    public static string FriendlyName(AppFingerprint app)
    {
        if (!string.IsNullOrWhiteSpace(app.ProductName))
        {
            var product = app.ProductName.Trim();
            if (product.Length is > 1 and <= 80)
            {
                return product;
            }
        }

        var exe = Names(app).FirstOrDefault() ?? "";
        return exe switch
        {
            "steam.exe" or "steamwebhelper.exe" => "Steam",
            "epicgameslauncher.exe" => "Epic Games Launcher",
            "riotclientservices.exe" or "riotclientux.exe" => "Riot Client",
            "valorant.exe" or "valorant-win64-shipping.exe" => "VALORANT",
            "leagueclient.exe" or "leagueclientux.exe" => "League of Legends",
            "battle.net.exe" => "Battle.net",
            "eadesktop.exe" => "EA app",
            "origin.exe" => "Origin",
            "upc.exe" or "ubisoftconnect.exe" => "Ubisoft Connect",
            "galaxyclient.exe" => "GOG Galaxy",
            "robloxplayerbeta.exe" or "robloxplayerlauncher.exe" or "robloxstudiobeta.exe" => "Roblox",
            "minecraft.exe" or "minecraftlauncher.exe" => "Minecraft",
            "prismlauncher.exe" => "Prism Launcher",
            "multimc.exe" => "MultiMC",
            "curseforge.exe" => "CurseForge",
            "overwolf.exe" => "Overwolf",
            "xboxpcapp.exe" => "Xbox",
            "playnite.desktopapp.exe" => "Playnite",
            "itch.exe" => "itch.io",
            "chessbase.exe" => "ChessBase",
            "qbittorrent.exe" => "qBittorrent",
            "utorrent.exe" => "uTorrent",
            "bittorrent.exe" => "BitTorrent",
            "transmission-qt.exe" => "Transmission",
            "deluge.exe" => "Deluge",
            "tixati.exe" => "Tixati",
            "vuze.exe" => "Vuze",
            "biglybt.exe" => "BiglyBT",
            "picotorrent.exe" => "PicoTorrent",
            _ => string.IsNullOrEmpty(exe) ? "A game launcher" : exe,
        };
    }

    public static string NotifyKey(AppFingerprint app)
    {
        var original = Browsers.Exe(app.OriginalFileName);
        if (original is not null && FileNames.Contains(original))
        {
            return "game:" + original;
        }

        var file = Names(app).FirstOrDefault();
        if (!string.IsNullOrEmpty(file))
        {
            return "game:" + file;
        }

        if (!string.IsNullOrWhiteSpace(app.PackageFamilyName))
        {
            return "game:" + app.PackageFamilyName.ToLowerInvariant();
        }

        return "game:launcher";
    }

    private static bool IsExcluded(AppFingerprint app)
    {
        if (BrowserGuard.IsProtectedComponent(app) || BrowserGuard.IsChromeFamily(app))
        {
            return true;
        }

        var blob = string.Join(
            ' ',
            new[] { app.FileName, app.OriginalFileName, app.ProductName, app.PackageFamilyName, app.ImagePath }
                .Where(part => !string.IsNullOrWhiteSpace(part))).ToLowerInvariant();
        return blob.Contains("chrome", StringComparison.Ordinal)
            || blob.Contains("focus.exe", StringComparison.Ordinal)
            || blob.Contains("focusservice", StringComparison.Ordinal)
            || blob.Contains("zoom", StringComparison.Ordinal)
            || blob.Contains("teams", StringComparison.Ordinal)
            || blob.Contains("whatsapp", StringComparison.Ordinal)
            || blob.Contains("notion", StringComparison.Ordinal);
    }

    private static bool ProductMatches(string product, string token)
    {
        if (token is "steam" or "origin" or "xbox" or "transmission" or "minecraft")
        {
            return product.Equals(token, StringComparison.OrdinalIgnoreCase)
                || (token is not "xbox"
                    && (product.StartsWith(token + " ", StringComparison.OrdinalIgnoreCase)
                        || product.Contains(" " + token, StringComparison.OrdinalIgnoreCase)));
        }

        return product.Contains(token, StringComparison.OrdinalIgnoreCase);
    }

    private static bool PackageLooksLikeLauncher(string? packageOrAumid)
    {
        if (string.IsNullOrWhiteSpace(packageOrAumid))
        {
            return false;
        }

        return PackageTokens.Any(token => packageOrAumid.Contains(token, StringComparison.OrdinalIgnoreCase));
    }

    private static bool PathLooksLikeLauncher(string? path)
    {
        var normalized = AppRuleKey.NormalizePath(path ?? "").ToLowerInvariant();
        if (normalized.Length == 0)
        {
            return false;
        }

        if (!normalized.EndsWith('\\'))
        {
            normalized += "\\";
        }

        return PathTokens.Any(token => normalized.Contains(token, StringComparison.Ordinal));
    }

    private static IEnumerable<string> Names(AppFingerprint app)
    {
        var file = Browsers.Exe(app.FileName) ?? Browsers.Exe(app.ImagePath);
        if (file is not null)
        {
            yield return file;
        }

        var original = Browsers.Exe(app.OriginalFileName);
        if (original is not null)
        {
            yield return original;
        }
    }
}
