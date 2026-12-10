using FocusApp.Core.Policy;

namespace FocusApp.Core.Tests;

public class BlockingTests
{
    private static readonly string FirefoxHash = new string('a', 64);
    private static readonly string OtherHash = new string('b', 64);

    [Theory]
    [InlineData("msedge.exe")]
    [InlineData("firefox.exe")]
    [InlineData("brave.exe")]
    [InlineData("opera.exe")]
    [InlineData("vivaldi.exe")]
    [InlineData("tor.exe")]
    [InlineData("arc.exe")]
    [InlineData("iexplore.exe")]
    public void Everyday_browsers_are_blocked(string file)
    {
        var decision = BlockEvaluator.Evaluate(new PolicyDocument(), File(file));

        Assert.True(decision.Block);
        Assert.Equal(BlockReason.BuiltInBrowser, decision.Reason);
    }

    [Fact]
    public void Chrome_is_not_blocked()
    {
        var decision = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = "chrome.exe",
            ImagePath = @"C:\Program Files\Google\Chrome\Application\chrome.exe",
            OriginalFileName = "chrome.exe",
            ProductName = "Google Chrome",
            Publisher = "CN=Google LLC, O=Google LLC, L=Mountain View",
        });

        Assert.False(decision.Block);
    }

    [Fact]
    public void A_renamed_chrome_copy_is_still_chrome()
    {
        var decision = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = "browser.exe",
            OriginalFileName = "chrome.exe",
            ProductName = "Google Chrome",
        });

        Assert.False(decision.Block);
    }

    [Fact]
    public void Edge_is_blocked_and_web_view_is_not()
    {
        var edge = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = "msedge.exe",
            ImagePath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
            ProductName = "Microsoft Edge",
            Publisher = "CN=Microsoft Corporation, O=Microsoft Corporation",
        });
        var webView = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = "msedgewebview2.exe",
            ImagePath = @"C:\Program Files (x86)\Microsoft\EdgeWebView\Application\120.0.0.0\msedgewebview2.exe",
            OriginalFileName = "msedgewebview2.exe",
            ProductName = "Microsoft Edge WebView2 Runtime",
            Publisher = "CN=Microsoft Corporation, O=Microsoft Corporation",
        });

        Assert.True(edge.Block);
        Assert.Equal("Microsoft Edge", edge.DisplayName);
        Assert.False(webView.Block);
    }

    [Fact]
    public void A_renamed_firefox_is_still_blocked()
    {
        var byOriginalName = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = "video.exe",
            OriginalFileName = "firefox.exe",
            ProductName = "Mozilla Firefox",
            Publisher = "CN=Mozilla Corporation, O=Mozilla Corporation",
        });
        var byProductOnly = BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            FileName = "video.exe",
            OriginalFileName = "video.exe",
            ProductName = "Mozilla Firefox",
        });

        Assert.True(byOriginalName.Block);
        Assert.True(byProductOnly.Block);
        Assert.Equal(BlockReason.BuiltInBrowser, byOriginalName.Reason);
    }

    [Fact]
    public void Windows_components_are_not_closed_even_by_a_broad_rule()
    {
        var policy = new PolicyDocument();
        PolicyEdits.TryAddApp(policy, @"folder:C:\Windows", AppCategory.Blocked, out _);

        var svchost = BlockEvaluator.Evaluate(policy, new AppFingerprint
        {
            FileName = "svchost.exe",
            ImagePath = @"C:\Windows\System32\svchost.exe",
        });
        var explorer = BlockEvaluator.Evaluate(policy, new AppFingerprint
        {
            FileName = "explorer.exe",
            ImagePath = @"C:\Windows\explorer.exe",
        });

        Assert.False(svchost.Block);
        Assert.False(explorer.Block);
    }

    [Fact]
    public void An_explicit_colour_rule_does_not_let_edge_run()
    {
        var policy = new PolicyDocument();
        PolicyEdits.TryAddApp(policy, "msedge.exe", AppCategory.FullColor, out _);

        var decision = BlockEvaluator.Evaluate(policy, File("msedge.exe"));

        Assert.True(decision.Block);
        Assert.Equal(BlockReason.BuiltInBrowser, decision.Reason);
    }

    [Fact]
    public void A_user_can_block_an_ordinary_app_by_path_hash_or_signature()
    {
        var policy = new PolicyDocument();
        var fingerprint = new AppFingerprint
        {
            FileName = "steam.exe",
            ImagePath = @"D:\Games\Steam\steam.exe",
            OriginalFileName = "steam.exe",
            Publisher = "CN=Valve, O=Valve",
            Sha256 = FirefoxHash,
            ProductName = "Steam",
        };
        PolicyEdits.AddFingerprint(policy, fingerprint, AppCategory.Blocked);

        var moved = BlockEvaluator.Evaluate(policy, fingerprint with { ImagePath = @"E:\portable\steam.exe", FileName = "play.exe" });
        var sameHash = BlockEvaluator.Evaluate(policy, new AppFingerprint
        {
            FileName = "play.exe",
            ImagePath = @"C:\Temp\play.exe",
            Sha256 = FirefoxHash,
        });
        var signedCopy = BlockEvaluator.Evaluate(policy, new AppFingerprint
        {
            FileName = "play.exe",
            OriginalFileName = "steam.exe",
            Publisher = "Valve",
        });
        var different = BlockEvaluator.Evaluate(policy, new AppFingerprint
        {
            FileName = "notepad.exe",
            ImagePath = @"D:\Notes\notepad.exe",
            Sha256 = OtherHash,
        });

        Assert.True(moved.Block);
        Assert.True(sameHash.Block);
        Assert.True(signedCopy.Block);
        Assert.Equal(BlockReason.UserRule, sameHash.Reason);
        Assert.False(different.Block);
    }

    [Fact]
    public void A_specific_allow_beats_a_folder_block_for_ordinary_apps()
    {
        var policy = new PolicyDocument();
        PolicyEdits.TryAddApp(policy, @"folder:D:\Tools", AppCategory.Blocked, out _);
        PolicyEdits.TryAddApp(policy, @"path:D:\Tools\keep.exe", AppCategory.FullColor, out _);

        var decision = BlockEvaluator.Evaluate(policy, new AppFingerprint
        {
            FileName = "keep.exe",
            ImagePath = @"D:\Tools\keep.exe",
        });

        Assert.False(decision.Block);
    }

    [Fact]
    public void Store_edge_is_blocked_and_a_web_view_package_is_not()
    {
        Assert.True(BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            PackageFamilyName = "Microsoft.MicrosoftEdge.Stable_8wekyb3d8bbwe",
            FileName = "msedge.exe",
        }).Block);
        Assert.False(BlockEvaluator.Evaluate(new PolicyDocument(), new AppFingerprint
        {
            PackageFamilyName = "Microsoft.Win32WebViewHost_cw5n1h2txyewy",
            FileName = "Win32WebViewHost.exe",
            ProductName = "WebView Host",
        }).Block);
    }

    [Fact]
    public void Repeated_launches_do_not_notify_again_inside_the_quiet_period()
    {
        var gate = new NotificationGate(TimeSpan.FromSeconds(30));
        var start = new DateTimeOffset(2026, 12, 10, 2, 0, 0, TimeSpan.Zero);

        Assert.True(gate.ShouldNotify("firefox.exe", start));
        Assert.False(gate.ShouldNotify("firefox.exe", start.AddSeconds(5)));
        Assert.True(gate.ShouldNotify("msedge.exe", start.AddSeconds(5)));
        Assert.True(gate.ShouldNotify("firefox.exe", start.AddSeconds(30)));
    }

    [Fact]
    public void Rich_rules_survive_a_save()
    {
        var directory = Path.Combine(Path.GetTempPath(), "focus-block-" + Guid.NewGuid().ToString("n"));
        try
        {
            var document = new PolicyDocument();
            PolicyEdits.AddFingerprint(document, new AppFingerprint
            {
                FileName = "steam.exe",
                ImagePath = @"D:\Games\Steam\steam.exe",
                OriginalFileName = "steam.exe",
                Publisher = "CN=Valve, O=Valve",
                Sha256 = FirefoxHash,
                ProductName = "Steam",
            }, AppCategory.Blocked);
            document.ImportedFromAgent = true;

            var store = new FocusApp.Core.Config.PolicyStore(Path.Combine(directory, "policy.json"));
            store.Save(document);
            var loaded = store.Load();
            var rule = loaded.Apps.Single();

            Assert.True(loaded.ImportedFromAgent);
            Assert.Equal("steam.exe", rule.OriginalFileName);
            Assert.Equal("Valve", rule.Publisher);
            Assert.Equal(FirefoxHash, rule.Sha256);
            Assert.Equal(AppCategory.Blocked, rule.Category);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private static AppFingerprint File(string name) => new()
    {
        FileName = name,
        ImagePath = @"C:\Apps\" + name,
        OriginalFileName = name,
    };
}
