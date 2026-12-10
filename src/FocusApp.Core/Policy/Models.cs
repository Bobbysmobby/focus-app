namespace FocusApp.Core.Policy;

public enum DesiredColor
{
    FullColor,
    Grayscale,
}

public enum AppCategory
{
    FullColor,
    Grayscale,
    Blocked,
}

public enum GrayscaleBackendKind
{
    Magnification,
    ColorFilters,
}

public enum DecisionReason
{
    FailSafeInitial,
    RevealActive,
    OneHourColourActive,
    BlockedApp,
    BrowserSiteFullColor,
    BrowserSiteGrayscale,
    BrowserSiteBlocked,
    BrowserUrlUnreadable,
    BrowserNoMatchingSite,
    BrowserNotChrome,
    AppFullColor,
    AppExplicitGrayscale,
    DefaultGrayscale,
}

public enum AppMatchKind
{
    Exe,
    Path,
    Folder,
    Aumid,
}

public readonly record struct AppMatch(AppMatchKind Kind, string Value);

public sealed class AppRule
{
    public string Key { get; set; } = "";

    public AppCategory Category { get; set; }

    public string? DisplayName { get; set; }

    public string? OriginalFileName { get; set; }

    public string? Publisher { get; set; }

    public string? Sha256 { get; set; }

    public string? ProductName { get; set; }
}

public sealed class SiteRule
{
    public string Domain { get; set; } = "";

    public AppCategory Category { get; set; }
}

public sealed class ChordKeys
{
    public const int LeftShift = 0xA0;
    public const int RightShift = 0xA1;
    public const int LeftCtrl = 0xA2;
    public const int RightCtrl = 0xA3;
    public const int LeftAlt = 0xA4;
    public const int RightAlt = 0xA5;
    public const int LeftWin = 0x5B;
    public const int RightWin = 0x5C;

    public int PrimaryVirtualKey { get; set; } = RightCtrl;

    public int SecondaryVirtualKey { get; set; } = RightShift;

    public bool IsValid =>
        IsModifier(PrimaryVirtualKey)
        && IsModifier(SecondaryVirtualKey)
        && PrimaryVirtualKey != SecondaryVirtualKey;

    public string Describe() => $"{Name(PrimaryVirtualKey)} + {Name(SecondaryVirtualKey)}";

    public static bool IsModifier(int virtualKey) => virtualKey is
        LeftShift or RightShift or LeftCtrl or RightCtrl or LeftAlt or RightAlt or LeftWin or RightWin;

    public static string Name(int virtualKey) => virtualKey switch
    {
        LeftShift => "Left Shift",
        RightShift => "Right Shift",
        LeftCtrl => "Left Ctrl",
        RightCtrl => "Right Ctrl",
        LeftAlt => "Left Alt",
        RightAlt => "Right Alt",
        LeftWin => "Left Windows",
        RightWin => "Right Windows",
        _ => "Key " + virtualKey.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    public static ChordKeys Default { get; } = new();
}
