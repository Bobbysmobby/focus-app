using FocusApp.Core.Policy;

namespace FocusApp.Core.Grayscale;

public readonly record struct GrayscaleApplyResult(bool Success, TimeSpan Elapsed, string? Error)
{
    public static GrayscaleApplyResult NotNeeded { get; } = new(true, TimeSpan.Zero, null);
}

public interface IGrayscaleSwitch
{
    GrayscaleBackendKind Kind { get; }

    GrayscaleApplyResult Apply(bool grayscale);

    bool TryReadIsGrayscale(out bool grayscale);
}

public readonly record struct LatencySample(
    GrayscaleBackendKind Backend,
    bool Grayscale,
    TimeSpan Elapsed,
    bool Success,
    DateTimeOffset At);

public readonly record struct LatencySummary(int Successes, TimeSpan? LastSuccess, TimeSpan? MedianSuccess);

public sealed class LatencyLog
{
    private readonly int _capacity;
    private readonly List<LatencySample> _samples = [];

    public LatencyLog(int capacity = 30)
    {
        if (capacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        _capacity = capacity;
    }

    public IReadOnlyList<LatencySample> Recent => _samples;

    public void Add(LatencySample sample)
    {
        _samples.Add(sample);
        if (_samples.Count > _capacity)
        {
            _samples.RemoveRange(0, _samples.Count - _capacity);
        }
    }

    public LatencySummary Summarize(GrayscaleBackendKind kind)
    {
        var successes = _samples.Where(sample => sample.Backend == kind && sample.Success).Select(sample => sample.Elapsed).ToList();
        if (successes.Count == 0)
        {
            return new LatencySummary(0, null, null);
        }

        var ordered = successes.OrderBy(elapsed => elapsed).ToList();
        var middle = ordered.Count / 2;
        var median = ordered.Count % 2 == 1
            ? ordered[middle]
            : TimeSpan.FromTicks((ordered[middle - 1].Ticks + ordered[middle].Ticks) / 2);
        return new LatencySummary(successes.Count, successes[^1], median);
    }

    public static string Format(TimeSpan elapsed)
    {
        var milliseconds = elapsed.TotalMilliseconds;
        if (milliseconds < 1)
        {
            return "<1 ms";
        }

        return Math.Round(milliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture) + " ms";
    }
}
