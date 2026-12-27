using System.Windows;
using System.Windows.Controls;
using FocusApp.Core.Grayscale;
using FocusApp.Core.Policy;
using FocusApp.Agent;

namespace FocusApp.Agent.Ui;

public partial class MainWindow : Window
{
    private readonly AgentController _controller;
    private readonly TrayIcon _tray;
    private readonly CountdownWindow _countdown = new();
    private readonly EventWaitHandle _showEvent;
    private bool _refreshing;
    private string? _note;
    private string? _announcedBlock;
    private string? _announcedUpdate;

    private void TrySetIcon()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe))
            {
                return;
            }

            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(exe);
            if (icon is null)
            {
                return;
            }

            Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle,
                Int32Rect.Empty,
                System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
        }
        catch
        {
            // The window still opens if the icon cannot be read.
        }
    }

    public MainWindow(EventWaitHandle showEvent)
    {
        InitializeComponent();
        _showEvent = showEvent;
        _controller = new AgentController(Dispatcher);
        _controller.Changed += Refresh;
        _tray = new TrayIcon(ShowFromTray);
        TrySetIcon();
        BackendBox.Items.Add(new ComboBoxItem { Content = "Magnification", Tag = GrayscaleBackendKind.Magnification });
        BackendBox.Items.Add(new ComboBoxItem { Content = "Color Filters", Tag = GrayscaleBackendKind.ColorFilters });
        OtherCategoryBox.Items.Add(new ComboBoxItem { Content = "Gray", Tag = AppCategory.Grayscale });
        OtherCategoryBox.Items.Add(new ComboBoxItem { Content = "Blocked", Tag = AppCategory.Blocked });
        OtherCategoryBox.SelectedIndex = 0;
        OtherKindBox.Items.Add("App");
        OtherKindBox.Items.Add("Site");
        OtherKindBox.SelectedIndex = 0;
        var unlockTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        unlockTimer.Tick += (_, _) => _controller.TickUnlockDisplay();
        unlockTimer.Start();
        ThreadPool.RegisterWaitForSingleObject(_showEvent, (_, _) =>
        {
            _showEvent.Reset();
            Dispatcher.BeginInvoke(ShowFromTray);
        }, null, Timeout.Infinite, false);
    }

    public void StartAgent()
    {
        _controller.Start();
        Refresh();
    }

    public void NotifyAutostart() => _tray.Balloon();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }

    private void ShowFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void Refresh()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(Refresh);
            return;
        }

        if (!_controller.RecordingChord && _note is not null && _note.StartsWith("Hold the two", StringComparison.Ordinal))
        {
            _note = null;
        }

        _refreshing = true;
        try
        {
            var state = _controller.State;
            CurrentAppText.Text = string.IsNullOrWhiteSpace(state.ProcessName) ? "Nothing yet" : state.ProcessName;
            CurrentFileText.Text = string.IsNullOrWhiteSpace(state.ProcessPath) ? "" : Path.GetFileName(state.ProcessPath);
            var colour = state.Color == DesiredColor.FullColor;
            ColourText.Text = colour ? "Colour" : "Gray";
            ColourText.Foreground = colour
                ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(18, 122, 78))
                : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(70, 68, 64));
            ReasonLine.Text = ReasonText.Describe(state.Reason);
            ChromeNowText.Text = ChromeLine(state);
            _tray.SetGrayscale(!colour);

            SelectBackend(_controller.Backend);
            var last = _controller.LastLatency;
            LastSwitchText.Text = last is null
                ? "No timed change yet."
                : "Last change: " + LatencyLog.Format(last.Value.Elapsed) + " (" + BackendLabel(last.Value.Backend) + ")";
            if (_controller.LastComparison.Count > 0)
            {
                CompareResultText.Text = FormatComparison(_controller.LastComparison);
            }

            Fill(AppList, _controller.Policy.Apps.Where(rule => rule.Category == AppCategory.FullColor).Select(rule => (Label(rule), rule.Key)));
            Fill(SiteList, _controller.Policy.Sites.Where(rule => rule.Category == AppCategory.FullColor).Select(rule => (rule.Domain, rule.Domain)));
            Fill(BlockList, _controller.Policy.Apps.Where(rule => rule.Category == AppCategory.Blocked).Select(rule => (Label(rule), rule.Key)));
            Fill(OtherList, OtherRules());
            var blockingOn = _controller.BlockingOn;
            BlockingStatusText.Text = blockingOn
                ? "App blocking is on. Blocked apps are closed as soon as they start."
                : "App blocking is off. Turn it on once. Windows will ask for permission.";
            InstallBlockingButton.Visibility = blockingOn ? Visibility.Collapsed : Visibility.Visible;
            Fill(ExtraBlockList, _controller.Policy.Sites.Where(rule => rule.Category == AppCategory.Blocked).Select(rule => (rule.Domain, rule.Domain)));
            FamilyDnsBox.IsChecked = _controller.Policy.UseFamilyDns;
            RebuildUnlocks();
            if (!string.IsNullOrWhiteSpace(_controller.LastBlocked) && _controller.LastBlocked != _announcedBlock)
            {
                _announcedBlock = _controller.LastBlocked;
                LastBlockedText.Text = _announcedBlock switch
                {
                    "An inappropriate site" => "Focus blocked an inappropriate site.",
                    "Videos are blocked until 12:00pm" => "Videos are blocked until 12:00pm Singapore time.",
                    "Content filter paused" => "Focus could not filter sites, so browsing was left open.",
                    "Family DNS is unreachable" => "Cloudflare for Families could not be reached. Lookups are using regular Cloudflare.",
                    _ => "Last closed: " + _announcedBlock,
                };
                _tray.NotifyBlocked(_announcedBlock);
            }

            var reveal = state.RevealEndsAt is { } ends
                ? Math.Max(1, (int)Math.Ceiling((ends - DateTimeOffset.UtcNow).TotalSeconds))
                : 0;
            RevealLine.Text = reveal > 0
                ? $"Colour for {reveal} more seconds. Pressing the keys again does not add time."
                : $"{_controller.Policy.Chord.Describe()} shows colour for 15 seconds. You can use it as often as you like. Pressing again while it is running does not add time.";
            ChordButton.Content = _controller.RecordingChord ? "Press two modifier keys…" : "Change keys";
            StartWithWindowsBox.IsChecked = _controller.Policy.StartWithWindows;
            var notes = new List<string>();
            if (!string.IsNullOrWhiteSpace(_note))
            {
                notes.Add(_note);
            }

            if (!string.IsNullOrWhiteSpace(_controller.LastError))
            {
                notes.Add(_controller.LastError);
            }

            if (!_controller.ChordHookInstalled)
            {
                notes.Add("The colour-reveal keys could not be installed.");
            }

            NoteText.Text = string.Join(Environment.NewLine, notes);
            VersionText.Text = string.IsNullOrWhiteSpace(_controller.VersionLabel) ? "" : "Version " + _controller.VersionLabel;
            UpdateText.Text = _controller.LastUpdate ?? "";
            if (!string.IsNullOrWhiteSpace(_controller.LastUpdate) && _controller.LastUpdate != _announcedUpdate)
            {
                _announcedUpdate = _controller.LastUpdate;
                _tray.NotifyUpdate(_controller.LastUpdate);
            }
            if (reveal > 0)
            {
                _countdown.ShowSeconds(reveal, _controller.ForegroundHwnd);
            }
            else if (_countdown.IsVisible)
            {
                _countdown.Hide();
            }
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void KeepApp_Click(object sender, RoutedEventArgs e) =>
        Run(() => _controller.TryAddCurrentApp(AppCategory.FullColor, out var error) ? null : error);

    private void AddApp_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _controller.TryAddApp(AppNameBox.Text, AppCategory.FullColor, out var error) ? null : error);
        if (string.IsNullOrWhiteSpace(_note))
        {
            AppNameBox.Clear();
        }
    }

    private void RemoveApp_Click(object sender, RoutedEventArgs e)
    {
        if (AppList.SelectedItem is ListBoxItem item && item.Tag is string key)
        {
            _controller.RemoveApp(key);
            _note = null;
        }
    }

    private void KeepSite_Click(object sender, RoutedEventArgs e) =>
        Run(() => _controller.TryAddCurrentSite(AppCategory.FullColor, out var error) ? null : error);

    private void AddSite_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _controller.TryAddSite(SiteBox.Text, AppCategory.FullColor, out var error) ? null : error);
        if (string.IsNullOrWhiteSpace(_note))
        {
            SiteBox.Clear();
        }
    }

    private void RemoveSite_Click(object sender, RoutedEventArgs e)
    {
        if (SiteList.SelectedItem is ListBoxItem item && item.Tag is string domain)
        {
            _controller.RemoveSite(domain);
            _note = null;
        }
    }

    private void AddOther_Click(object sender, RoutedEventArgs e)
    {
        if (OtherCategoryBox.SelectedItem is not ComboBoxItem categoryItem || categoryItem.Tag is not AppCategory category)
        {
            return;
        }

        var text = OtherTextBox.Text;
        var site = OtherKindBox.SelectedIndex == 1;
        Run(() =>
        {
            string? error;
            var added = site
                ? _controller.TryAddSite(text, category, out error)
                : _controller.TryAddApp(text, category, out error);
            return added ? null : error;
        });
        if (string.IsNullOrWhiteSpace(_note))
        {
            OtherTextBox.Clear();
        }
    }

    private void RemoveOther_Click(object sender, RoutedEventArgs e)
    {
        if (OtherList.SelectedItem is not ListBoxItem item || item.Tag is not string tag)
        {
            return;
        }

        if (tag.StartsWith("site:", StringComparison.Ordinal))
        {
            _controller.RemoveSite(tag["site:".Length..]);
        }
        else
        {
            _controller.RemoveApp(tag);
        }

        _note = null;
    }

    private void InstallBlocking_Click(object sender, RoutedEventArgs e)
    {
        _note = "Approve the Windows question to turn on app blocking.";
        Refresh();
        _controller.BeginInstallBlocking();
    }

    private void AddExtraSite_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _controller.TryAddSite(ExtraSiteBox.Text, AppCategory.Blocked, out var error) ? null : error);
        if (string.IsNullOrWhiteSpace(_note))
        {
            ExtraSiteBox.Clear();
        }
    }

    private void RemoveExtraSite_Click(object sender, RoutedEventArgs e)
    {
        if (ExtraBlockList.SelectedItem is ListBoxItem item && item.Tag is string domain)
        {
            _controller.RemoveSite(domain);
            _note = null;
        }
    }

    private void RebuildUnlocks()
    {
        UnlockPanel.Children.Clear();
        var unlocks = _controller.Unlocks;
        UnlockEmpty.Visibility = unlocks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var unlock in unlocks)
        {
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var cancel = new Button
            {
                Content = unlock.Ready ? "Lock again" : "Cancel",
                Padding = new Thickness(12, 4, 12, 4),
                Tag = unlock.Id,
            };
            cancel.Click += CancelUnlock_Click;
            DockPanel.SetDock(cancel, Dock.Right);
            row.Children.Add(cancel);
            var text = unlock.Summary + " — " + FocusApp.Core.Unlock.Loosening.FormatRemaining(unlock.RemainingSeconds);
            if (unlock.NeedsTimeCheck)
            {
                text += ". Focus is still checking the time on the internet.";
            }

            row.Children.Add(new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
            });
            UnlockPanel.Children.Add(row);
        }
    }

    private void CancelUnlock_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
        {
            _controller.CancelUnlock(id);
        }
    }

    private void GrayscaleOff_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmWait("Turn grayscale off"))
        {
            return;
        }

        _controller.RequestGrayscaleOff();
        _note = "Grayscale stays on. It turns off in 24 hours unless you cancel.";
        Refresh();
    }

    private void BlockingOff_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmWait("Turn app blocking off"))
        {
            return;
        }

        _controller.RequestBlockingOff();
        _note = "App blocking stays on. It turns off in 24 hours unless you cancel.";
        Refresh();
    }

    private void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmWait("Uninstall Focus"))
        {
            return;
        }

        _controller.RequestUninstall();
        _note = "Uninstall stays locked. It unlocks in 24 hours unless you cancel. You then have about an hour to remove Focus.";
        Refresh();
    }

    private static bool ConfirmWait(string action)
    {
        var answer = MessageBox.Show(
            action + " waits 24 hours. Focus stays as it is until then. You can cancel the wait in this window. The 24 hours count while Focus is running, including while the laptop is asleep. Shutting the PC down pauses the wait. Changing the clock does not make it finish sooner.",
            "Focus",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Information);
        return answer == MessageBoxResult.OK;
    }

    private void FamilyDns_Changed(object sender, RoutedEventArgs e)
    {
        if (_refreshing)
        {
            return;
        }

        var turningOff = FamilyDnsBox.IsChecked != true;
        _controller.SetFamilyDns(!turningOff);
        if (turningOff)
        {
            _note = "Cloudflare for Families stays on. Turning it off waits 24 hours unless you cancel.";
            Refresh();
        }
    }

    private void PickRunning_Click(object sender, RoutedEventArgs e)
    {
        var choice = ProgramChoice.PickRunning(this);
        if (choice is null)
        {
            return;
        }

        Run(() => _controller.TryAddProgram(choice.Value.Path, choice.Value.Category, out var error) ? null : error);
    }

    private void BrowseExe_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Programs (*.exe)|*.exe",
            Title = "Choose a program",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var category = ProgramChoice.PickCategory(this, Path.GetFileName(dialog.FileName));
        if (category is null)
        {
            return;
        }

        Run(() => _controller.TryAddProgram(dialog.FileName, category.Value, out var error) ? null : error);
    }

    private void RemoveBlocked_Click(object sender, RoutedEventArgs e)
    {
        if (BlockList.SelectedItem is ListBoxItem item && item.Tag is string key)
        {
            _controller.RemoveApp(key);
            _note = null;
        }
    }

    private void Chord_Click(object sender, RoutedEventArgs e)
    {
        _note = "Hold the two keys you want, such as Right Ctrl and Right Shift.";
        _controller.BeginChordRecording();
    }

    private void StartBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_refreshing)
        {
            return;
        }

        _controller.SetStartWithWindows(StartWithWindowsBox.IsChecked == true);
    }

    private void BackendBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing || BackendBox.SelectedItem is not ComboBoxItem item || item.Tag is not GrayscaleBackendKind kind)
        {
            return;
        }

        _controller.SetBackend(kind);
    }

    private async void Compare_Click(object sender, RoutedEventArgs e)
    {
        CompareButton.IsEnabled = false;
        CompareResultText.Text = "Measuring… the screen will flicker.";
        await Task.Delay(80);
        try
        {
            _controller.Compare();
        }
        finally
        {
            CompareButton.IsEnabled = true;
            Refresh();
        }
    }

    private void Run(Func<string?> action)
    {
        _note = action();
        Refresh();
    }

    private void SelectBackend(GrayscaleBackendKind kind)
    {
        foreach (ComboBoxItem item in BackendBox.Items)
        {
            if (item.Tag is GrayscaleBackendKind value && value == kind)
            {
                BackendBox.SelectedItem = item;
                return;
            }
        }
    }

    private IEnumerable<(string Label, string Key)> OtherRules()
    {
        foreach (var rule in _controller.Policy.Apps.Where(rule => rule.Category == AppCategory.Grayscale))
        {
            yield return ($"{CategoryWord(rule.Category)} app · {Label(rule)}", rule.Key);
        }

        foreach (var rule in _controller.Policy.Sites.Where(rule => rule.Category != AppCategory.FullColor))
        {
            yield return ($"{CategoryWord(rule.Category)} site · {rule.Domain}", "site:" + rule.Domain);
        }
    }

    private static void Fill(ListBox list, IEnumerable<(string Label, string Key)> items)
    {
        var selected = (list.SelectedItem as ListBoxItem)?.Tag as string;
        list.Items.Clear();
        foreach (var (label, key) in items)
        {
            var row = new ListBoxItem { Content = label, Tag = key };
            list.Items.Add(row);
            if (key == selected)
            {
                list.SelectedItem = row;
            }
        }
    }

    private static string ChromeLine(FocusApp.Core.State.SessionState state)
    {
        if (!Browsers.IsChrome(state.ProcessName) && !Browsers.IsChrome(state.ProcessPath))
        {
            return "Chrome is not in front. Only Chrome sites can be approved for colour.";
        }

        if (state.UrlReadable && !string.IsNullOrWhiteSpace(state.Host))
        {
            return "Chrome site right now: " + state.Host;
        }

        return "Chrome is in front, but Focus could not read a website address. Staying gray until it can.";
    }

    private static string FormatComparison(IReadOnlyList<LatencySample> samples)
    {
        var lines = new List<string>();
        foreach (var group in samples.GroupBy(sample => sample.Backend))
        {
            var gray = group.First(sample => sample.Grayscale);
            var colour = group.First(sample => !sample.Grayscale);
            lines.Add(BackendLabel(group.Key) + ": gray " + LatencyLog.Format(gray.Elapsed) + ", colour " + LatencyLog.Format(colour.Elapsed)
                + (gray.Success && colour.Success ? "" : " (one of these failed)"));
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string BackendLabel(GrayscaleBackendKind kind) => kind switch
    {
        GrayscaleBackendKind.ColorFilters => "Color Filters",
        _ => "Magnification",
    };

    private static string Label(AppRule rule)
    {
        if (!string.IsNullOrWhiteSpace(rule.DisplayName))
        {
            return rule.DisplayName;
        }

        return rule.Key.StartsWith("exe:", StringComparison.OrdinalIgnoreCase) ? rule.Key[4..] : rule.Key;
    }

    private static string CategoryWord(AppCategory category) => category switch
    {
        AppCategory.Blocked => "Blocked",
        AppCategory.FullColor => "Colour",
        _ => "Gray",
    };
}
