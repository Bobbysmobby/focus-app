namespace FocusApp.Core.Policy;

/// <summary>
/// The app is still closed every time. This only decides whether to show another notification.
/// </summary>
public sealed class NotificationGate
{
    private readonly TimeSpan _quietPeriod;
    private readonly Dictionary<string, DateTimeOffset> _last = new(StringComparer.OrdinalIgnoreCase);

    public NotificationGate(TimeSpan? quietPeriod = null)
    {
        _quietPeriod = quietPeriod ?? TimeSpan.FromSeconds(30);
    }

    public bool ShouldNotify(string key, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            key = "app";
        }

        if (_last.TryGetValue(key, out var last) && now - last < _quietPeriod)
        {
            return false;
        }

        _last[key] = now;
        return true;
    }
}
