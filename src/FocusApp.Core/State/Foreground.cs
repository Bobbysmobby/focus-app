namespace FocusApp.Core.State;

public sealed record ForegroundSnapshot
{
    public string ProcessName { get; init; } = "";

    public string? ProcessPath { get; init; }

    public string? Aumid { get; init; }

    public string? WindowClass { get; init; }

    public bool IsOwnProcess { get; init; }
}

public static class WindowFilter
{
    private static readonly HashSet<string> TransientProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "StartMenuExperienceHost",
        "SearchHost",
        "SearchApp",
        "ShellExperienceHost",
        "TextInputHost",
        "LockApp",
        "ApplicationFrameHost",
        "Widgets",
        "WidgetService",
        "ScreenClippingHost",
        "GameBar",
        "GameBarFTServer",
        "ShellHost",
    };

    private static readonly HashSet<string> TransientClasses = new(StringComparer.Ordinal)
    {
        "ForegroundStaging",
        "MultitaskingViewFrame",
        "XamlExplorerHostIslandWindow",
        "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "DV2ControlHost",
        "SysShadow",
        "TaskListThumbnailWnd",
        "#32768",
        "tooltips_class32",
        "ComboLBox",
        "DropDown",
    };

    public static bool IsTransient(ForegroundSnapshot snapshot)
    {
        if (snapshot.IsOwnProcess)
        {
            return true;
        }

        if (TransientProcesses.Contains(snapshot.ProcessName))
        {
            return true;
        }

        return snapshot.WindowClass is { Length: > 0 } cls && TransientClasses.Contains(cls);
    }
}
