namespace FocusApp.Core.Policy;

/// <summary>
/// What the blocker knows about a process. The text form is only the file name,
/// so a log of this object does not record a full path.
/// </summary>
public sealed record AppFingerprint
{
    public string? ImagePath { get; init; }

    public string? FileName { get; init; }

    public string? OriginalFileName { get; init; }

    public string? ProductName { get; init; }

    public string? Publisher { get; init; }

    public string? Sha256 { get; init; }

    public string? Aumid { get; init; }

    public string? PackageFamilyName { get; init; }

    public override string ToString() =>
        Browsers.Exe(FileName) ?? Browsers.Exe(ImagePath) ?? "app";
}
