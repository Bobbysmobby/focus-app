using FocusApp.Core.Policy;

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

    public List<RunningAppInfo>? Running { get; set; }
}

public sealed class RunningAppInfo
{
    public string Name { get; set; } = "";

    public string Path { get; set; } = "";
}
