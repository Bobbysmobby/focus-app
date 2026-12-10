using FocusApp.Core.Config;
using FocusApp.Core.Content;

namespace FocusApp.Service.Content;

internal static class ListUpdater
{
    internal static readonly (string Name, string Url)[] Sources =
    [
        ("hagezi-nsfw", "https://raw.githubusercontent.com/hagezi/dns-blocklists/main/domains/nsfw.txt"),
        ("hagezi-gambling", "https://raw.githubusercontent.com/hagezi/dns-blocklists/main/domains/gambling.txt"),
        ("hagezi-piracy", "https://raw.githubusercontent.com/hagezi/dns-blocklists/main/domains/anti.piracy.txt"),
        ("oisd-nsfw", "https://raw.githubusercontent.com/sjhgvr/oisd/main/oisd_nsfw_small.txt"),
        ("stevenblack-porn", "https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/porn/hosts"),
        ("stevenblack-gambling", "https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/gambling/hosts"),
        ("hagezi-doh", "https://raw.githubusercontent.com/hagezi/dns-blocklists/main/domains/doh.txt"),
    ];

    public static bool TryLoadCache(FilterState state)
    {
        try
        {
            if (!File.Exists(FocusPaths.ListCacheFile))
            {
                return false;
            }

            state.SetLists(File.ReadLines(FocusPaths.ListCacheFile));
            return true;
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Saved site list could not be read: " + ex.Message);
            return false;
        }
    }

    public static async Task RefreshAsync(FilterState state, bool keepExistingOnFailure, CancellationToken cancel)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var downloaded = false;
        var failed = false;
        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Focus/0.3");
        foreach (var source in Sources)
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                using var response = await client.GetAsync(source.Url, HttpCompletionOption.ResponseHeadersRead, cancel);
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    ServiceLog.Write("Site list was not found and was skipped: " + source.Name);
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                {
                    failed = true;
                    ServiceLog.Write("Site list " + source.Name + " returned " + (int)response.StatusCode + ".");
                    continue;
                }

                var added = 0;
                await using var stream = await response.Content.ReadAsStreamAsync(cancel);
                using var reader = new StreamReader(stream);
                while (await reader.ReadLineAsync(cancel) is { } line)
                {
                    var domain = BlocklistParser.ParseLine(line);
                    if (domain is null || !names.Add(domain))
                    {
                        continue;
                    }

                    added++;
                    if (names.Count >= 1_500_000)
                    {
                        break;
                    }
                }

                downloaded = true;
                ServiceLog.Write("Site list " + source.Name + " added " + added + " names.");
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                failed = true;
                ServiceLog.Write("Site list " + source.Name + " could not be downloaded: " + ex.Message);
            }
        }

        if (!downloaded || names.Count == 0 || (failed && keepExistingOnFailure))
        {
            ServiceLog.Write("Site lists could not be fully refreshed. The last saved list, safe search, and the built-in names stay on.");
            return;
        }

        state.SetLists(names);
        try
        {
            var path = FocusPaths.ListCacheFile;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            await File.WriteAllLinesAsync(temp, names, cancel);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Site list could not be saved: " + ex.Message);
        }
    }
}
