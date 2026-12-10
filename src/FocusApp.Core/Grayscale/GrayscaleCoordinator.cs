using FocusApp.Core.Policy;

namespace FocusApp.Core.Grayscale;

/// <summary>
/// Picks one grayscale backend and avoids flipping the screen when the desired colour has not changed.
/// Switching backends while gray turns the new method on before the old one off, so the screen does not flash into colour.
/// </summary>
public sealed class GrayscaleCoordinator
{
    private readonly Dictionary<GrayscaleBackendKind, IGrayscaleSwitch> _switches;
    private IGrayscaleSwitch _active;
    private bool? _appliedGrayscale;

    public GrayscaleCoordinator(
        IGrayscaleSwitch magnification,
        IGrayscaleSwitch colorFilters,
        GrayscaleBackendKind initial)
    {
        _switches = new Dictionary<GrayscaleBackendKind, IGrayscaleSwitch>
        {
            [GrayscaleBackendKind.Magnification] = magnification,
            [GrayscaleBackendKind.ColorFilters] = colorFilters,
        };
        if (magnification.Kind != GrayscaleBackendKind.Magnification
            || colorFilters.Kind != GrayscaleBackendKind.ColorFilters)
        {
            throw new ArgumentException("Each switch must report its own backend.");
        }

        _active = _switches[initial];
        Latency = new LatencyLog();
    }

    public GrayscaleBackendKind ActiveKind => _active.Kind;

    public LatencyLog Latency { get; }

    public string? LastError { get; private set; }

    public bool? AppliedGrayscale => _appliedGrayscale;

    public GrayscaleApplyResult Apply(DesiredColor color, bool force = false)
    {
        var grayscale = color == DesiredColor.Grayscale;
        if (!force && _appliedGrayscale == grayscale)
        {
            return GrayscaleApplyResult.NotNeeded;
        }

        return Record(_active, grayscale, updateApplied: true);
    }

    public void Use(GrayscaleBackendKind kind, DesiredColor current)
    {
        if (kind == _active.Kind)
        {
            Apply(current);
            return;
        }

        var next = _switches[kind];
        var previous = _active;
        var grayscale = current == DesiredColor.Grayscale;
        if (grayscale)
        {
            var on = Record(next, grayscale: true, updateApplied: false);
            Record(previous, grayscale: false, updateApplied: false);
            _active = next;
            _appliedGrayscale = on.Success ? true : null;
            return;
        }

        Record(previous, grayscale: false, updateApplied: false);
        var off = Record(next, grayscale: false, updateApplied: false);
        _active = next;
        _appliedGrayscale = off.Success ? false : null;
    }

    public IReadOnlyList<LatencySample> MeasureBoth(DesiredColor restoreTo)
    {
        var samples = new List<LatencySample>(4);
        var original = _active.Kind;
        try
        {
            foreach (var kind in new[] { GrayscaleBackendKind.Magnification, GrayscaleBackendKind.ColorFilters })
            {
                var other = kind == GrayscaleBackendKind.Magnification
                    ? GrayscaleBackendKind.ColorFilters
                    : GrayscaleBackendKind.Magnification;
                _switches[other].Apply(false);
                _active = _switches[kind];
                samples.Add(Time(kind, grayscale: true));
                samples.Add(Time(kind, grayscale: false));
            }
        }
        finally
        {
            _active = _switches[original];
            _appliedGrayscale = null;
            Engage(restoreTo);
        }

        return samples;
    }

    private void Engage(DesiredColor color)
    {
        var grayscale = color == DesiredColor.Grayscale;
        var otherKind = _active.Kind == GrayscaleBackendKind.Magnification
            ? GrayscaleBackendKind.ColorFilters
            : GrayscaleBackendKind.Magnification;
        var other = _switches[otherKind];
        if (grayscale)
        {
            var on = Record(_active, grayscale: true, updateApplied: false);
            other.Apply(false);
            _appliedGrayscale = on.Success ? true : null;
            return;
        }

        var off = Record(_active, grayscale: false, updateApplied: false);
        other.Apply(false);
        _appliedGrayscale = off.Success ? false : null;
    }

    private LatencySample Time(GrayscaleBackendKind kind, bool grayscale)
    {
        var result = Record(_switches[kind], grayscale, updateApplied: false);
        return new LatencySample(kind, grayscale, result.Elapsed, result.Success, DateTimeOffset.UtcNow);
    }

    private GrayscaleApplyResult Record(IGrayscaleSwitch switcher, bool grayscale, bool updateApplied)
    {
        var result = switcher.Apply(grayscale);
        Latency.Add(new LatencySample(switcher.Kind, grayscale, result.Elapsed, result.Success, DateTimeOffset.UtcNow));
        if (!result.Success)
        {
            LastError = result.Error ?? "The colour change failed.";
            if (updateApplied)
            {
                _appliedGrayscale = null;
            }

            return result;
        }

        if (updateApplied)
        {
            _appliedGrayscale = grayscale;
            LastError = null;
        }

        return result;
    }
}
