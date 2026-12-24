// Plain-language labels used across the screens. From src/ui/labels.ts.
namespace Fs.App;

public enum BuildStepState { Done, Active, Pending }

/// <summary>Where the bytes of a data set mostly came from: "live", "saved", "bundled" or "none".</summary>
public sealed record Arrival(string Id, string Title, string Origin, string Size, double Bytes, int Requests, bool Failed);

public static class Labels
{
    public static readonly IReadOnlyDictionary<FuelType, string> FUEL_LABELS = new Dictionary<FuelType, string>
    {
        [FuelType.NonFuel] = "Rock / cleared",
        [FuelType.Water] = "Water",
        [FuelType.Grassland] = "Grassland",
        [FuelType.GrassyWoodland] = "Grassy woodland",
        [FuelType.DryForestShrubby] = "Dry forest (shrubby)",
        [FuelType.DryForestGrassy] = "Dry forest (grassy)",
        [FuelType.WetForest] = "Wet forest",
        [FuelType.Rainforest] = "Rainforest",
        [FuelType.Heath] = "Heath",
        [FuelType.AlpineHeathGrass] = "Alpine heath / grass",
        [FuelType.SnowGumWoodland] = "Snow gum woodland",
        [FuelType.PinePlantation] = "Pine plantation",
        [FuelType.Urban] = "Urban",
    };

    public static readonly IReadOnlyDictionary<SpreadDriver, string> DRIVER_LABELS = new Dictionary<SpreadDriver, string>
    {
        [SpreadDriver.None] = "Not burnt",
        [SpreadDriver.Wind] = "Wind",
        [SpreadDriver.Slope] = "Slope",
        [SpreadDriver.WindAndSlope] = "Wind + slope",
        [SpreadDriver.Fuel] = "Heavy fuel",
        [SpreadDriver.DryFuel] = "Dry fuel",
        [SpreadDriver.Spotting] = "Spotting",
        [SpreadDriver.LateralVorticity] = "Lee-slope sideways run (VLS)",
        [SpreadDriver.Eruptive] = "Eruptive / chimney",
        [SpreadDriver.FireInducedWind] = "Fire-induced wind",
        [SpreadDriver.Backing] = "Backing / flanking",
        [SpreadDriver.Junction] = "Junction zone",
    };

    public static readonly IReadOnlyDictionary<Landform, string> LANDFORM_LABELS = new Dictionary<Landform, string>
    {
        [Landform.Flat] = "Flat ground",
        [Landform.Ridge] = "Ridge top",
        [Landform.Spur] = "Spur",
        [Landform.UpperSlope] = "Upper slope",
        [Landform.MidSlope] = "Mid slope",
        [Landform.LowerSlope] = "Lower slope",
        [Landform.Gully] = "Gully",
        [Landform.ValleyFloor] = "Valley floor",
        [Landform.Saddle] = "Saddle",
        [Landform.Peak] = "Peak",
        [Landform.Cliff] = "Cliff",
    };

    public static readonly IReadOnlyDictionary<InsightSeverity, string> SEVERITY_LABELS = new Dictionary<InsightSeverity, string>
    {
        [InsightSeverity.Danger] = "Danger",
        [InsightSeverity.Watch] = "Watch out",
        [InsightSeverity.Info] = "Insight",
    };

    public static readonly IReadOnlyList<(string Step, string Label)> BUILD_STEPS =
    [
        ("terrain", "Terrain (elevation, slope, gullies)"),
        ("canopy", "Tree canopy height"),
        ("vegetation", "Vegetation map"),
        ("fireHistory", "Fire history"),
        ("weather", "Weather"),
        ("drought", "Drought (rain history)"),
        ("fuel", "Fuel model"),
        ("places", "Roads, homes and place names"),
        ("done", "Ready"),
    ];

    /// <summary>The rows' states for a progress event; reached is the previous result's (-1 at the start).</summary>
    public static (BuildStepState[] States, int Reached) BuildStepStates(string step, int reached = -1)
    {
        var i = -1;
        for (var k = 0; k < BUILD_STEPS.Count; k++)
            if (BUILD_STEPS[k].Step == step) { i = k; break; }
        var cur = step == "done" ? BUILD_STEPS.Count - 1 : Math.Max(reached, i);
        var states = BUILD_STEPS.Select((_, k) => step == "done" || k < cur ? BuildStepState.Done : k == cur ? BuildStepState.Active : BuildStepState.Pending).ToArray();
        return (states, cur);
    }

    public static string Capitalise(string s) => s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..] : s;

    public static readonly IReadOnlyDictionary<string, string> DATASET_TITLES = new Dictionary<string, string>
    {
        ["terrain"] = "Ground height",
        ["imagery"] = "Aerial photo",
        ["vegetation-svtm"] = "Vegetation map",
        ["canopy-height"] = "Tree canopy height",
        ["fire-history"] = "Fire history",
        ["weather"] = "Weather",
        ["upper-air"] = "Upper-air profile",
        ["drought-history"] = "Rainfall history and drought",
        ["roads"] = "Roads and tracks",
        ["fire-trails"] = "Fire trails",
        ["homes"] = "Homes (address points)",
        ["zones"] = "Residential and built-up zones",
        ["place-names"] = "Place names",
        ["context-file"] = "Map file of roads, homes and names",
        ["fuel-derived"] = "Fuel map",
        ["fuel-moisture"] = "Fuel moisture at the start",
        ["user-edits"] = "Your input",
        ["bundled-site"] = "Bundled demo site",
        ["area-pack"] = "Saved area pack",
    };

    public static string DatasetTitle(string id) =>
        DATASET_TITLES.TryGetValue(id, out var t) ? t : Capitalise(System.Text.RegularExpressions.Regex.Replace(id, "[-_]+", " "));

    private static readonly Dictionary<string, string> DatasetIdIcons = new()
    {
        ["roads"] = "road", ["fire-trails"] = "route", ["homes"] = "home", ["zones"] = "polygon", ["place-names"] = "text",
        ["context-file"] = "road", ["upper-air"] = "cloud", ["drought-history"] = "droplet", ["bundled-site"] = "database",
        ["area-pack"] = "download", ["fuel-moisture"] = "droplet", ["user-edits"] = "edit",
    };

    private static readonly Dictionary<string, string> DatasetRoleIcons = new()
    {
        ["terrain"] = "terrain", ["imagery"] = "image", ["vegetation"] = "leaf", ["canopy"] = "tree", ["fuel"] = "flame",
        ["fireHistory"] = "history", ["weather"] = "thermometer", ["upperAir"] = "cloud", ["context"] = "map",
        ["derived"] = "tune", ["user"] = "edit", ["bundle"] = "database", ["pack"] = "download",
    };

    private static readonly Dictionary<string, string> TagRole = new()
    {
        ["terrain"] = "terrain", ["imagery"] = "imagery", ["vegetation-svtm"] = "vegetation", ["canopy-height"] = "canopy",
        ["fire-history"] = "fireHistory", ["weather"] = "weather", ["fuel-derived"] = "fuel",
    };

    public static string DatasetIcon(string id, string? role = null)
    {
        if (DatasetIdIcons.TryGetValue(id, out var icon)) return icon;
        return DatasetRoleIcons[role ?? TagRole.GetValueOrDefault(id) ?? "derived"];
    }

    public static string DatasetStep(string id, string? role = null)
    {
        string? byId = id switch
        {
            "terrain" or "imagery" => "terrain",
            "canopy-height" => "canopy",
            "vegetation-svtm" => "vegetation",
            "fire-history" => "fireHistory",
            "weather" or "upper-air" => "weather",
            "drought-history" => "drought",
            "fuel-derived" or "fuel-moisture" => "fuel",
            "context-file" => "places",
            _ => null,
        };
        if (byId is not null) return byId;
        var byRole = role switch
        {
            "terrain" or "imagery" => "terrain",
            "canopy" => "canopy",
            "vegetation" => "vegetation",
            "fireHistory" => "fireHistory",
            "weather" or "upperAir" => "weather",
            "fuel" or "derived" => "fuel",
            "context" => "places",
            _ => null,
        };
        return byRole ?? (id is "roads" or "fire-trails" or "homes" or "zones" or "place-names" ? "places" : "done");
    }

    public static Arrival ArrivalOf(BuildDatasetProgress d, Func<double, string> formatBytes)
    {
        var saved = d.CacheBytes + d.PackBytes;
        var top = Math.Max(d.NetworkBytes, Math.Max(saved, d.BundledBytes));
        var origin = top <= 0 ? "none" : top == d.BundledBytes && d.BundledBytes > 0 ? "bundled" : top == d.NetworkBytes ? "live" : "saved";
        var size = d.Bytes > 0 ? (d.NetworkUnmeasuredBytes > 0 ? "up to " : "") + formatBytes(d.Bytes) : "";
        return new Arrival(d.Id, DatasetTitle(d.Id), origin, size, d.Bytes, d.Requests, d.Requests > 0 && d.Failures >= d.Requests && d.Bytes <= 0);
    }
}
