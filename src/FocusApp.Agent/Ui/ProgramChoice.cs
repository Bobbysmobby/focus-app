using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using FocusApp.Agent.Native;
using FocusApp.Core.Policy;

namespace FocusApp.Agent.Ui;

internal static class ProgramChoice
{
    public static (string Path, AppCategory Category)? PickRunning(Window owner)
    {
        var apps = ListRunning();
        if (apps.Count == 0)
        {
            System.Windows.MessageBox.Show(owner, "Focus cannot see any programs to choose from.", "Focus");
            return null;
        }

        return Choose(owner, "Choose a running program", apps.Select(app => (app.Name + "   " + app.Path, app.Path)));
    }

    public static AppCategory? PickCategory(Window owner, string name)
    {
        var choice = Choose(owner, name, [(name, name)]);
        return choice?.Category;
    }

    public static IReadOnlyList<(string Name, string Path)> ListRunning()
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                var path = QueryPath(process.Id);
                if (string.IsNullOrWhiteSpace(path))
                {
                    continue;
                }

                found.TryAdd(path, Path.GetFileName(path));
            }
            catch
            {
                // Some programs cannot be looked at. Skip them.
            }
            finally
            {
                process.Dispose();
            }
        }

        return found
            .Select(pair => (pair.Value, pair.Key))
            .OrderBy(item => item.Value, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static (string Path, AppCategory Category)? Choose(Window owner, string title, IEnumerable<(string Label, string Path)> items)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 560,
            Height = 480,
            MinWidth = 420,
            MinHeight = 320,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(246, 244, 240)),
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            FontSize = 14,
        };
        var list = new ListBox { Margin = new Thickness(16, 16, 16, 8) };
        foreach (var item in items)
        {
            list.Items.Add(new ListBoxItem { Content = item.Label, Tag = item.Path });
        }

        if (list.Items.Count > 0)
        {
            list.SelectedIndex = 0;
        }

        (string Path, AppCategory Category)? chosen = null;
        var buttons = new WrapPanel { Margin = new Thickness(16, 0, 16, 16) };
        buttons.Children.Add(MakeButton("Full colour", AppCategory.FullColor));
        buttons.Children.Add(MakeButton("Gray", AppCategory.Grayscale));
        buttons.Children.Add(MakeButton("Blocked", AppCategory.Blocked));
        var panel = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(list);
        dialog.Content = panel;

        Button MakeButton(string caption, AppCategory category)
        {
            var button = new Button { Content = caption, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(12, 6, 12, 6) };
            button.Click += (_, _) =>
            {
                if (list.SelectedItem is ListBoxItem selected && selected.Tag is string path)
                {
                    chosen = (path, category);
                    dialog.DialogResult = true;
                }
            };
            return button;
        }

        return dialog.ShowDialog() == true ? chosen : null;
    }

    private static string? QueryPath(int processId)
    {
        var handle = NativeMethods.OpenProcess(0x1000, false, (uint)processId);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var buffer = new StringBuilder(1024);
            var size = (uint)buffer.Capacity;
            return NativeMethods.QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : null;
        }
        finally
        {
            _ = NativeMethods.CloseHandle(handle);
        }
    }
}
