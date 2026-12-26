// The legends of the heat maps and their words. From src/ui/legends.ts: the colours and the words are safety content,
// copied as they are, except those of SafetyWords.cs. Colours mirror src/render/palette.ts.
namespace Fs.App;

public sealed record LegendStop(string Colour, string Label, string? Words = null, string? Note = null);

public abstract record Legend(string Title, string Unit, string About);

public sealed record RampLegend(string Title, string Unit, string About, IReadOnlyList<LegendStop> Stops, string? Gradient = null, IReadOnlyList<LegendStop>? Extra = null)
    : Legend(Title, Unit, About);

public sealed record ClassesLegend(string Title, string Unit, string About, IReadOnlyList<LegendStop> Classes) : Legend(Title, Unit, About);

/// <summary>Group: "Fire", "Fuel", "Terrain", "Mountain" or "Off".</summary>
public sealed record OverlayOption(string Id, string Label, string Group);

/// <summary>A legend published by the renderer (LegendSpec of src/render/legends.ts). Kind: "continuous", "classes", "categorical" or "cyclic".</summary>
public sealed record ExternalLegend(
    string Title, string Units, string Kind, IReadOnlyList<ExternalLegendEntry> Entries, string? Gradient = null, ExternalNoData? NoData = null, string? Note = null);

public sealed record ExternalLegendEntry(double? Value, string Colour, string Label, string? Words = null);

public sealed record ExternalNoData(string Colour, string Label);

/// <summary>What makes a legend dynamic (null is not sent).</summary>
public sealed record LegendRequest
{
    public double? ArrivalMaxSeconds { get; init; }
    public double? IsochroneMinutes { get; init; }
    /// <summary>Lowest and highest ground of the scenario (m).</summary>
    public double[]? ElevationRange { get; init; }
    /// <summary>The Wind height the Wind speed map follows; null is the 10 m map.</summary>
    public string? WindHeight { get; init; }
    public bool? WindNoData { get; init; }
}

public static class Legends
{
    public static readonly IReadOnlyList<OverlayOption> OVERLAY_OPTIONS =
    [
        new("none", "No overlay", "Off"),
        new("arrival", "Arrival time", "Fire"),
        new("ros", "Spread rate", "Fire"),
        new("intensity", "Intensity", "Fire"),
        new("driver", "Why it spread", "Fire"),
        new("moisture", "Litter moisture", "Fuel"),
        new("fuelLoad", "Fuel load", "Fuel"),
        new("fuelType", "Fuel type", "Fuel"),
        new("timeSinceFire", "Time since fire", "Fuel"),
        new("slope", "Slope", "Terrain"),
        new("aspect", "Aspect", "Terrain"),
        new("insolation", "Sunlight", "Terrain"),
        new("trench", "Gullies / chimneys", "Mountain"),
        new("attach", "Flame attachment", "Mountain"),
        new("vls", "Sideways runs (VLS)", "Mountain"),
        new("dmz", "Dead man zone", "Mountain"),
        new("landing", "Ember landings", "Mountain"),
    ];

    /// <summary>Overlays whose raster comes from the engine in the snapshot's layers.</summary>
    public static readonly IReadOnlySet<string> SNAPSHOT_LAYER_OVERLAYS = new HashSet<string> { "vls", "attach", "trench", "dmz", "landing" };

    /// <summary>Hazard score 0 to 1 (mirrors HAZARD_RAMP of src/render/palette.ts).</summary>
    private static readonly IReadOnlyList<LegendStop> HazardStops =
    [
        new("#fff7bc", "low"),
        new("#fec44f", ""),
        new("#fe9929", ""),
        new("#d7301f", ""),
        new("#7a0177", "high"),
    ];

    private static RampLegend Hazard(string title, string about) => new(title, "score 0–1", about, HazardStops);

    private static readonly IReadOnlyDictionary<FuelType, string> FuelColours = new Dictionary<FuelType, string>
    {
        [FuelType.NonFuel] = "#bdb6a8",
        [FuelType.Water] = "#2c7fb8",
        [FuelType.Grassland] = "#e6d36a",
        [FuelType.GrassyWoodland] = "#b8c85a",
        [FuelType.DryForestShrubby] = "#6f8f2f",
        [FuelType.DryForestGrassy] = "#98a84a",
        [FuelType.WetForest] = "#2f7a3f",
        [FuelType.Rainforest] = "#0f4d2a",
        [FuelType.Heath] = "#b07aa1",
        [FuelType.AlpineHeathGrass] = "#d9a6c9",
        [FuelType.SnowGumWoodland] = "#7fb8a4",
        [FuelType.PinePlantation] = "#264d33",
        [FuelType.Urban] = "#7f7f7f",
    };

    private static readonly IReadOnlyDictionary<SpreadDriver, string> DriverColours = new Dictionary<SpreadDriver, string>
    {
        [SpreadDriver.None] = "#9e9e9e",
        [SpreadDriver.Wind] = "#1f78b4",
        [SpreadDriver.Slope] = "#e31a1c",
        [SpreadDriver.WindAndSlope] = "#6a3d9a",
        [SpreadDriver.Fuel] = "#33a02c",
        [SpreadDriver.DryFuel] = "#b15928",
        [SpreadDriver.Spotting] = "#ff7f00",
        [SpreadDriver.LateralVorticity] = "#f0027f",
        [SpreadDriver.Eruptive] = "#ffe119",
        [SpreadDriver.FireInducedWind] = "#a6cee3",
        [SpreadDriver.Backing] = "#b2df8a",
        [SpreadDriver.Junction] = "#fb9a99",
    };

    public static string FuelColour(FuelType t) => FuelColours.GetValueOrDefault(t, "#999999");
    public static string DriverColour(SpreadDriver d) => DriverColours.GetValueOrDefault(d, "#9e9e9e");

    // After the colour tables: static fields are filled in the order they are written.
    private static readonly IReadOnlyDictionary<string, Legend> All = new Dictionary<string, Legend>
    {
        ["arrival"] = new RampLegend("Fire arrival time", "since ignition",
            "When the fire reached each place. Arrival-time lines are drawn at equal time steps: where they are far apart the fire ran fast, where they bunch up it was slow (backing, downhill, moist gullies).",
            [new("#2a0f78", "Start"), new("#6a00a8", ""), new("#b12a90", ""), new("#e16462", ""), new("#fca636", ""), new("#f0f921", "Now")]),
        ["ros"] = new RampLegend("Rate of spread", "km/h",
            "How fast the edge was moving when it arrived. Walking uphill on a 20° track is only about 1.4 km/h.",
            [new("#fff7bc", "0.05"), new("#fee391", "0.2"), new("#fec44f", "0.5"), new("#fe9929", "1"), new("#ec7014", "2"), new("#cc4c02", "4"), new("#8c2d04", "8"), new("#4a1402", "15+")]),
        ["driver"] = new ClassesLegend("Why it spread here", "",
            "The main reason the fire moved the way it did at each place.",
            [.. new[] { SpreadDriver.Wind, SpreadDriver.Slope, SpreadDriver.WindAndSlope, SpreadDriver.DryFuel, SpreadDriver.Fuel, SpreadDriver.Spotting, SpreadDriver.Eruptive, SpreadDriver.LateralVorticity, SpreadDriver.FireInducedWind, SpreadDriver.Backing, SpreadDriver.Junction }
                .Select(d => new LegendStop(DriverColour(d), Labels.DRIVER_LABELS[d]))]),
        ["moisture"] = new RampLegend("Dead fine fuel (litter) moisture", "%",
            "Below about 6 % litter ignites easily and embers catch; above about 20 % fire struggles to spread.",
            [new("#8c510a", "3"), new("#d8b365", "6"), new("#f6e8c3", "9"), new("#c7eae5", "13"), new("#5ab4ac", "18"), new("#01665e", "25+")]),
        ["fuelLoad"] = new RampLegend("Fine fuel load", "t/ha",
            "Litter, grass, shrubs and bark that burn in the flaming front. More fuel means taller flames and more heat.",
            [new("#ffffe5", "0"), new("#fff7bc", "5"), new("#fee391", "10"), new("#fec44f", "15"), new("#fe9929", "20"), new("#ec7014", "25"), new("#cc4c02", "30"), new("#8c2d04", "40+")]),
        ["fuelType"] = new ClassesLegend("Fuel type", "",
            "Vegetation groups that burn differently (AFDRS fuel families).",
            [.. new[] { FuelType.DryForestShrubby, FuelType.DryForestGrassy, FuelType.WetForest, FuelType.Rainforest, FuelType.Heath, FuelType.Grassland, FuelType.GrassyWoodland, FuelType.SnowGumWoodland, FuelType.AlpineHeathGrass, FuelType.PinePlantation, FuelType.Urban, FuelType.NonFuel, FuelType.Water }
                .Select(t => new LegendStop(FuelColour(t), Labels.FUEL_LABELS[t]))]),
        ["timeSinceFire"] = new RampLegend("Time since fire", "years",
            "Fuel builds up for 10–20 years after a fire. Recently burnt ground (light) is a safer anchor and slows a fire.",
            [new("#fff7bc", "0"), new("#f7fcb9", "2"), new("#c2e699", "5"), new("#78c679", "10"), new("#31a354", "20"), new("#006837", "30"), new("#00331a", "50+")]),
        ["slope"] = new ClassesLegend("Slope", "°",
            "Fire roughly doubles its speed for every 10° uphill. Above 20° every model tends to under-predict.",
            [
                new("#f0f7e6", "0 – 5°", Note: "Flat to gentle"),
                new("#c7e6b0", "5 – 10°"),
                new("#fde68a", "10 – 15°", Note: "≈ ×2 uphill"),
                new("#fbbf57", "15 – 20°"),
                new("#f2711c", "20 – 25°", Note: "≈ ×4, beyond tested range"),
                new("#c81d25", "25 – 35°", Note: "Flames can attach"),
                new("#5c0a3a", "> 35°", Note: "Very steep / cliff"),
            ]),
        ["aspect"] = new ClassesLegend("Aspect (way the slope faces)", "",
            "North- and west-facing slopes get the afternoon sun: drier, hotter fuel. South-facing slopes stay moister.",
            [
                new("#e6550d", "North"),
                new("#fd8d3c", "North-east"),
                new("#fdd0a2", "East"),
                new("#bcbddc", "South-east"),
                new("#6a51a3", "South"),
                new("#9e9ac8", "South-west"),
                new("#fdae6b", "West"),
                new("#d94801", "North-west"),
                new("#d9d9d9", "Flat"),
            ]),
        ["insolation"] = new RampLegend("Sunlight on the slope", "W/m²",
            "Sun-heated slopes dry the litter and drive upslope winds; shaded slopes cool and drain air downhill.",
            [new("#1d2c4c", "0"), new("#3f3f7a", "150"), new("#8b3f7e", "350"), new("#d9534f", "550"), new("#f79d39", "750"), new("#fce38a", "950"), new("#fffbe0", "1100")]),
        ["trench"] = Hazard("Gullies and chimneys", "Narrow, steep gullies channel hot gases like a chimney: fire can race up them far faster than up an open slope."),
        ["attach"] = Hazard("Flame attachment / blow-up potential", "On slopes steeper than about 22° flames lie down on the fuel and the fire can suddenly accelerate uphill."),
        ["vls"] = Hazard("Sideways run on lee slopes (VLS)", "Steep slopes facing away from a strong wind can make fire run sideways across the slope and shower embers downwind."),
        ["dmz"] = Hazard("Dead man zone (wind change)", "The flank that becomes a head fire when the forecast wind change arrives. Never be here without a safe refuge."),
        ["landing"] = new RampLegend("Where embers are landing", "brands/ha/h",
            "Spot fires start where embers land in dry, fine fuel. Dense landings ahead of the front can merge into a new fire front.",
            [new("#fee391", "0.1"), new("#fe9929", "1"), new("#cc4c02", "10"), new("#662506", "100")]),
        ["elevation"] = new RampLegend("Ground height above sea level", "m",
            "Fire runs faster uphill, ridges catch the wind first, and on a still night cold air drains down into the low ground.",
            [new("#3f82c8", "Lowest"), new("#f4e04d", "Middle"), new("#6a1150", "Highest")],
            Gradient: "linear-gradient(to right, #3f82c8 0%, #48a7c5 13%, #7ac6a7 25%, #bbdb7b 38%, #f4e04d 50%, #f3a131 63%, #e15e2c 75%, #b62837 88%, #6a1150 100%)"),
        ["canopyHeight"] = new RampLegend("Tree height", "m",
            "Tall trees loft embers higher and further, and flames that reach the crowns make a crown fire that is far harder to stop.",
            [new("#3f82c8", "0"), new("#7ac6a7", "10"), new("#f4e04d", "20"), new("#e15e2c", "30"), new("#6a1150", "40+")],
            Gradient: "linear-gradient(to right, #3f82c8 0%, #5da4b8 13%, #7ac6a7 25%, #b7d37a 38%, #f4e04d 50%, #eb9f3d 63%, #e15e2c 75%, #a6383e 88%, #6a1150 100%)",
            Extra: [new("#00000000", "No trees (under 2 m)")]),
        ["canopyCover"] = new RampLegend("Tree cover", "%",
            "Dense tree cover shades and dampens the fuel below, but touching crowns can carry a crown fire from tree to tree.",
            [new("#3f82c8", "0"), new("#7ac6a7", "25"), new("#f4e04d", "50"), new("#e15e2c", "75"), new("#6a1150", "100")],
            Gradient: "linear-gradient(to right, #3f82c8 0%, #5da4b8 13%, #7ac6a7 25%, #b7d37a 38%, #f4e04d 50%, #eb9f3d 63%, #e15e2c 75%, #a6383e 88%, #6a1150 100%)"),
        ["elevatedHazard"] = new ClassesLegend("Shrub (ladder fuel) hazard", "score 0–4",
            "Shrubs are the ladder that lets flames climb from the ground into the tree crowns: the higher the hazard, the taller and hotter the fire.",
            [
                new("#c9d6e2", "None", Note: "no shrubs"),
                new("#3f82c8", "Low", Note: "few or small shrubs"),
                new("#f4e04d", "Moderate", Note: "scattered shrubs"),
                new("#f28c28", "High", Note: "continuous shrubs"),
                new("#cf2f2f", "Very high", Note: "dense, tall shrubs"),
                new("#6a1150", "Extreme", Note: "thick, tall, dry shrubs"),
                new("#00000000", "Not fuel (rock, water, cleared ground)"),
            ]),
        ["elevatedHeight"] = new RampLegend("Shrub height", "m",
            "Flames are at least as tall as the shrubs, and shrubs that reach the tree crowns let a fire climb into the canopy.",
            [new("#3f82c8", "0"), new("#4bb3c4", "0.5"), new("#a8d98a", "1"), new("#f4e04d", "1.5"), new("#f28c28", "2"), new("#cf2f2f", "2.5"), new("#6a1150", "3+")],
            Gradient: "linear-gradient(to right, #3f82c8 0%, #48a7c5 13%, #7ac6a7 25%, #bbdb7b 38%, #f4e04d 50%, #f3a131 63%, #e15e2c 75%, #b62837 88%, #6a1150 100%)",
            Extra: [new("#00000000", "No shrub layer")]),
        ["surfaceHazard"] = new ClassesLegend("Leaf litter hazard", "score 0–4",
            "Fallen leaves, bark and twigs are what a fire burns first: the deeper the litter, the hotter and faster the flaming edge.",
            [
                new("#c9d6e2", "None", Note: "bare ground"),
                new("#3f82c8", "Low", Note: "thin litter, little to burn"),
                new("#f4e04d", "Moderate", Note: "patchy litter"),
                new("#f28c28", "High", Note: "a good cover of litter"),
                new("#cf2f2f", "Very high", Note: "deep litter"),
                new("#6a1150", "Extreme", Note: "very deep litter that burns fiercely"),
                new("#00000000", "Not fuel (rock, water, cleared ground)"),
            ]),
        ["nearSurfaceHazard"] = new ClassesLegend("Grass and low shrub hazard", "score 0–4",
            "Grass, bracken and low shrubs up to about knee height carry a fire quickly and make its flames taller.",
            [
                new("#c9d6e2", "None", Note: "nothing near the ground"),
                new("#3f82c8", "Low", Note: "sparse and short"),
                new("#f4e04d", "Moderate", Note: "patchy"),
                new("#f28c28", "High", Note: "a continuous cover"),
                new("#cf2f2f", "Very high", Note: "dense and deep"),
                new("#6a1150", "Extreme", Note: "very dense: flames climb easily"),
                new("#00000000", "Not fuel (rock, water, cleared ground)"),
            ]),
        ["barkHazard"] = new ClassesLegend("Bark hazard (embers)", "score 0–4",
            "Stringybark and ribbon bark launch burning embers far ahead of the fire, so high bark hazard means spot fires are likely.",
            [
                new("#3f82c8", "Low", Note: "smooth bark: few embers"),
                new("#f4e04d", "Moderate", Note: "some loose bark"),
                new("#f28c28", "High", Note: "rough or ribbon bark"),
                new("#cf2f2f", "Very high", Note: "heavy loose bark"),
                new("#6a1150", "Extreme", Note: "heavy stringybark or ribbon bark: showers of embers"),
                new("#00000000", "Not fuel (rock, water, cleared ground)"),
            ]),
        ["grassCuring"] = new RampLegend("Grass curing (dryness)", "%",
            "Dry, golden (cured) grass burns fast and fiercely, while green grass hardly burns at all.",
            [new("#3f82c8", "0"), new("#7ac6a7", "25"), new("#f4e04d", "50"), new("#e15e2c", "75"), new("#6a1150", "100")],
            Gradient: "linear-gradient(to right, #3f82c8 0%, #5da4b8 13%, #7ac6a7 25%, #b7d37a 38%, #f4e04d 50%, #eb9f3d 63%, #e15e2c 75%, #a6383e 88%, #6a1150 100%)",
            Extra: [new("#00000000", "Not grass")]),
        ["fireHistoryKind"] = new ClassesLegend("Last fire: wildfire or planned burn", "",
            "A recent planned burn has already used up the fuel and can anchor a control line; the years-since-fire layer shows how long ago each place burnt.",
            [
                new("#d1462f", "Wildfire"),
                new("#2b6cb0", "Prescribed burn or back burn"),
                new("#e0b23c", "Fire of unrecorded type"),
                new("#9a9a9a", "No fire on record"),
            ]),
        ["homeDensity"] = new ClassesLegend("Homes nearby", "homes/ha",
            "Homes are what most needs protecting: the denser the houses, the more people at risk and the more places an ember can start a fire.",
            [
                new("#3f82c8", "under 0.3 · a few scattered homes"),
                new("#7ac6a7", "0.3–1 · rural homes on big blocks"),
                new("#f4e04d", "1–3 · rural residential"),
                new("#e15e2c", "3–8 · large suburban blocks"),
                new("#6a1150", "8 or more · suburban streets and town centres"),
                new("#00000000", "No homes within about 150 m"),
            ]),
        ["roadAccess"] = new ClassesLegend("Distance to nearest road or trail", "m",
            "Roads and fire trails are where trucks can reach, make a stand or get out: the further from one, the longer the walk and the harder the retreat.",
            [
                new("#3f82c8", "under 50 m · right beside it"),
                new("#5ebbb8", "50–150 m · a short walk"),
                new("#c6dc72", "150–300 m · a walk in"),
                new("#f3ae37", "300–600 m · well off the road"),
                new("#d6422e", "600–1 200 m · remote"),
                new("#6a1150", "over 1 200 m · very remote"),
            ]),
        ["windSpeed"] = new RampLegend("Wind speed near the ground", "km/h",
            "Wind is the biggest driver of a fire and ridges and gaps funnel it hardest; this map shows the model’s wind about 10 m above the ground, fitted to the terrain, which on a calm night can differ a lot from the wind the fire feels.",
            [new("#3f82c8", "0"), new("#4bb3c4", "10"), new("#a8d98a", "20"), new("#f4e04d", "30"), new("#f28c28", "40"), new("#cf2f2f", "50"), new("#6a1150", "60+")],
            Gradient: "linear-gradient(to right, #3f82c8 0%, #48a7c5 13%, #7ac6a7 25%, #bbdb7b 38%, #f4e04d 50%, #f3a131 63%, #e15e2c 75%, #b62837 88%, #6a1150 100%)"),
    };

    private static readonly IReadOnlyList<LegendStop> LandformStops =
    [
        new("#8c1c13", "Peak"),
        new("#e0523a", "Ridge top"),
        new("#f39c4a", "Spur (a ridge running downhill)"),
        new("#f7d774", "Upper slope"),
        new("#b8d98a", "Mid slope"),
        new("#6fc0a0", "Lower slope"),
        new("#3a8fb7", "Gully (creek line or draw)"),
        new("#1f4e9c", "Valley floor"),
        new("#b38b5d", "Saddle (low point on a ridge)"),
        new("#3b3b3b", "Cliff"),
        new("#d9d9d9", "Flat ground"),
    ];

    /// <summary>The legend of a kind of map, with the words of the application or, for a comparison, with others.</summary>
    public static Legend? LegendFor(string kind, SafetyWords? words = null) => kind switch
    {
        "intensity" => (words ?? SafetyWords.Current).Intensity.Legend(),
        "landform" => new ClassesLegend("Landform (ridge, slope, gully)", "", (words ?? SafetyWords.Current).LandformAbout, LandformStops),
        _ => All.GetValueOrDefault(kind),
    };

    /// <summary>CSS linear-gradient for a ramp legend.</summary>
    public static string RampGradient(IReadOnlyList<LegendStop> stops)
    {
        var n = stops.Count;
        var parts = stops.Select((s, i) => $"{s.Colour} {(100.0 * i / Math.Max(1, n - 1)).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)}%");
        return $"linear-gradient(to right, {string.Join(", ", parts)})";
    }

    /// <summary>A renderer legend in the screens' format, keeping the teaching text and the per-class meanings.</summary>
    public static Legend FromExternalLegend(ExternalLegend ext, Legend? fallback)
    {
        var about = ext.Note ?? fallback?.About ?? "";
        static string? Words(string? w) => string.IsNullOrEmpty(w) ? null : w;
        if (ext.Kind == "continuous")
        {
            return new RampLegend(ext.Title, ext.Units, about,
                [.. ext.Entries.Select(e => new LegendStop(e.Colour, e.Label, Words(e.Words)))],
                string.IsNullOrEmpty(ext.Gradient) ? null : ext.Gradient,
                ext.NoData is { } nd ? [new LegendStop(nd.Colour, nd.Label)] : null);
        }

        List<LegendStop> classes;
        if (ext.Kind == "cyclic")
        {
            classes = [.. ext.Entries.Select(e => new LegendStop(e.Colour, e.Label, Words(e.Words)))];
        }
        else
        {
            var notes = fallback is ClassesLegend c && c.Classes.Count == ext.Entries.Count ? c.Classes.Select(x => x.Note).ToArray() : [];
            classes = [.. ext.Entries.Select((e, i) => new LegendStop(e.Colour, e.Label, Words(e.Words), Words(i < notes.Length ? notes[i] ?? e.Words : e.Words)))];
        }

        if (ext.NoData is { } none) classes.Add(new LegendStop(none.Colour, none.Label));
        return new ClassesLegend(ext.Title, ext.Units, about, classes);
    }

    /// <summary>The legend of a heat map: the renderer's when it gave one, else the screens' own. Null for "none".</summary>
    public static Legend? OverlayLegend(string overlay, ExternalLegend? ext)
    {
        var own = LegendFor(overlay);
        return ext is not null && overlay != "none" ? FromExternalLegend(OwnWords(overlay, ext), own) : own;
    }

    /// <summary>
    /// The renderer still has the TypeScript words for the two kinds of SafetyWords: its colours and limits are kept, its words are not.
    /// </summary>
    private static ExternalLegend OwnWords(string overlay, ExternalLegend ext)
    {
        var words = SafetyWords.Current;
        if (overlay == "landform") return ext with { Note = words.LandformAbout };
        if (overlay != "intensity") return ext;
        var table = words.Intensity with
        {
            Classes = [.. ext.Entries.Select(e => new IntensityClass(e.Value ?? 0, e.Colour, ""))],
        };
        return ext with { Note = words.Intensity.MapNote, Entries = [.. ext.Entries.Select((e, i) => e with { Label = table.Range(i), Words = null })] };
    }

    /// <summary>The plain words of a class or stop: its own gloss, else the meaning note of a class.</summary>
    public static string StopWords(LegendStop s) => s.Words ?? s.Note ?? "";
}
