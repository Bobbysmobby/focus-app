using System.Text;

namespace FocusApp.Agent.Native;

/// <summary>
/// The title is scored in memory and then dropped. It is not logged.
/// </summary>
internal static class WindowTitle
{
    public static string? Read(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return null;
        }

        var buffer = new StringBuilder(300);
        if (NativeMethods.GetWindowText(hwnd, buffer, buffer.Capacity) <= 0)
        {
            return null;
        }

        var text = buffer.ToString().Trim();
        return text.Length > 240 ? text[..240] : text;
    }
}
