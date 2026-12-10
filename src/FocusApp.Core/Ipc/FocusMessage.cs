using FocusApp.Core.Policy;
using FocusApp.Core.Unlock;

namespace FocusApp.Core.Ipc;

public static class FocusPipe
{
    public const string Name = "Focus";
}

public sealed class FocusMessage
{
    public string Type { get; set; } = "";

    public PolicyDocument? Policy { get; set; }

    public string? DisplayName { get; set; }

    public string? Reason { get; set; }

    /// <summary>A site the window asked the filter to block. It is not written to the log.</summary>
    public string? Domain { get; set; }

    public List<RunningAppInfo>? Running { get; set; }

    public List<UnlockStatus>? Unlocks { get; set; }

    public string? UnlockId { get; set; }

    public bool UninstallAllowed { get; set; }
}

public sealed class RunningAppInfo
{
    public string Name { get; set; } = "";

    public string Path { get; set; } = "";
}
