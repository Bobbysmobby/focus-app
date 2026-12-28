namespace FocusApp.Core.Content;

/// <summary>
/// Always-on blocks for online chess, browser games, pirate streaming, and PC game downloads.
/// These names stay blocked after noon Singapore time. YouTube is not listed: it stays on the
/// existing video schedule. Legitimate .io sites and work tools are not listed.
/// </summary>
public static class LeisureBlocklist
{
    public static IReadOnlyList<string> Suffixes { get; } =
    [
        // Online chess
        "chess.com", "lichess.org", "chess24.com", "chesskid.com", "playchess.com", "chess.org",
        "chessclub.com", "chesstempo.com", "247chess.com", "sparkchess.com", "pychess.org",
        "immortal.game", "worldchess.com", "chessbase.com", "aimchess.com", "chessable.com",
        "chessgames.com", "nextchessmove.com", "chess-online.com", "365chess.com", "chessvariants.com",

        // Browser game portals and named .io / casual games
        "poki.com", "poki.gdn", "crazygames.com", "coolmathgames.com", "miniclip.com",
        "addictinggames.com", "armorgames.com", "kongregate.com", "newgrounds.com", "y8.com",
        "friv.com", "kizi.com", "silvergames.com", "lagged.com", "gamepix.com", "gamezop.com",
        "gamedistribution.com", "itch.io", "itch.zone", "roblox.com", "rbxcdn.com", "now.gg",
        "playhop.com", "1001games.com", "twoplayergames.org", "snokido.com", "hoodamath.com",
        "pogo.com", "arkadium.com", "geoguessr.com", "jstris.jezevec10.com", "tetris.com",
        "skribbl.io", "gartic.io", "garticphone.com", "codenames.game", "colonist.io",
        "boardgamearena.com", "playok.com", "cardgames.io", "solitaired.com", "247games.com",
        "freeonlinegames.com", "kbhgames.com", "iogames.space", "io-games.com", "titotu.io",
        "kevin.games", "agar.io", "slither.io", "krunker.io", "diep.io", "arras.io",
        "shellshock.io", "surviv.io", "survev.io", "suroi.io", "zombsroyale.io", "zombs.io",
        "mope.io", "bonk.io", "paper-io.com", "paperio.site", "hole-io.com", "holeio.com",
        "tetr.io", "moomoo.io", "starve.io", "deeeep.io", "wings.io", "splix.io", "wormax.io",
        "wormate.io", "littlebigsnake.com", "lordz.io", "evowars.io", "brutal.io", "powerline.io",
        "hexar.io", "florr.io", "scenexe.io", "voxiom.io", "venge.io", "kirka.io", "deadshot.io",
        "smashkarts.io", "narrow.one", "1v1.lol", "justbuild.lol", "buildnow.gg", "bloxd.io",
        "ev.io", "taming.io", "devast.io", "dynast.io", "digdig.io", "gulper.io", "snake.io",
        "stumbleguys.com", "amongus.io", "drawaria.online", "territorial.io", "openfront.io",
        "generals.io", "warbrokers.io", "gats.io", "spinz.io", "orteil.dashnet.org",

        // Pirate movie / TV / anime streaming (common current hosts; mirrors also match the heuristic)
        "123movies.com", "123movies.to", "fmovies.to", "fmovies.wtf", "soap2day.to", "soap2day.rs",
        "flixhq.to", "hdtoday.to", "himovies.to", "sflix.to", "bflix.to", "yesmovies.to",
        "putlocker.vip", "gomovies.sx", "lookmovie.io", "hurawatch.bz", "braflix.ru", "cineb.rs",
        "vidsrc.to", "vidsrc.me", "aniwatch.to", "hianime.to", "9anime.to", "gogoanime3.co",
        "kissasian.sh", "dramacool.pa", "myflixer.to", "solarmovie.to", "primewire.tf",
        "dopebox.to", "fboxz.to", "flixtor.to", "moviesjoy.to", "onionplay.se", "nunflix.org",
        "rivestream.org", "cineby.app", "vidbinge.com", "vidlink.pro", "2embed.cc", "multiembed.mov",
        "smashystream.com", "superembed.stream", "movies2watch.tv", "tinyzone.tv", "upmovies.to",
        "watchug.to", "hydrahd.ru", "novafork.com",

        // PC game stores, downloaders, repacks, and torrent sites
        "steampowered.com", "steamcommunity.com", "steamstatic.com", "steamcontent.com",
        "steam-chat.com", "epicgames.com", "riotgames.com", "playvalorant.com", "leagueoflegends.com",
        "battle.net", "blizzard.com", "ea.com", "origin.com", "ubisoft.com", "gog.com",
        "minecraft.net", "mojang.com", "curseforge.com", "nexusmods.com", "modrinth.com",
        "gamejolt.com", "humblebundle.com", "fanatical.com", "g2a.com", "cdkeys.com", "eneba.com",
        "greenmangaming.com", "xbox.com", "geforcenow.com", "boosteroid.com", "parsec.app",
        "fitgirl-repacks.site", "dodi-repacks.site", "steamunlocked.net", "steamrip.com",
        "ovagames.com", "oceanofgames.com", "igg-games.com", "skidrowreloaded.com",
        "skidrowcodex.net", "elamigos.site", "gog-games.to", "cs.rin.ru", "thepiratebay.org",
        "thepiratebay.party", "1337x.to", "1337x.st", "nyaa.si", "rutracker.org", "yts.mx",
        "yts.rs", "rarbg.to", "torrentgalaxy.to", "ext.to", "limetorrents.lol",
        "kickasstorrents.to", "qbittorrent.org", "utorrent.com", "bittorrent.com",
        "transmissionbt.com", "deluge-torrent.org",
    ];

    /// <summary>Exact hosts written to the hosts file. Hosts does not match subdomains.</summary>
    public static IReadOnlyList<string> HostNames { get; } =
    [
        "chess.com", "www.chess.com", "lichess.org", "www.lichess.org",
        "chess24.com", "www.chess24.com", "chesskid.com", "www.chesskid.com",
        "poki.com", "www.poki.com", "crazygames.com", "www.crazygames.com",
        "coolmathgames.com", "www.coolmathgames.com", "itch.io", "www.itch.io",
        "roblox.com", "www.roblox.com", "web.roblox.com",
        "agar.io", "slither.io", "krunker.io", "diep.io", "skribbl.io",
        "steampowered.com", "store.steampowered.com", "steamcommunity.com", "www.steamcommunity.com",
        "epicgames.com", "www.epicgames.com", "store.epicgames.com",
        "riotgames.com", "www.riotgames.com", "playvalorant.com", "www.playvalorant.com",
        "leagueoflegends.com", "www.leagueoflegends.com",
        "thepiratebay.org", "1337x.to",
        "fmovies.to", "soap2day.to", "123movies.to",
    ];

    private static readonly DomainBlocklist List = new(Suffixes);

    private static readonly string[] AllowedSuffixes =
    [
        "github.io", "cursor.io", "socket.io", "shields.io",
        "notion.so", "docs.google.com", "google.com", "microsoft.com", "live.com",
        "login.microsoftonline.com", "meta.ai", "zoom.us", "meet.google.com",
        "teams.microsoft.com", "whatsapp.com", "substack.com", "seriouseats.com",
        "imdb.com", "wikipedia.org", "youtube.com",
    ];

    public static bool ContainsHost(string? host)
    {
        if (IsAllowed(host))
        {
            return false;
        }

        return List.ContainsHost(host) || PiracyHeuristic.IsPiracyHost(host);
    }

    public static bool IsAllowed(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        var name = host.Trim().Trim('.').ToLowerInvariant();
        foreach (var suffix in AllowedSuffixes)
        {
            if (name.Equals(suffix, StringComparison.Ordinal) || name.EndsWith("." + suffix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
