// The "Recent events" ring of the Simulation debug statistics screen and the long-task counter. From src/ui/eventLog.ts.
// Events never carry a coordinate, a place name or an identifier. The observer that fills LongTasks is in wwwroot/js/app.js.
namespace Fs.App;

public enum EventKind { Run, Tier, Slow, App, Rewind, Restore, LongSteps, History }

/// <summary>Wall clock (ms since the epoch) and the run clock (simulated seconds; null when none applies).</summary>
public sealed record LogEvent(double WallMs, double? RunS, EventKind Kind, string Text);

public sealed class EventLog
{
    private readonly List<LogEvent> _ring = [];
    private readonly Func<double> _now;

    public EventLog(int capacity = 40, Func<double>? now = null)
    {
        Capacity = capacity;
        _now = now ?? (() => TimeProvider.System.GetUtcNow().ToUnixTimeMilliseconds());
    }

    public int Capacity { get; }

    /// <summary>Wall clock (ms since the epoch) when the current run began; null before the first run.</summary>
    public double? RunStartMs { get; set; }

    public void Add(EventKind kind, string text, double? runS = null, double? wallMs = null)
    {
        _ring.Add(new LogEvent(wallMs ?? _now(), runS, kind, text));
        if (_ring.Count > Capacity) _ring.RemoveAt(0);
    }

    /// <summary>The log's own wall clock (ms since the epoch).</summary>
    public double Now() => _now();

    /// <summary>The events, oldest first.</summary>
    public IReadOnlyList<LogEvent> List() => _ring;

    /// <summary>A new run: forget the last one's events.</summary>
    public void Begin()
    {
        _ring.Clear();
        RunStartMs = _now();
    }
}

/// <summary>The long tasks of the last minute. Supported false means "not available", not "none".</summary>
public sealed class LongTasks
{
    private readonly double[] _at = new double[128];
    private readonly double[] _ms = new double[128];
    private int _n;
    private int _head;

    public bool Supported { get; set; }

    public void Add(double startMs, double durationMs)
    {
        _at[_head] = startMs;
        _ms[_head] = durationMs;
        _head = (_head + 1) % _at.Length;
        if (_n < _at.Length) _n++;
    }

    /// <summary>The tasks that started in the windowMs before nowMs (the ring holds the last 128).</summary>
    public (int Count, double TotalMs, double MaxMs) Recent(double nowMs, double windowMs = 60_000)
    {
        var count = 0;
        double total = 0, max = 0;
        for (var i = 0; i < _n; i++)
        {
            if (nowMs - _at[i] > windowMs) continue;
            count++;
            total += _ms[i];
            max = Math.Max(max, _ms[i]);
        }

        return (count, total, max);
    }
}
