// The C# side of the air views, the difference map and the playback of a stored run (bridge/air/airView.ts).
using Microsoft.JSInterop;

namespace Fs.Map;

/// <summary>What air the picture on the map holds. Kind: "prognostic", "diagnosed", "surface" or "none".</summary>
public sealed record AirFacts(bool Map3d, string Kind, bool Wind, bool Smoke);

/// <summary>Rate: simulated seconds per second of the watcher. Slower: the fire clock runs faster than the particles.</summary>
public sealed record ParticleReport(int Count, string Band, double Rate, bool Slower, double StepMs, double? Fps, double? FrameP95Ms);

/// <summary>The map wants the picture after <paramref name="After"/> (null: the one at or before <paramref name="Time"/>); answer with the same round.</summary>
public sealed record PictureRequest(double? After, double Time, double Speed, int Round);

public sealed record PlaybackClock(double Time, bool Playing, bool Waiting, bool Finished);

public sealed class AirView : IAsyncDisposable
{
    private readonly IJSObjectReference _air;
    private readonly Events _events;
    private readonly DotNetObjectReference<Events> _self;

    private AirView(IJSObjectReference air, Events events, DotNetObjectReference<Events> self) => (_air, _events, _self) = (air, events, self);

    internal static async Task<AirView> Create(IJSObjectReference map)
    {
        var events = new Events();
        var self = DotNetObjectReference.Create(events);
        return new AirView(await map.InvokeAsync<IJSObjectReference>("airView", self), events, self);
    }

    public event Action<PictureRequest>? Needed { add => _events.Needed += value; remove => _events.Needed -= value; }
    /// <summary>About four times a second while a run plays, and at each start, stop and jump.</summary>
    public event Action<PlaybackClock>? Clock { add => _events.Clock += value; remove => _events.Clock -= value; }

    public ValueTask<AirFacts> Facts() => _air.InvokeAsync<AirFacts>("facts");
    /// <summary>band: "all", "ground", "smoke" or "ridges".</summary>
    public ValueTask Particles(bool on, string band, int count) => _air.InvokeVoidAsync("particles", on, band, count);
    public ValueTask<ParticleReport?> ParticleReport() => _air.InvokeAsync<ParticleReport?>("particleReport");
    /// <summary>The strip of ground of the averaged section, as corners x, y, x, y, ... in local metres; null takes it away.</summary>
    public ValueTask Strip(double[]? corners) => _air.InvokeVoidAsync("strip", corners);
    /// <summary>frame: { grid, kind, verdict?, values, full } (bridge/air/differenceField.ts); null brings the map back.</summary>
    public ValueTask Difference(byte[]? frame) => _air.InvokeVoidAsync("difference", frame);

    public ValueTask Seek(double time) => _air.InvokeVoidAsync("seek", time);
    /// <summary>frame: a snapshot, or a message that holds one.</summary>
    public ValueTask Push(byte[] frame, int round) => _air.InvokeVoidAsync("push", frame, round);
    public ValueTask End(int round) => _air.InvokeVoidAsync("end", round);
    public ValueTask Play() => _air.InvokeVoidAsync("play");
    public ValueTask Pause() => _air.InvokeVoidAsync("pause");
    public ValueTask Speed(double value) => _air.InvokeVoidAsync("speed", value);

    /// <summary>The map ends its own part when it is disposed; this lets go of the two references.</summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _air.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
            // The page is gone.
        }

        _self.Dispose();
    }

    /// <summary>What the map calls back.</summary>
    public sealed class Events
    {
        public event Action<PictureRequest>? Needed;
        public event Action<PlaybackClock>? Clock;

        [JSInvokable]
        public void OnNeed(double? after, double time, double speed, int round) => Needed?.Invoke(new PictureRequest(after, time, speed, round));

        [JSInvokable]
        public void OnClock(double time, bool playing, bool waiting, bool finished) => Clock?.Invoke(new PlaybackClock(time, playing, waiting, finished));
    }
}
