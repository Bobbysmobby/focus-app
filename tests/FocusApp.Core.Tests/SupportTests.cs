using FocusApp.Core.Config;
using FocusApp.Core.Grayscale;
using FocusApp.Core.Logging;
using FocusApp.Core.Policy;
using FocusApp.Core.State;

namespace FocusApp.Core.Tests;

public class UrlAndDomainTests
{
    [Theory]
    [InlineData("https://docs.google.com/document/d/abc?usp=1#h", "docs.google.com")]
    [InlineData("docs.google.com/document/d/abc", "docs.google.com")]
    [InlineData("HTTPS://YouTube.com:443/watch?v=secret", "youtube.com")]
    [InlineData("localhost:8080/admin", "localhost")]
    [InlineData("http://192.168.0.12/path", "192.168.0.12")]
    public void Host_is_kept_and_the_rest_of_the_address_is_dropped(string raw, string host)
    {
        var result = UrlPrivacy.TryGetHost(raw);

        Assert.Equal(host, result);
        Assert.DoesNotContain("/", result, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", result, StringComparison.Ordinal);
        Assert.DoesNotContain("abc", result, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("cute cats")]
    [InlineData("kittens")]
    [InlineData("chrome://newtab")]
    [InlineData("about:blank")]
    [InlineData("file:///C:/notes.txt")]
    [InlineData("edge://settings")]
    public void Non_websites_have_no_host(string? raw)
    {
        Assert.Null(UrlPrivacy.TryGetHost(raw));
    }

    [Fact]
    public void Unicode_hosts_are_normalized()
    {
        var host = UrlPrivacy.TryGetHost("https://münchen.de/path");

        Assert.NotNull(host);
        Assert.DoesNotContain("/", host, StringComparison.Ordinal);
        Assert.DoesNotContain("path", host, StringComparison.Ordinal);
    }

    [Fact]
    public void Domain_match_requires_a_label_boundary()
    {
        Assert.True(DomainMatcher.HostMatches("docs.google.com", "google.com"));
        Assert.True(DomainMatcher.HostMatches("google.com", "google.com"));
        Assert.False(DomainMatcher.HostMatches("notgoogle.com", "google.com"));
        Assert.False(DomainMatcher.HostMatches("google.com.evil.com", "google.com"));
    }
}

public class WindowFilterTests
{
    [Theory]
    [InlineData("StartMenuExperienceHost", "Windows.UI.Core.CoreWindow", true)]
    [InlineData("SearchHost", "", true)]
    [InlineData("explorer", "MultitaskingViewFrame", true)]
    [InlineData("explorer", "Shell_TrayWnd", true)]
    [InlineData("explorer", "XamlExplorerHostIslandWindow", true)]
    [InlineData("explorer", "#32768", true)]
    [InlineData("ApplicationFrameHost", "ApplicationFrameWindow", true)]
    [InlineData("explorer", "Progman", false)]
    [InlineData("notepad", "Notepad", false)]
    [InlineData("CalculatorApp", "Windows.UI.Core.CoreWindow", false)]
    public void Transient_windows_are_only_the_shell_chrome(string process, string cls, bool transient)
    {
        var snapshot = new ForegroundSnapshot { ProcessName = process, WindowClass = cls };

        Assert.Equal(transient, WindowFilter.IsTransient(snapshot));
    }

    [Fact]
    public void Our_own_process_is_transient()
    {
        Assert.True(WindowFilter.IsTransient(new ForegroundSnapshot
        {
            ProcessName = "notepad",
            IsOwnProcess = true,
        }));
    }
}

public class PolicyStoreTests
{
    [Fact]
    public void Roundtrip_keeps_rules_and_never_invents_a_history()
    {
        var directory = Path.Combine(Path.GetTempPath(), "focus-tests-" + Guid.NewGuid().ToString("n"));
        var path = Path.Combine(directory, "policy.json");
        try
        {
            var store = new PolicyStore(path);
            var document = store.Load();
            Assert.Equal(GrayscaleBackendKind.Magnification, document.Backend);
            Assert.True(document.StartWithWindows);
            Assert.Equal(15, document.RevealDurationSeconds);
            Assert.Equal(ChordKeys.RightCtrl, document.Chord.PrimaryVirtualKey);
            Assert.Equal(ChordKeys.RightShift, document.Chord.SecondaryVirtualKey);

            PolicyEdits.TryAddApp(document, "notepad.exe", AppCategory.FullColor, out _);
            PolicyEdits.TryAddSite(document, "https://docs.google.com/document/d/1", AppCategory.FullColor, out _);
            document.Backend = GrayscaleBackendKind.ColorFilters;
            document.RevealDurationSeconds = 3600;
            store.Save(document);

            var loaded = store.Load();
            var json = File.ReadAllText(path);

            Assert.Equal(GrayscaleBackendKind.ColorFilters, loaded.Backend);
            Assert.Equal(15, loaded.RevealDurationSeconds);
            Assert.Equal("exe:notepad.exe", loaded.Apps[0].Key);
            Assert.Equal("docs.google.com", loaded.Sites[0].Domain);
            Assert.DoesNotContain("document", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("history", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("http", json, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void Corrupt_file_falls_back_to_defaults_and_keeps_a_copy()
    {
        var directory = Path.Combine(Path.GetTempPath(), "focus-tests-" + Guid.NewGuid().ToString("n"));
        var path = Path.Combine(directory, "policy.json");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(path, "{ this is not json");
            var loaded = new PolicyStore(path).Load();

            Assert.Empty(loaded.Apps);
            Assert.Equal(15, loaded.RevealDurationSeconds);
            Assert.True(File.Exists(path + ".bad"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Adding_the_same_app_replaces_its_category()
    {
        var document = new PolicyDocument();
        PolicyEdits.TryAddApp(document, "notepad.exe", AppCategory.FullColor, out _);
        PolicyEdits.TryAddApp(document, "NOTEPAD", AppCategory.Blocked, out _);

        Assert.Single(document.Apps);
        Assert.Equal(AppCategory.Blocked, document.Apps[0].Category);
    }
}

public class GrayscaleCoordinatorTests
{
    [Fact]
    public void The_same_colour_is_not_sent_twice()
    {
        var mag = new FakeSwitch(GrayscaleBackendKind.Magnification);
        var filters = new FakeSwitch(GrayscaleBackendKind.ColorFilters);
        var coordinator = new GrayscaleCoordinator(mag, filters, GrayscaleBackendKind.Magnification);

        coordinator.Apply(DesiredColor.Grayscale);
        var skipped = coordinator.Apply(DesiredColor.Grayscale);

        Assert.Equal(GrayscaleApplyResult.NotNeeded, skipped);
        Assert.Equal([true], mag.Calls);
        Assert.Empty(filters.Calls);
        Assert.Single(coordinator.Latency.Recent);
    }

    [Fact]
    public void A_failed_apply_is_retried()
    {
        var mag = new FakeSwitch(GrayscaleBackendKind.Magnification) { Fail = true };
        var filters = new FakeSwitch(GrayscaleBackendKind.ColorFilters);
        var coordinator = new GrayscaleCoordinator(mag, filters, GrayscaleBackendKind.Magnification);

        var first = coordinator.Apply(DesiredColor.Grayscale);
        mag.Fail = false;
        var second = coordinator.Apply(DesiredColor.Grayscale);

        Assert.False(first.Success);
        Assert.True(second.Success);
        Assert.Equal([true, true], mag.Calls);
        Assert.Null(coordinator.LastError);
    }

    [Fact]
    public void Switching_while_gray_does_not_leave_both_backends_gray()
    {
        var mag = new FakeSwitch(GrayscaleBackendKind.Magnification);
        var filters = new FakeSwitch(GrayscaleBackendKind.ColorFilters);
        var coordinator = new GrayscaleCoordinator(mag, filters, GrayscaleBackendKind.Magnification);
        coordinator.Apply(DesiredColor.Grayscale);

        coordinator.Use(GrayscaleBackendKind.ColorFilters, DesiredColor.Grayscale);

        Assert.Equal(GrayscaleBackendKind.ColorFilters, coordinator.ActiveKind);
        Assert.False(mag.Grayscale);
        Assert.True(filters.Grayscale);
        Assert.Equal(DesiredColor.Grayscale, coordinator.AppliedGrayscale == true
            ? DesiredColor.Grayscale
            : DesiredColor.FullColor);
    }

    [Fact]
    public void Measure_both_restores_the_chosen_backend_and_colour()
    {
        var mag = new FakeSwitch(GrayscaleBackendKind.Magnification, TimeSpan.FromMilliseconds(10));
        var filters = new FakeSwitch(GrayscaleBackendKind.ColorFilters, TimeSpan.FromMilliseconds(200));
        var coordinator = new GrayscaleCoordinator(mag, filters, GrayscaleBackendKind.Magnification);
        coordinator.Apply(DesiredColor.Grayscale);

        var samples = coordinator.MeasureBoth(DesiredColor.Grayscale);

        Assert.Equal(4, samples.Count);
        Assert.Equal(GrayscaleBackendKind.Magnification, samples[0].Backend);
        Assert.True(samples[0].Grayscale);
        Assert.False(samples[1].Grayscale);
        Assert.Equal(GrayscaleBackendKind.ColorFilters, samples[2].Backend);
        Assert.True(samples[2].Grayscale);
        Assert.False(samples[3].Grayscale);
        Assert.Equal(GrayscaleBackendKind.Magnification, coordinator.ActiveKind);
        Assert.True(mag.Grayscale);
        Assert.False(filters.Grayscale);
    }

    [Fact]
    public void Median_uses_successful_samples_only()
    {
        var log = new LatencyLog(capacity: 2);
        log.Add(Sample(TimeSpan.FromMilliseconds(10), success: true));
        log.Add(Sample(TimeSpan.FromMilliseconds(30), success: true));
        log.Add(Sample(TimeSpan.FromMilliseconds(5), success: false));
        Assert.Equal(2, log.Recent.Count);

        log = new LatencyLog();
        log.Add(Sample(TimeSpan.FromMilliseconds(10), success: true));
        log.Add(Sample(TimeSpan.FromMilliseconds(30), success: true));
        log.Add(Sample(TimeSpan.FromMilliseconds(5), success: false));

        var summary = log.Summarize(GrayscaleBackendKind.Magnification);

        Assert.Equal(2, summary.Successes);
        Assert.Equal(TimeSpan.FromMilliseconds(20), summary.MedianSuccess);
        Assert.Equal(TimeSpan.FromMilliseconds(30), summary.LastSuccess);
        Assert.Equal("10 ms", LatencyLog.Format(TimeSpan.FromMilliseconds(10.2)));
        Assert.Equal("<1 ms", LatencyLog.Format(TimeSpan.FromMicroseconds(50)));
    }

    private static LatencySample Sample(TimeSpan elapsed, bool success) => new(
        GrayscaleBackendKind.Magnification,
        true,
        elapsed,
        success,
        DateTimeOffset.UnixEpoch);

    private sealed class FakeSwitch : IGrayscaleSwitch
    {
        private readonly TimeSpan _elapsed;

        public FakeSwitch(GrayscaleBackendKind kind, TimeSpan? elapsed = null)
        {
            Kind = kind;
            _elapsed = elapsed ?? TimeSpan.FromMilliseconds(5);
        }

        public GrayscaleBackendKind Kind { get; }

        public List<bool> Calls { get; } = [];

        public bool Grayscale { get; private set; }

        public bool Fail { get; set; }

        public GrayscaleApplyResult Apply(bool grayscale)
        {
            Calls.Add(grayscale);
            if (Fail)
            {
                return new GrayscaleApplyResult(false, _elapsed, "boom");
            }

            Grayscale = grayscale;
            return new GrayscaleApplyResult(true, _elapsed, null);
        }

        public bool TryReadIsGrayscale(out bool grayscale)
        {
            grayscale = Grayscale;
            return true;
        }
    }
}

public class LogScrubberTests
{
    [Fact]
    public void Urls_are_removed_from_text_that_might_be_logged()
    {
        var scrubbed = LogScrubber.Scrub("boom at https://docs.google.com/document/d/abc?x=1 and done");

        Assert.DoesNotContain("docs.google.com", scrubbed, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("abc", scrubbed, StringComparison.Ordinal);
        Assert.Contains("[redacted]", scrubbed, StringComparison.Ordinal);
    }
}
