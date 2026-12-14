using System.Text;
using FocusApp.Core.Update;

namespace FocusApp.Core.Tests;

public class UpdatePlanTests
{
    private static readonly Version Current = new(0, 5, 0);

    [Theory]
    [InlineData("v0.5.1", true)]
    [InlineData("0.6.0", true)]
    [InlineData("v0.5.0", false)]
    [InlineData("0.4.9", false)]
    [InlineData("v0.5.0.0", false)]
    [InlineData("nope", false)]
    public void Only_a_strictly_newer_version_is_accepted(string tag, bool newer)
    {
        var parsed = UpdatePlan.TryParseVersion(tag, out var version);

        if (!newer)
        {
            Assert.True(!parsed || !UpdatePlan.IsStrictlyNewer(Current, version));
            return;
        }

        Assert.True(parsed);
        Assert.True(UpdatePlan.IsStrictlyNewer(Current, version));
    }

    [Fact]
    public void A_release_is_offered_only_from_this_repo()
    {
        var json = Release("v0.5.2",
            "https://github.com/Bobbysmobby/focus-app/releases/download/v0.5.2/Focus-Setup.exe",
            "https://github.com/Bobbysmobby/focus-app/releases/download/v0.5.2/SHA256SUMS.txt");

        Assert.True(UpdatePlan.TryOffer(json, Current, out var offer));
        Assert.Equal(new Version(0, 5, 2), offer.Version);
        Assert.True(UpdatePlan.IsAllowedStartUrl(offer.SetupUrl));
        Assert.True(UpdatePlan.IsAllowedStartUrl(offer.ChecksumUrl));
    }

    [Theory]
    [InlineData("https://github.com/other/focus-app/releases/download/v0.9.0/Focus-Setup.exe")]
    [InlineData("https://evil.example/Focus-Setup.exe")]
    [InlineData("http://github.com/Bobbysmobby/focus-app/releases/download/v0.9.0/Focus-Setup.exe")]
    [InlineData("https://github.com/Bobbysmobby/focus-app/releases/download/v0.9.0/../secret.exe")]
    [InlineData("https://user:pass@github.com/Bobbysmobby/focus-app/releases/download/v0.9.0/Focus-Setup.exe")]
    public void Other_download_addresses_are_rejected(string setupUrl)
    {
        var json = Release("v0.9.0", setupUrl,
            "https://github.com/Bobbysmobby/focus-app/releases/download/v0.9.0/SHA256SUMS.txt");

        Assert.False(UpdatePlan.TryOffer(json, Current, out _));
        Assert.False(UpdatePlan.IsAllowedStartUrl(setupUrl));
    }

    [Fact]
    public void A_cdn_redirect_is_allowed_and_a_random_host_is_not()
    {
        Assert.True(UpdatePlan.IsAllowedDuringDownload("https://release-assets.githubusercontent.com/github-production-release-asset/1"));
        Assert.True(UpdatePlan.IsAllowedDuringDownload("https://objects.githubusercontent.com/github-production-release-asset-2e65be/1"));
        Assert.False(UpdatePlan.IsAllowedDuringDownload("https://example.com/Focus-Setup.exe"));
        Assert.False(UpdatePlan.IsAllowedStartUrl("https://release-assets.githubusercontent.com/anything"));
    }

    [Fact]
    public void The_same_version_and_a_missing_checksum_are_not_offers()
    {
        var same = Release("v0.5.0",
            "https://github.com/Bobbysmobby/focus-app/releases/download/v0.5.0/Focus-Setup.exe",
            "https://github.com/Bobbysmobby/focus-app/releases/download/v0.5.0/SHA256SUMS.txt");
        var noChecksum = """
            {"tag_name":"v0.9.0","assets":[{"name":"Focus-Setup.exe","browser_download_url":"https://github.com/Bobbysmobby/focus-app/releases/download/v0.9.0/Focus-Setup.exe"}]}
            """;

        Assert.False(UpdatePlan.TryOffer(same, Current, out _));
        Assert.False(UpdatePlan.TryOffer(noChecksum, Current, out _));
        Assert.False(UpdatePlan.TryOffer("not json", Current, out _));
    }

    [Fact]
    public void The_checksum_line_has_to_match_the_setup_file()
    {
        const string sums = """
            # comment
            aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa  other.exe
            ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad  Focus-Setup.exe
            """;

        var hash = UpdatePlan.ParseChecksum(sums, "Focus-Setup.exe");

        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", hash);
        Assert.True(UpdatePlan.HashEquals(Encoding.ASCII.GetBytes("abc"), hash!));
        Assert.False(UpdatePlan.HashEquals(Encoding.ASCII.GetBytes("abd"), hash!));
        Assert.Null(UpdatePlan.ParseChecksum("zz  Focus-Setup.exe", "Focus-Setup.exe"));
    }

    [Fact]
    public void The_first_update_check_is_soon_after_start_and_retries_do_not_wait_hours()
    {
        Assert.Equal(TimeSpan.FromSeconds(20), UpdateSchedule.NextDelay(0));
        Assert.Equal(TimeSpan.FromMinutes(1), UpdateSchedule.NextDelay(1));
        Assert.Equal(TimeSpan.FromMinutes(2), UpdateSchedule.NextDelay(2));
        Assert.Equal(TimeSpan.FromHours(4), UpdateSchedule.NextDelay(8));
    }

    [Fact]
    public void Doh_json_yields_the_first_ipv4_address()
    {
        const string json = """
            {"Status":0,"Answer":[
              {"name":"api.github.com","type":5,"TTL":60,"data":"github.com"},
              {"name":"github.com","type":1,"TTL":60,"data":"140.82.112.5"}
            ]}
            """;

        Assert.Equal(System.Net.IPAddress.Parse("140.82.112.5"), DohAnswer.FirstIPv4(json));
        Assert.Null(DohAnswer.FirstIPv4("{\"Status\":0}"));
    }

    private static string Release(string tag, string setup, string checksum) =>
        $$"""
        {"tag_name":"{{tag}}","assets":[
          {"name":"Focus-Setup.exe","browser_download_url":"{{setup}}"},
          {"name":"SHA256SUMS.txt","browser_download_url":"{{checksum}}"}
        ]}
        """;
}
