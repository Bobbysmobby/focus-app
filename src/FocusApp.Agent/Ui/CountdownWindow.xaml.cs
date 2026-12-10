using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using FocusApp.Agent.Native;

namespace FocusApp.Agent.Ui;

public partial class CountdownWindow : Window
{
    public CountdownWindow()
    {
        InitializeComponent();
    }

    public void ShowSeconds(int seconds, IntPtr foreground)
    {
        NumberText.Text = Math.Max(1, seconds).ToString(CultureInfo.InvariantCulture);
        ShowActivated = false;
        if (!IsVisible)
        {
            Show();
        }

        Place(foreground);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GwlExStyle);
        style |= NativeMethods.WsExToolWindow
            | NativeMethods.WsExTransparent
            | NativeMethods.WsExLayered
            | NativeMethods.WsExNoActivate
            | NativeMethods.WsExTopmost;
        _ = NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GwlExStyle, style);
    }

    private void Place(IntPtr foreground)
    {
        var hwnd = foreground == IntPtr.Zero ? NativeMethods.GetForegroundWindow() : foreground;
        var screen = System.Windows.Forms.Screen.FromHandle(hwnd);
        var area = screen.WorkingArea;
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget is null)
        {
            return;
        }

        var corner = source.CompositionTarget.TransformFromDevice.Transform(new Point(area.Right, area.Bottom));
        Left = corner.X - Width - 24;
        Top = corner.Y - Height - 24;
    }
}
