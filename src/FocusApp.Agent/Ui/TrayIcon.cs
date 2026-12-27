using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using FocusApp.Agent.Native;

namespace FocusApp.Agent.Ui;

internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private Icon? _current;

    public TrayIcon(Action open)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => open());
        menu.Items.Add("Locked", null, (_, _) => MessageBox.Show(
            "Changes that loosen Focus wait 24 hours. You can cancel the wait in the window.",
            "Focus",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information));
        _icon = new NotifyIcon
        {
            Visible = true,
            Text = "Focus",
            ContextMenuStrip = menu,
            Icon = LoadIcon(),
        };
        _current = _icon.Icon;
        _icon.DoubleClick += (_, _) => open();
    }

    public void SetGrayscale(bool grayscale)
    {
        _icon.Text = grayscale ? "Focus — gray" : "Focus — colour";
    }

    public void Balloon()
    {
        _icon.ShowBalloonTip(4000, "Focus", "Focus is on. Click this icon to open the window.", ToolTipIcon.Info);
    }

    public void NotifyUpdate(string text)
    {
        if (text.Length > 180)
        {
            text = text[..180];
        }

        _icon.ShowBalloonTip(6000, "Focus", text, ToolTipIcon.Info);
    }

    public void NotifyBlocked(string name)
    {
        if (name == "An inappropriate site")
        {
            _icon.ShowBalloonTip(4000, "Focus", "Focus blocked an inappropriate site.", ToolTipIcon.Info);
            return;
        }

        if (name == "Videos are blocked until 12:00pm")
        {
            _icon.ShowBalloonTip(4000, "Focus", "Videos are blocked until 12:00pm Singapore time.", ToolTipIcon.Info);
            return;
        }

        if (name == "Content filter paused")
        {
            _icon.ShowBalloonTip(4000, "Focus", "Focus could not filter sites, so browsing was left open.", ToolTipIcon.Warning);
            return;
        }

        if (name == "Family DNS is unreachable")
        {
            _icon.ShowBalloonTip(4000, "Focus", "Cloudflare for Families could not be reached. Lookups are using regular Cloudflare.", ToolTipIcon.Warning);
            return;
        }

        var text = name + " was closed.";
        if (text.Length > 180)
        {
            text = text[..180];
        }

        _icon.ShowBalloonTip(4000, "Focus blocked an app", text, ToolTipIcon.Info);
    }

    private static Icon LoadIcon()
    {
        try
        {
            var path = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(path))
            {
                var extracted = Icon.ExtractAssociatedIcon(path);
                if (extracted is not null)
                {
                    return extracted;
                }
            }
        }
        catch
        {
            // Fall back to a drawn icon if the program file has none yet.
        }

        return Paint(true);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _current?.Dispose();
    }

    private static Icon Paint(bool grayscale)
    {
        using var bitmap = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);
            using var fill = new SolidBrush(grayscale ? Color.FromArgb(235, 92, 92, 92) : Color.FromArgb(235, 18, 122, 78));
            graphics.FillEllipse(fill, 1, 1, 30, 30);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            return (Icon)icon.Clone();
        }
        finally
        {
            _ = NativeMethods.DestroyIcon(handle);
        }
    }
}
