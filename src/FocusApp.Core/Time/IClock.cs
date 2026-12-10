namespace FocusApp.Core.Time;

/// <summary>
/// Wall clock used by the agent. Later stages can replace this with a
/// tamper-checked clock without changing the state machine, which already
/// takes an explicit timestamp on every call.
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
