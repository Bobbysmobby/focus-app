namespace FocusApp.Core.Config;

public static class FocusPaths
{
    public static string PolicyFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Focus",
        "policy.json");

    public static string LogDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Focus",
        "logs");
}
