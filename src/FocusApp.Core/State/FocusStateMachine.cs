using FocusApp.Core.Policy;

namespace FocusApp.Core.State;

public enum ChromeLocationKind
{
    KnownHost,
    Unreadable,
    Editing,
}

public readonly record struct ChromeLocation(ChromeLocationKind Kind, string? Host)
{
    public static ChromeLocation Known(string host) => new(ChromeLocationKind.KnownHost, host);

    public static ChromeLocation Unreadable() => new(ChromeLocationKind.Unreadable, null);

    public static ChromeLocation Editing() => new(ChromeLocationKind.Editing, null);
}

/// <summary>
/// In-memory view of what Focus is doing. <see cref="Host"/> is for the window only.
/// <see cref="ToString"/> deliberately leaves it out so a log of this object cannot record browsing.
/// </summary>
public sealed record SessionState
{
    public DesiredColor Color { get; init; } = DesiredColor.Grayscale;

    public DecisionReason Reason { get; init; } = DecisionReason.FailSafeInitial;

    public string? ProcessName { get; init; }

    public string? ProcessPath { get; init; }

    public string? Aumid { get; init; }

    public bool UrlReadable { get; init; }

    public string? Host { get; init; }

    public DateTimeOffset? RevealEndsAt { get; init; }

    public bool BlockRequested { get; init; }

    public bool SiteBlockRequested { get; init; }

    public AppCategory? MatchedAppCategory { get; init; }

    public bool RevealActive => RevealEndsAt is not null;

    public static SessionState Initial() => new();

    public override string ToString() =>
        $"Color={Color}; Reason={Reason}; Process={ProcessName ?? ""}; Reveal={(RevealEndsAt is null ? "off" : "on")}";
}

public readonly record struct Step(bool StateChanged, bool ColorChanged, SessionState State)
{
    public static Step Unchanged(SessionState state) => new(false, false, state);
}

public sealed class FocusStateMachine
{
    private readonly PolicyEngine _engine;
    private SessionState _state;

    public FocusStateMachine(PolicyEngine engine, TimeSpan revealDuration)
    {
        if (revealDuration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(revealDuration));
        }

        _engine = engine;
        RevealDuration = revealDuration;
        _state = SessionState.Initial();
    }

    public TimeSpan RevealDuration { get; }

    public SessionState State => _state;

    /// <summary>Seam for the later one-hour colour break. The stage 1 agent leaves this false.</summary>
    public bool OneHourColourActive { get; set; }

    public Step OnForeground(ForegroundSnapshot snapshot, PolicyDocument policy, DateTimeOffset now)
    {
        if (WindowFilter.IsTransient(snapshot))
        {
            return Step.Unchanged(_state);
        }

        var keepChrome = IsChrome(snapshot) && IsChromeState(_state) && SameProcess(snapshot, _state);
        var draft = _state with
        {
            ProcessName = snapshot.ProcessName,
            ProcessPath = snapshot.ProcessPath,
            Aumid = snapshot.Aumid,
            UrlReadable = keepChrome && _state.UrlReadable,
            Host = keepChrome ? _state.Host : null,
        };
        return Commit(draft, policy, now);
    }

    public Step OnChromeLocation(ChromeLocation location, PolicyDocument policy, DateTimeOffset now)
    {
        if (!IsChromeState(_state) || location.Kind == ChromeLocationKind.Editing)
        {
            return Step.Unchanged(_state);
        }

        var draft = _state with
        {
            UrlReadable = location.Kind == ChromeLocationKind.KnownHost,
            Host = location.Kind == ChromeLocationKind.KnownHost ? location.Host : null,
        };
        return Commit(draft, policy, now);
    }

    public Step OnRevealChord(PolicyDocument policy, DateTimeOffset now)
    {
        if (_state.RevealEndsAt is { } ends && now < ends)
        {
            return Step.Unchanged(_state);
        }

        var draft = _state with { RevealEndsAt = now + RevealDuration };
        return Commit(draft, policy, now);
    }

    public Step OnTime(PolicyDocument policy, DateTimeOffset now)
    {
        if (_state.RevealEndsAt is not { } ends || now < ends)
        {
            return Step.Unchanged(_state);
        }

        return Commit(_state with { RevealEndsAt = null }, policy, now);
    }

    public Step OnPolicyChanged(PolicyDocument policy, DateTimeOffset now) => Commit(_state, policy, now);

    private Step Commit(SessionState draft, PolicyDocument policy, DateTimeOffset now)
    {
        var reveal = draft.RevealEndsAt is { } ends && now < ends;
        var decision = _engine.Evaluate(policy, new EvaluationInput
        {
            ProcessName = draft.ProcessName,
            ProcessPath = draft.ProcessPath,
            Aumid = draft.Aumid,
            UrlReadable = draft.UrlReadable,
            Host = draft.Host,
            RevealActive = reveal,
            OneHourColourActive = OneHourColourActive,
        });

        var next = draft with
        {
            Color = decision.Color,
            Reason = decision.Reason,
            BlockRequested = decision.BlockRequested,
            SiteBlockRequested = decision.SiteBlockRequested,
            MatchedAppCategory = decision.MatchedAppCategory,
            RevealEndsAt = reveal ? draft.RevealEndsAt : null,
        };

        var changed = !SameView(next, _state);
        var colorChanged = next.Color != _state.Color;
        _state = next;
        return changed ? new Step(true, colorChanged, next) : Step.Unchanged(next);
    }

    private static bool IsChrome(ForegroundSnapshot snapshot) =>
        Browsers.IsChrome(snapshot.ProcessName) || Browsers.IsChrome(snapshot.ProcessPath);

    private static bool IsChromeState(SessionState state) =>
        Browsers.IsChrome(state.ProcessName) || Browsers.IsChrome(state.ProcessPath);

    private static bool SameProcess(ForegroundSnapshot snapshot, SessionState state)
    {
        if (!string.IsNullOrEmpty(snapshot.Aumid)
            && string.Equals(snapshot.Aumid, state.Aumid, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrEmpty(snapshot.ProcessPath)
            && string.Equals(snapshot.ProcessPath, state.ProcessPath, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var left = Browsers.Exe(snapshot.ProcessPath) ?? Browsers.Exe(snapshot.ProcessName);
        var right = Browsers.Exe(state.ProcessPath) ?? Browsers.Exe(state.ProcessName);
        return left is not null && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }

    private static bool SameView(SessionState left, SessionState right) =>
        left.Color == right.Color
        && left.Reason == right.Reason
        && left.ProcessName == right.ProcessName
        && left.ProcessPath == right.ProcessPath
        && left.Aumid == right.Aumid
        && left.Host == right.Host
        && left.UrlReadable == right.UrlReadable
        && left.RevealEndsAt == right.RevealEndsAt
        && left.BlockRequested == right.BlockRequested
        && left.SiteBlockRequested == right.SiteBlockRequested
        && left.MatchedAppCategory == right.MatchedAppCategory;
}
