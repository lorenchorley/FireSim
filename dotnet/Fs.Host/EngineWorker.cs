// One thread per session: its queue, the guards in front of the simulation and the hold. Port of desktop/engineWorker.ts and
// of the queue count of desktop/engine.ts.
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Fs.Host;

public sealed record EngineOptions
{
    /// <summary>A scenario estimated above this is refused. Null: no limit.</summary>
    public double? MaxSessionBytes { get; init; }
    /// <summary>The engine is busy above this many bytes of frames it has not taken, and no longer below half of it.</summary>
    public long MaxQueuedBytes { get; init; } = WorkerEngines.DefaultMaxQueuedBytes;
}

public static class WorkerEngines
{
    public const long DefaultMaxQueuedBytes = 128 * 1024 * 1024;
    /// <summary>What a waiting frame costs besides its bytes.</summary>
    public const long FrameOverheadBytes = 1024;

    public const string TooBigMessage = "This scenario is too big for the desktop's free memory.";
    public const string TooManyChangesMessage = "The desktop cannot keep more fires or changes for this run.";
    public const string TooManyEmbersMessage = "The desktop does not have the memory for that many embers.";

    public static EngineFactory Create(EngineCoreFactory core, EngineOptions? options = null) =>
        events => new WorkerEngineSession(events, core, options ?? new EngineOptions());
}

internal sealed class WorkerEngineSession : IEngineSession, IEngineCorePort
{
    private const int MaxInspectedOutput = 64 * 1024;

    private readonly IEngineEvents _events;
    private readonly EngineCoreFactory _factory;
    private readonly EngineOptions _options;
    private readonly object _mail = new();
    private readonly Queue<(byte[]? Frame, bool Hold)> _messages = new();
    private readonly object _count = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly HoldGate _gate;
    private readonly Intake _intake = new();
    private long _queued;
    private bool _busy;
    private int _wakes;
    private bool _initialised;
    private bool _dropped;
    private SessionSize? _size;

    public WorkerEngineSession(IEngineEvents events, EngineCoreFactory factory, EngineOptions options)
    {
        _events = events;
        _factory = factory;
        _options = options;
        _gate = new HoldGate(() => _wakes++);
        new Thread(Run) { IsBackground = true, Name = "firesim-session" }.Start();
    }

    public CancellationToken Stopping => _stop.Token;

    public void Receive(byte[] frame)
    {
        var cost = frame.Length + WorkerEngines.FrameOverheadBytes;
        lock (_count) Count(cost);
        Put((frame, false));
    }

    public void Hold(bool on) => Put((null, on));

    public Task TerminateAsync()
    {
        _stop.Cancel();
        lock (_mail) Monitor.PulseAll(_mail);
        return _ended.Task;
    }

    private void Put((byte[]?, bool) message)
    {
        lock (_mail)
        {
            _messages.Enqueue(message);
            Monitor.PulseAll(_mail);
        }
    }

    // Called with _count held, so that "busy" and "no longer busy" arrive in the order they happen.
    private void Count(long bytes)
    {
        _queued += bytes;
        var max = _options.MaxQueuedBytes;
        if (_busy ? _queued <= max / 2 : _queued > max) _events.Busy(_busy = !_busy);
    }

    private void Run()
    {
        IEngineCore? core = null;
        try
        {
            core = _factory(this);
            var batch = new List<(byte[]? Frame, bool Hold)>();
            while (true)
            {
                lock (_mail)
                {
                    while (_messages.Count == 0 && _wakes == 0 && !_stop.IsCancellationRequested) Monitor.Wait(_mail);
                    while (_messages.TryDequeue(out var m)) batch.Add(m);
                }
                if (_stop.IsCancellationRequested) return;
                for (var i = 0; i < batch.Count; i++)
                {
                    var m = batch[i];
                    batch[i] = default; // a scenario is 30 MiB on a fine grid: do not hold its frame while the simulation is made
                    if (m.Frame is null) _gate.Hold(m.Hold);
                    else Take(core, m.Frame);
                    if (_stop.IsCancellationRequested) return;
                }
                batch.Clear();
                if (_wakes > 0)
                {
                    _wakes--;
                    _gate.OnWake();
                }
            }
        }
        catch (Exception e)
        {
            if (!_stop.IsCancellationRequested) _events.Failed($"The simulation engine stopped: {FirstLine(e.Message)}");
        }
        finally
        {
            try
            {
                core?.Dispose();
            }
            catch (Exception e)
            {
                _events.Note($"the simulation did not end cleanly: {FirstLine(e.Message)}");
            }
            _events.Exited();
            _ended.TrySetResult();
            core = null;
            PictureMemory.Shared.SessionEnded();
        }
    }

    private void Take(IEngineCore core, byte[] bytes)
    {
        lock (_count) Count(-(bytes.Length + WorkerEngines.FrameOverheadBytes));
        using var frame = FrameCodec.Read(bytes, out var error);
        if (frame is null)
        {
            PostError($"The desktop could not read a message: {error}");
            return;
        }
        if (frame.Type is "ping" or "pong") return;
        if (frame.Type == "init")
        {
            var asked = SessionEstimate.SizeOfScenario(bytes.Length, frame.Root.TryGetProperty("scenario", out var s) ? s : null);
            var verdict = SessionEstimate.CheckSize(asked, _options.MaxSessionBytes);
            if (!verdict.Ok)
            {
                var expected = double.IsFinite(verdict.Estimate)
                    ? $"about {Mib(verdict.Estimate)} MiB expected"
                    : "a size in it that is not a number to trust (not a positive number, or a 10 m terrain that does not match its array)";
                _events.Note($"refused a scenario: {expected}, {Mib(verdict.Limit)} MiB allowed for a session (--max-session-mib)");
                PostError(WorkerEngines.TooBigMessage);
                return;
            }
            _initialised = true;
            _size = asked;
            _intake.Reset();
        }
        else if (!_initialised)
        {
            if (!_dropped) _events.Note($"dropped a \"{Letters(frame.Type)}\" message that came before init (until init, only init is taken)");
            _dropped = true;
            return;
        }
        else if (frame.Type == "setOption" && _size is not null && frame.Root.TryGetProperty("key", out var key) && key.ValueKind == JsonValueKind.String && key.ValueEquals("maxEmbers"))
        {
            JsonElement? value = frame.Root.TryGetProperty("value", out var v) ? v : null;
            if (!SessionEstimate.CheckSize(SessionEstimate.WithMaxEmbers(_size, value), _options.MaxSessionBytes).Ok)
            {
                Refuse("an ember budget above what a session may use", WorkerEngines.TooManyEmbersMessage);
                return;
            }
        }
        if (!_intake.Take(frame.Type, bytes.Length, core.IsReady))
        {
            Refuse("a message: this scenario keeps as many fires and changes as a session may", WorkerEngines.TooManyChangesMessage);
            return;
        }
        var type = frame.Type;
        frame.Dispose(); // lets go of the bytes
        core.Handle(type, bytes);
    }

    private void Refuse(string what, string message)
    {
        _events.Note($"refused {what}");
        PostError(message);
    }

    public void Post(byte[] frame)
    {
        if (_stop.IsCancellationRequested) return;
        if (frame.Length <= MaxInspectedOutput)
        {
            using var f = FrameCodec.Read(frame, out _);
            // An error of the simulation goes as its first line: the rest of a stack names this computer's files.
            if (f is { Type: "error" } && f.Root.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String && m.GetString()!.Contains('\n'))
            {
                PostError(m.GetString()!);
                return;
            }
        }
        _events.Frame(frame);
    }

    public void PostError(string message)
    {
        if (!_stop.IsCancellationRequested) _events.Frame(FrameCodec.Error(FirstLine(message)));
    }

    public void Schedule(Action next) => _gate.Schedule(next);

    private static string FirstLine(string s) => s.Split('\n')[0].TrimEnd('\r');

    private static string Letters(string type)
    {
        var s = new StringBuilder();
        foreach (var c in type)
            if (char.IsAsciiLetter(c) && s.Length < 20) s.Append(c);
        return s.ToString();
    }

    private static string Mib(double bytes) => Math.Floor(bytes / MemoryBound.Mib + 0.5).ToString("N0", CultureInfo.InvariantCulture);
}
