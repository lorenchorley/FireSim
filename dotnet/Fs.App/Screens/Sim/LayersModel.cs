// The Layers panel's model: map type, night lighting, where each catalog row goes, availability and words.
// From src/ui/screens/sim/layersModel.ts. The catalog itself is src/render/layerCatalog.ts in the map bundle; its rows
// come here as data, already worded for the scenario and the moment of the run (bridge/panels.ts).
namespace Fs.App.Screens.Sim;

public sealed record HeatInfo
{
    public string Overlay { get; init; } = "none";
    public string Unit { get; init; } = "";
    public bool Categorical { get; init; }
}

/// <summary>One row of the catalog. Ok / Reason are its availability now; OkNoFire is Ok were there no fire.</summary>
public sealed record LayerRow
{
    public required string Id { get; init; }
    public required string Group { get; init; }
    public required string Title { get; init; }
    public string What { get; init; } = "";
    public string Why { get; init; } = "";
    public string Kind { get; init; } = "scene";
    public string? Scene { get; init; }
    public HeatInfo? Heat { get; init; }
    public string Source { get; init; } = "Not recorded";
    public string Resolution { get; init; } = "Not recorded";
    public string Dimension { get; init; } = "";
    public string DimensionHelp { get; init; } = "";
    public bool Ok { get; init; } = true;
    public string? Reason { get; init; }
    public bool OkNoFire { get; init; }
}

public sealed record LayerCatalogData(IReadOnlyList<string> Groups, IReadOnlyDictionary<string, string> Blurbs, IReadOnlyList<LayerRow> Rows)
{
    public static readonly LayerCatalogData Empty = new([], new Dictionary<string, string>(), []);
}

/// <summary>What the catalog needs to know about the run; the scenario's own facts are read in the bundle.</summary>
public sealed record CatalogFacts
{
    public bool HasFire { get; init; }
    public bool Has3dAtmosphere { get; init; }
    public bool HasAirWind { get; init; }
    public bool HasImagery { get; init; }
    public double? AtmosphereCellSize { get; init; }
    public bool? Atmosphere3d { get; init; }
}

public sealed record MapTypeOption(string Id, string Label, string Caption);

public sealed record NightLookRow(string Label, string Hint, IReadOnlyList<(string Value, string Label)> Options, string Value);

public sealed record HeatGroup(string Group, IReadOnlyList<LayerRow> Rows);

public sealed record PanelPlan(LayerRow? MapType, IReadOnlyList<LayerRow> Tiles, IReadOnlyList<LayerRow> Switches, IReadOnlyList<HeatGroup> Heat);

public sealed record InfoRow(string Key, string Value);

public static class LayersModel
{
    /// <summary>"photo", "terrain" or "plain".</summary>
    public static readonly IReadOnlyList<MapTypeOption> MAP_TYPES =
    [
        new("photo", "Aerial photo", "Real photo"),
        new("terrain", "Terrain colours", "Painted from the vegetation map"),
        new("plain", "Plain", "Grey relief only"),
    ];

    public static string MapTypeOf(bool imagery, bool plain, bool hasImagery) => imagery && hasImagery ? "photo" : plain ? "plain" : "terrain";

    public static (LayerChange Layers, bool Plain) MapTypePatch(string t) => (new LayerChange { Imagery = t == "photo" }, t == "plain");

    /// <summary>The first is today's look and the default.</summary>
    public static readonly IReadOnlyList<(string Value, string Label)> NightLookOptions = [("realistic", "Realistic"), ("brighter", "Brighter"), ("daylight", "Daylight")];

    public const string NightLookHint =
        "Realistic follows the clock. Brighter and Daylight light the ground, trees and roads after dark so terrain detail stays readable. The sky, stars and the fire’s glow still follow the clock.";

    public static bool IsNightLook(string? v) => NightLookOptions.Any(o => o.Value == v);

    /// <summary>nightLook null: the view has no night lighting (the 2-D map).</summary>
    public static NightLookRow? NightRow(string? nightLook) =>
        nightLook is null ? null : new("Night lighting", NightLookHint, NightLookOptions, IsNightLook(nightLook) ? nightLook : "realistic");

    /// <summary>Scene layers drawn as a switch row with their own settings instead of a tile.</summary>
    public static readonly IReadOnlySet<string> SceneWithSettings = new HashSet<string> { "windGlyphs", "crossSection" };
    public const string MapTypeSceneKey = "imagery";

    public const string AirSliceNote = "A slice through the air along a line, seen from the side. Switching the slice off clears its recording.";

    public static PanelPlan Plan(IReadOnlyList<LayerRow> catalog, IReadOnlyList<string> groups)
    {
        var scene = catalog.Where(l => l.Scene is not null).ToList();
        var heat = catalog.Where(l => l.Heat is not null).ToList();
        return new(
            scene.FirstOrDefault(l => l.Scene == MapTypeSceneKey),
            [.. scene.Where(l => l.Scene != MapTypeSceneKey && !SceneWithSettings.Contains(l.Scene!))],
            [.. scene.Where(l => SceneWithSettings.Contains(l.Scene!))],
            [.. groups.Select(g => new HeatGroup(g, [.. heat.Where(l => l.Group == g)])).Where(g => g.Rows.Count > 0)]);
    }

    /// <summary>Radio behaviour of the heat maps: tapping the one on show turns it off.</summary>
    public static LayerChange HeatPatch(string current, string overlay) => new() { Overlay = current == overlay ? "none" : overlay };

    public static bool SceneLayerOn(LayerState s, string key) => key switch
    {
        "vegetation" => s.Vegetation,
        "imagery" => s.Imagery,
        "flames" => s.Flames,
        "smoke" => s.Smoke,
        "embers" => s.Embers,
        "wind" => s.Wind != WindParticles.Off,
        "windGlyphs" => s.WindGlyphs,
        "crossSection" => s.CrossSection.Enabled,
        "insightMarkers" => s.InsightMarkers,
        "roads" => s.Roads,
        "fireTrails" => s.FireTrails,
        "homes" => s.Homes,
        "zones" => s.Zones,
        "placeNames" => s.PlaceNames,
        "understorey" => s.Understorey,
        _ => throw new ArgumentException($"not a scene layer: {key}", nameof(key)),
    };

    public static LayerChange SceneLayerPatch(LayerState s, string key, bool on) => key switch
    {
        "vegetation" => new() { Vegetation = on },
        "imagery" => new() { Imagery = on },
        "flames" => new() { Flames = on },
        "smoke" => new() { Smoke = on },
        "embers" => new() { Embers = on },
        "wind" => new() { Wind = on ? (s.Wind == WindParticles.Off ? "surface" : s.WindWord) : "off" },
        "windGlyphs" => new() { WindGlyphs = on },
        "crossSection" => new() { CrossSection = s.CrossSection with { Enabled = on } },
        "insightMarkers" => new() { InsightMarkers = on },
        "roads" => new() { Roads = on },
        "fireTrails" => new() { FireTrails = on },
        "homes" => new() { Homes = on },
        "zones" => new() { Zones = on },
        "placeNames" => new() { PlaceNames = on },
        "understorey" => new() { Understorey = on },
        _ => throw new ArgumentException($"not a scene layer: {key}", nameof(key)),
    };

    public static LayerChange ScenePatch(LayerState s, string key) => SceneLayerPatch(s, key, !SceneLayerOn(s, key));

    /// <summary>A heat map stands on its own: the photo and the 3-D canopy are hidden.</summary>
    public static bool SoloActive(LayerState l) => l.SoloHeat && l.Overlay != OverlayKind.None;

    /// <summary>Which heat-map groups start open. The user's own open or closed choice wins.</summary>
    public static HashSet<string> DefaultOpenGroups(IReadOnlyList<HeatGroup> heat, bool hasFire, string overlay, IReadOnlyDictionary<string, bool>? saved = null)
    {
        var open = new HashSet<string>();
        for (var i = 0; i < heat.Count; i++)
        {
            var g = heat[i];
            if (saved is not null && saved.TryGetValue(g.Group, out var s))
            {
                if (s) open.Add(g.Group);
                continue;
            }

            var fireGroup = hasFire && g.Rows.All(r => !r.OkNoFire) && g.Rows.Any(r => r.Ok);
            if (i < 2 || g.Rows.Any(r => r.Heat?.Overlay == overlay) || fireGroup) open.Add(g.Group);
        }

        return open;
    }

    public static readonly IReadOnlyDictionary<string, string> UnitWordsTable = new Dictionary<string, string>
    {
        ["m"] = "In metres",
        ["°"] = "In degrees",
        ["W/m²"] = "Sunshine in watts per square metre",
        ["categories"] = "Named classes",
        ["%"] = "In per cent",
        ["score 0–4"] = "Score from 0 (low) to 4 (extreme)",
        ["score 0–1"] = "Score from 0 (none) to 1 (highest)",
        ["t/ha"] = "In tonnes per hectare",
        ["years"] = "In years",
        ["time since start"] = "Time since the fire started",
        ["km/h"] = "In km/h",
        ["kW/m"] = "In kilowatts per metre of fire edge",
        ["brands/ha/h"] = "Embers per hectare per hour",
        ["homes/ha"] = "Homes per hectare",
    };

    public static string UnitWords(string unit) => UnitWordsTable.GetValueOrDefault(unit) ?? $"In {unit}";

    /// <summary>Second line of a heat-map row: what the colours mean, or why it cannot be shown now.</summary>
    public static string HeatSubline(LayerRow info)
    {
        if (!info.Ok) return info.Reason ?? "Not available here";
        if (info.Heat is not { } h) return "";
        return h.Categorical ? "Named classes" : UnitWords(h.Unit);
    }

    public static string TileCaption(bool on, LayerRow info) => !info.Ok ? info.Reason ?? "Not available here" : on ? "On" : "Off";

    /// <summary>The catalog text of a row, in the order the (i) expansion shows it.</summary>
    public static IReadOnlyList<InfoRow> InfoRows(LayerRow info) =>
    [
        new("What it shows", info.What),
        new("Why it matters", info.Why),
        new("Where the data come from", info.Source),
        new("How fine", info.Resolution),
        new("How it is drawn", $"{info.Dimension}: {info.DimensionHelp}"),
        new("Available here", info.Ok ? "Yes" : info.Reason ?? "No"),
    ];

    /// <summary>Data sets a layer is worked out from, when the builder links the data set to another layer of the family.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> DatasetFamily = new Dictionary<string, string[]>
    {
        ["slope"] = ["terrain"],
        ["aspect"] = ["terrain"],
        ["landform"] = ["terrain"],
        ["insolation"] = ["terrain"],
        ["trench"] = ["terrain"],
        ["attach"] = ["terrain"],
        ["canopy3d"] = ["canopy-height"],
        ["canopyCover"] = ["canopy-height"],
        ["understorey"] = ["fuel-derived", "vegetation-svtm"],
        ["elevatedHazard"] = ["fuel-derived", "vegetation-svtm"],
        ["surfaceHazard"] = ["fuel-derived", "vegetation-svtm"],
        ["nearSurfaceHazard"] = ["fuel-derived", "vegetation-svtm"],
        ["barkHazard"] = ["fuel-derived", "vegetation-svtm"],
        ["grassCuring"] = ["fuel-derived", "weather"],
        ["fireHistoryKind"] = ["fire-history"],
        ["moisture"] = ["fuel-moisture", "weather"],
        ["windSpeed"] = ["weather"],
        ["wind"] = ["weather"],
        ["windGlyphs"] = ["weather", "upper-air"],
        ["smoke"] = ["weather"],
        ["crossSection"] = ["weather", "upper-air"],
    };

    /// <summary>The data-set records behind a row: the builder's own link first, then the family it is worked out from.</summary>
    public static List<DatasetRecord> DatasetsForLayer(LayerRow info, IReadOnlyList<DatasetRecord>? datasets)
    {
        if (datasets is null || datasets.Count == 0) return [];
        var direct = datasets.Where(d => d.Layer is { } l && (l.LayerId == info.Id || (info.Heat is { } h && l.Overlay == h.Overlay))).ToList();
        if (direct.Count > 0) return direct;
        var result = new List<DatasetRecord>();
        foreach (var id in DatasetFamily.GetValueOrDefault(info.Id) ?? [])
        {
            if (datasets.FirstOrDefault(r => r.Id == id) is { } d) result.Add(d);
        }

        return result;
    }
}
