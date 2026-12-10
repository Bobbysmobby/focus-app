namespace FocusApp.Core.Policy;

public static class ReasonText
{
    public static string Describe(DecisionReason reason) => reason switch
    {
        DecisionReason.FailSafeInitial =>
            "Starting up. The screen stays gray until Focus knows which app is in front.",
        DecisionReason.RevealActive =>
            "Colour reveal is running. It ends on its own.",
        DecisionReason.OneHourColourActive =>
            "The one-hour colour break is on. That break is not in this version yet.",
        DecisionReason.BlockedApp =>
            "This app is on the blocked list. Closing apps comes in a later version, so for now the screen stays gray.",
        DecisionReason.BrowserSiteFullColor =>
            "This Chrome site is on the colour list.",
        DecisionReason.BrowserSiteGrayscale =>
            "This Chrome site is set to gray.",
        DecisionReason.BrowserSiteBlocked =>
            "This Chrome site is on the block list. Website blocking comes in a later version, so for now the screen stays gray.",
        DecisionReason.BrowserUrlUnreadable =>
            "Focus could not read a website address from Chrome, so the screen stays gray.",
        DecisionReason.BrowserNoMatchingSite =>
            "This Chrome site is not on the colour list, so the screen stays gray.",
        DecisionReason.BrowserNotChrome =>
            "Only Chrome can show approved sites in colour. This browser stays gray.",
        DecisionReason.AppFullColor =>
            "This app is on the colour list.",
        DecisionReason.AppExplicitGrayscale =>
            "This app is set to gray.",
        DecisionReason.DefaultGrayscale =>
            "This app is not on the colour list, so the screen stays gray.",
        _ => "Focus is choosing the colour.",
    };
}
