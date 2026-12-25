// The state of the wind arrows and flow lines' controls, shared by the switch and the box under it (the Layers panel puts
// them apart, the Map view tab together). From src/ui/screens/sim/windGlyphControls.ts and windMapSwitch.ts.
using System.Text.Json;

namespace Fs.App.Screens.Sim;

public sealed class WindGlyphModel : IDisposable
{
    private readonly MapPanelContext _ctx;
    private readonly CatalogReader _catalog;
    private readonly Refresher _refresher;
    private readonly List<Action> _off = [];
    private PanelFacts _facts = new();
    private GlyphStats? _stats;

    /// <summary>label: the switch's name (null: the catalog's title). intro: the line under the switch while it is off.</summary>
    public WindGlyphModel(MapPanelContext ctx, string? label = null, bool intro = false)
    {
        (_ctx, _catalog, Label, ShowIntro) = (ctx, new CatalogReader(ctx), label ?? "", intro);
        _refresher = new Refresher(Refresh);
    }

    public event Action? Changed;

    public string Label { get; private set; }
    public bool ShowIntro { get; }
    public bool On => _ctx.Layers.Get().WindGlyphs;
    public string Height => _ctx.Layers.Get().HeightWord;
    public bool Has3dView => _facts.HasGlyphs || _facts.Has3d;
    public GlyphView View { get; private set; } = new(null, [], "");
    public WindMapChipState MapChip { get; private set; } = new(false, false, "");
    public string Intro => ShowIntro ? GlyphWords.IntroFor(On, View.Reason) : "";
    /// <summary>A switch that cannot be used is greyed; one that is on stays operable, so it can always be turned off.</summary>
    public bool Disabled => View.Reason is not null && !On;
    /// <summary>The chips are built the first time the switch is on.</summary>
    public bool Built { get; private set; }
    public readonly string ReasonId = Primitives.UniqueId("wg-reason");
    public readonly string IntroId = Primitives.UniqueId("wg-intro");
    public readonly string CaptionId = Primitives.UniqueId("wg-caption");

    private bool _started;

    public async Task Start()
    {
        if (_started) return;
        _started = true;
        _facts = await _ctx.Map.Facts();
        _off.Add(_ctx.Layers.Subscribe((_, _) => Ask(), l => l.WindGlyphs, l => l.WindHeight, l => l.Overlay));
        _off.Add(_ctx.Run.Subscribe((_, _) => Ask(), r => r.Snapshot));
        await _refresher.Run();
    }

    private void Ask() => _ = _refresher.Run();

    /// <summary>What the layer says about itself now (null: it says nothing).</summary>
    public void SetStats(JsonElement? stats)
    {
        _stats = stats is { ValueKind: JsonValueKind.Object } e ? e.Deserialize<GlyphStats>(JsonSerializerOptions.Web) : null;
        Ask();
    }

    private async Task Refresh()
    {
        var s = _ctx.Layers.Get();
        var run = _ctx.Run.Get();
        var snap = run.Snapshot;
        var atm = snap?.Atmosphere;
        // The rows' own rules (layerCatalog). The arrows ask about the picture; the map chip needs a fire marked, as the Wind speed row does.
        var rows = (await _catalog.Read(_catalog.Facts(_facts.HasImagery ?? false))).Rows;
        var glyphs = rows.FirstOrDefault(r => r.Id == "windGlyphs");
        var speed = rows.FirstOrDefault(r => r.Id == "windSpeed");
        if (Label.Length == 0) Label = glyphs?.Title ?? GlyphWords.SwitchLabel;
        MapChip = WindMapWords.ChipState(s.OverlayWord, speed?.Ok ?? false, speed?.Reason);
        Built |= s.WindGlyphs;

        GlyphAir? air = null;
        if (snap is not null && atm is not null && AirFacts.HasAirWind(atm))
        {
            air = new GlyphAir(atm.Grid.CellSize, AirFacts.Time(atm), snap.Time, AirFacts.Kind(atm) == AirKind.Diagnosed,
                snap.FireWind is { } fw ? new FeltAir(fw.Grid.CellSize, fw.Time) : null);
        }

        View = GlyphWords.View(new GlyphViewInput
        {
            Height = s.HeightWord,
            On = s.WindGlyphs,
            Has3dView = Has3dView,
            Available = glyphs?.Ok ?? false,
            UnavailableReason = glyphs?.Reason,
            Stats = Has3dView ? _stats : null,
            Air = air,
            MapOn = s.Overlay == OverlayKind.WindSpeed,
            MapReason = Built ? WindMapWords.ReasonLine(MapChip.Reason) : "",
            Tz = _ctx.Tz,
            AbsTime = _ctx.AbsTime,
        });
        Changed?.Invoke();
    }

    /// <summary>The map first, then the store, then the remembered choice.</summary>
    public async Task Set(LayerChange patch)
    {
        await _ctx.ApplyLayers(patch);
        _ctx.LayerPrefs.Remember(patch);
    }

    public void Dispose()
    {
        _refresher.Dispose();
        foreach (var off in _off) off();
    }
}
