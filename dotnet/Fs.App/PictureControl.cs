// Joins the picture settings to the open map: what a map starts with, what it is told when a setting changes, the notice when it
// was slow or the phone got warm, and the two measurements that Settings starts. It changes the picture, never the fire.
using Fs.App.Contracts;
using Fs.Map;
using Fs.Solver.Core;
using Microsoft.JSInterop;

namespace Fs.App;

/// <summary>What of the map the picture settings use.</summary>
public interface IPictureMap
{
    Task SetLooks(string[] ids);
    Task SetPicture(MapPicture picture);
    Task<LookCost[]> MeasureLooks(IReadOnlyList<string[]> sets, int detail, int maxMs);
    Task<PictureCost[]> TestPicture(double[] sharpness, int ms);
    Task StopMeasuring();
    Task<string?> GraphicsChip();
    /// <summary>The burning edge of the fire on the map now (km).</summary>
    double BurningKm { get; }
    /// <summary>"detail", "sharpness" or "tooSlow"; may come on any thread.</summary>
    event Action<string>? Lowered;
    /// <summary>How many of the looks are measured, and of how many; may come on any thread.</summary>
    event Action<int, int>? Measured;
}

public sealed class ScenePictureMap(SceneView view, Func<SimSnapshot?> fire) : IPictureMap
{
    public Task SetLooks(string[] ids) => view.SetLooks(ids).AsTask();
    public Task SetPicture(MapPicture picture) => view.SetPicture(picture).AsTask();
    public Task<LookCost[]> MeasureLooks(IReadOnlyList<string[]> sets, int detail, int maxMs) => view.MeasureLooks(sets, detail, maxMs).AsTask();
    public Task<PictureCost[]> TestPicture(double[] sharpness, int ms) => view.TestPicture(sharpness, ms).AsTask();
    public Task StopMeasuring() => view.StopMeasuring().AsTask();
    public Task<string?> GraphicsChip() => view.GraphicsChip().AsTask();
    public double BurningKm => LookMeasurement.BurningKm(fire());
    public event Action<string>? Lowered { add => view.PictureLowered += value; remove => view.PictureLowered -= value; }
    public event Action<int, int>? Measured { add => view.Measured += value; remove => view.Measured -= value; }
}

/// <summary>The 3-D map on screen, for Settings; null when there is none.</summary>
public sealed class OpenMap
{
    private PictureControl? _current;

    public PictureControl? Current
    {
        get => _current;
        set
        {
            _current = value;
            Changed?.Invoke();
        }
    }

    public event Action? Changed;
}

/// <summary>What a map is made with. Ask: why it has its tier ("set", "detail" or null), for the statistics.</summary>
public sealed record PictureStart(string[] Looks, MapPicture Picture, string? Tier, string? Ask, StartLayers? Layers)
{
    /// <param name="guess">What the phone's cores and memory suggest; only a phone needs it.</param>
    public static PictureStart Of(Settings s, Prefs prefs, bool computer, string? guess = null, PhoneWarmth warmth = PhoneWarmth.NotKnown)
    {
        var older = prefs.GetPref<string[]?>(MapLooks.PreferenceKey, null);
        if (computer)
        {
            var g = GraphicsModel.Resolve(s.Graphics, LookMeasurement.Load(prefs), older);
            return new(g.Looks, new MapPicture { Detail = g.Detail, Lower = s.Graphics.LowerWhenSlow, Calm = s.Graphics.Calm },
                SettingsModel.ResolveRenderQuality(s.PictureQuality, s.Performance), SettingsModel.PictureQualityAsk(s.PictureQuality, s.Performance), null);
        }

        var now = PhoneModel.Resolve(s, PhoneTest.Load(prefs), guess);
        var picture = s.Phone.LowerWhenWarm ? PhoneModel.WhenWarm(now.Picture, warmth) : now.Picture;
        return new(MapLooks.Clean(PhoneLooks.For(picture).Concat(s.Phone.Quality is null ? older ?? [] : [])), PhoneModel.ForMap(picture, s.Phone.FewerUntouched),
            now.Tier, now.Tier is null ? null : "set", PhoneModel.Layers(now.Picture));
    }
}

/// <summary>A short notice on the map. OfferPlain: its button switches to the plain picture; otherwise it opens Settings.</summary>
public sealed record PictureNotice(string Text, bool OfferPlain);

public sealed class PictureControl : IDisposable
{
    /// <summary>A map that has just been opened is slow for a moment while it gets ready: nothing is said in this time.</summary>
    public static readonly TimeSpan QUIET = TimeSpan.FromSeconds(10);
    /// <summary>The longest time for one look (ms), once it is ready.</summary>
    public const int LOOK_MS = 1500;

    public const string SLOWER = "The map got slow, so it now draws with less detail. The fire is the same.";
    public const string STILL_SLOW = "The map is still slow with the least detail. The plain picture is faster. The fire is the same.";
    public static string Warm => $"The {ThisDevice.Noun} is warm, so the picture is simpler for now. The simulation goes on as before.";

    private readonly SettingsStore _settings;
    private readonly Prefs _prefs;
    private readonly IPictureMap _map;
    private readonly IPhoneWarmth _warmth;
    private readonly IClock _clock;
    private readonly Action<StartLayers> _layers;
    private readonly Action<PictureNotice> _notice;
    private readonly DateTimeOffset _opened;
    private readonly bool _computer;
    private readonly string? _guess;
    private readonly HashSet<string> _said = [];
    private readonly HashSet<string> _lowered = [];
    private readonly HashSet<string> _views = [];
    private readonly Action _off;
    private PictureStart _sent;
    private PhoneWarmth _was;
    private bool _gone;

    /// <param name="start">What the map was made with.</param>
    /// <param name="layers">Called when a part of a phone's picture was switched on or off.</param>
    /// <param name="notice">Shows a short notice on the map. May be called on any thread.</param>
    public PictureControl(SettingsStore settings, Prefs prefs, IPictureMap map, IPhoneWarmth warmth, IClock clock, bool computer, string? guess, PictureStart start, Action<StartLayers> layers, Action<PictureNotice> notice)
    {
        (_settings, _prefs, _map, _warmth, _clock, _computer, _guess, _sent, _layers, _notice) = (settings, prefs, map, warmth, clock, computer, guess, start, layers, notice);
        _opened = clock.UtcNow;
        _was = warmth.Now;
        map.Lowered += OnLowered;
        warmth.Changed += OnWarmth;
        var off = settings.Subscribe((_, _) => _ = Apply(), s => s.Graphics, s => s.Phone, s => s.PictureQuality, s => s.Performance);
        _off = () =>
        {
            off();
            map.Lowered -= OnLowered;
            warmth.Changed -= OnWarmth;
        };
    }

    /// <summary>The layers the settings draw on a phone; null on a computer.</summary>
    public StartLayers? Layers => _sent.Layers;

    /// <summary>What the map has lowered by itself since it was last told how to draw: "detail", "sharpness", "tooSlow".</summary>
    public IReadOnlyCollection<string> LoweredByItself
    {
        get
        {
            lock (_said) return [.. _lowered];
        }
    }

    /// <summary>The map as Settings measures it.</summary>
    public IPictureMap Map => _map;

    /// <summary>
    /// Another way to look at the map (<see cref="LookControl.View"/>: the heat camera, ...) is opened or closed on the map.
    /// The settings and these views share one list of looks, so they go through this place.
    /// </summary>
    public Task ShowView(string id, bool on)
    {
        if (on) _views.Add(id);
        else _views.Remove(id);
        return Apply();
    }

    /// <summary>Opens this view alone (null: none). One change of the map, so no picture without a view is drawn in between.</summary>
    public Task SwitchView(string? id)
    {
        _views.Clear();
        return id is null ? Apply() : ShowView(id, true);
    }

    /// <summary>Tells the map what the settings say now, as far as it is not drawn like that already.</summary>
    public async Task Apply()
    {
        if (_gone) return;
        var next = PictureStart.Of(_settings.Get(), _prefs, _computer, _guess, _warmth.Now);
        if (_views.Count > 0) next = next with { Looks = MapLooks.Clean(next.Looks.Concat(_views)) };
        var before = _sent;
        _sent = next;
        if (next.Picture != before.Picture || !next.Looks.SequenceEqual(before.Looks))
        {
            lock (_said) _lowered.Clear();
        }

        try
        {
            if (next.Picture != before.Picture) await _map.SetPicture(next.Picture);
            if (!next.Looks.SequenceEqual(before.Looks)) await _map.SetLooks(next.Looks);
        }
        catch (Exception e) when (e is JSDisconnectedException or ObjectDisposedException or TaskCanceledException)
        {
            return; // the map is closed
        }

        if (next.Layers is { } layers && layers != before.Layers) _layers(layers);
    }

    private void OnLowered(string what)
    {
        var tooSlow = what == "tooSlow";
        lock (_said) _lowered.Add(what);
        // "Too slow" comes only once and after every level was tried, so it is said also in the quiet time.
        if (!_computer || (!tooSlow && _clock.UtcNow - _opened < QUIET)) return;
        var text = tooSlow ? STILL_SLOW : SLOWER;
        lock (_said)
        {
            if (!_said.Add(text)) return; // once for each map
        }

        _notice(new(text, tooSlow));
    }

    private void OnWarmth()
    {
        var (was, now) = (_was, _warmth.Now);
        _was = now;
        if (_gone || _computer || !_settings.Get().Phone.LowerWhenWarm) return;
        if (now is PhoneWarmth.Warm or PhoneWarmth.Hot && was is not (PhoneWarmth.Warm or PhoneWarmth.Hot)) _notice(new(Warm, false));
        _ = Apply();
    }

    /// <summary>One tap on the notice of a map that stays too slow.</summary>
    public void UsePlain() => _settings.Set(s => s with { Graphics = s.Graphics with { Quality = GraphicsQuality.Plain } });

    // ── the measurements ──

    /// <summary>What each look costs on this computer. Saved; the start value then follows it. Null: stopped, or the chip cannot draw the looks.</summary>
    public async Task<LookMeasurement?> Measure()
    {
        var plan = LookMeasurement.Plan();
        var fire = _map.BurningKm; // of the first pictures: the run may go on while it measures
        var costs = await _map.MeasureLooks([.. plan.Select(p => p.Looks)], LookMeasurement.DETAIL, LOOK_MS);
        var measured = LookMeasurement.From(plan, costs, await _map.GraphicsChip(), BuildInfo.APP_VERSION, fire);
        if (measured is null) return null;
        _prefs.SetPref(LookMeasurement.KEY, measured);
        await Apply();
        return measured;
    }

    /// <summary>"Test this phone". Saved; "Automatic" then follows it. Null: stopped.</summary>
    public async Task<PhoneTest?> Test()
    {
        var costs = await _map.TestPicture([.. PhoneTest.SHARPNESS], PhoneTest.LENGTH_MS / PhoneTest.SHARPNESS.Count);
        if (costs.Length < PhoneTest.SHARPNESS.Count) return null;
        var test = new PhoneTest { Chip = await _map.GraphicsChip(), Version = BuildInfo.APP_VERSION, Costs = costs };
        _prefs.SetPref(PhoneTest.KEY, test);
        await Apply();
        return test;
    }

    public void Dispose()
    {
        _gone = true;
        _off();
    }
}
