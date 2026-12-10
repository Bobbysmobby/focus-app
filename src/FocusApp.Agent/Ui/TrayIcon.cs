using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using FocusApp.Agent.Native;

namespace FocusApp.Agent.Ui;

internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private Icon? _current;

    public TrayIcon(Action open, Action quit)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => open());
        menu.Items.Add("Quit and restore colour", null, (_, _) => quit());
        _icon = new NotifyIcon
        {
            Visible = true,
            Text = "Focus",
            ContextMenuStrip = menu,
        };
        _icon.DoubleClick += (_, _) => open();
        SetGrayscale(true);
    }

    public void SetGrayscale(bool grayscale)
    {
        var next = Paint(grayscale);
        var previous = _current;
        _current = next;
        _icon.Icon = next;
        _icon.Text = grayscale ? "Focus — gray" : "Focus — colour";
        previous?.Dispose();
    }

    public void Balloon()
    {
        _icon.ShowBalloonTip(4000, "Focus", "Focus is on. Click this icon to open the window.", ToolTipIcon.Info);
    }

    public void NotifyBlocked(string name)
    {
        var text = name + " was closed.";
        if (text.Length > 180)
        {
            text = text[..180];
        }

        _icon.ShowBalloonTip(4000, "Focus blocked an app", text, ToolTipIcon.Info);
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
