// Display options of the map (LayerState of src/render/layers.ts, the parts of layerCatalog.ts the simulation screen uses).
namespace Fs.App.Screens.Sim;

public enum OverlayKind
{
    None, Arrival, Ros, Intensity, Driver, Moisture, FuelLoad, FuelType, TimeSinceFire, Slope, Aspect, Insolation,
    Vls, Attach, Trench, Dmz, Landing,
    Elevation, Landform, CanopyHeight, CanopyCover, ElevatedHazard, ElevatedHeight, SurfaceHazard, NearSurfaceHazard, BarkHazard, GrassCuring,
    FireHistoryKind, HomeDensity, RoadAccess, WindSpeed,
}

public enum WindParticles { Off, Surface, Volume }

public sealed record CrossSection
{
    public bool Enabled { get; init; }
    public double Azimuth { get; init; }
    public (double X, double Y) Centre { get; init; }
    public (double X, double Y)? A { get; init; }
    public (double X, double Y)? B { get; init; }
    public string? Preset { get; init; }
    /// <summary>"speed", "theta" and so on; null keeps the curtain's own colouring.</summary>
    public string? Field { get; init; }

    public Dictionary<string, object?> ToWire()
    {
        var o = new Dictionary<string, object?> { ["enabled"] = Enabled, ["azimuth"] = Azimuth, ["centre"] = new[] { Centre.X, Centre.Y } };
        // The view merges a change into the section it holds, so an end left out would keep the old one: a dropped line says null.
        o["a"] = A is { } a ? new[] { a.X, a.Y } : null;
        o["b"] = B is { } b ? new[] { b.X, b.Y } : null;
        o["preset"] = Preset;
        if (Field is not null) o["field"] = Field;
        return o;
    }
}

public sealed record LayerState
{
    public OverlayKind Overlay { get; init; } = OverlayKind.None;
    public double OverlayOpacity { get; init; } = 0.7;
    public double IsochroneMinutes { get; init; } = 30;
    public bool Vegetation { get; init; } = true;
    public bool Imagery { get; init; } = true;
    public bool Flames { get; init; } = true;
    public bool Smoke { get; init; } = true;
    public bool Embers { get; init; } = true;
    public WindParticles Wind { get; init; } = WindParticles.Surface;
    public bool WindGlyphs { get; init; }
    /// <summary>"felt", "fire" or a number of metres above the ground.</summary>
    public object WindHeight { get; init; } = "felt";
    public CrossSection CrossSection { get; init; } = new();
    public bool InsightMarkers { get; init; } = true;
    public double VerticalExaggeration { get; init; } = 1;
    public bool Legend { get; init; } = true;
    public bool Roads { get; init; } = true;
    public bool FireTrails { get; init; } = true;
    public bool Homes { get; init; }
    public bool Zones { get; init; }
    public bool PlaceNames { get; init; } = true;
    public bool Understorey { get; init; } = true;
    public string CanopyStyle { get; init; } = "natural";
    public string CanopyCode { get; init; } = "height";
    public bool WindSway { get; init; } = true;
    public bool SoloHeat { get; init; } = true;
}

public static class Layers
{
    /// <summary>The wire name of an enum of the map: the TypeScript string.</summary>
    public static string Word<T>(T value)
        where T : struct, Enum
    {
        var s = value.ToString();
        return char.ToLowerInvariant(s[0]) + s[1..];
    }

    /// <summary>The keys that changed, as the map's <c>setLayers</c> takes them; all keys when <paramref name="prev"/> is null.</summary>
    public static Dictionary<string, object?> Wire(LayerState next, LayerState? prev = null)
    {
        var o = new Dictionary<string, object?>();

        void Put<T>(string key, Func<LayerState, T> pick, Func<T, object?>? wire = null)
        {
            var v = pick(next);
            if (prev is null || !Equals(v, pick(prev))) o[key] = wire is null ? v : wire(v);
        }

        Put("overlay", l => l.Overlay, v => Word(v));
        Put("overlayOpacity", l => l.OverlayOpacity);
        Put("isochroneMinutes", l => l.IsochroneMinutes);
        Put("vegetation", l => l.Vegetation);
        Put("imagery", l => l.Imagery);
        Put("flames", l => l.Flames);
        Put("smoke", l => l.Smoke);
        Put("embers", l => l.Embers);
        Put("wind", l => l.Wind, v => Word(v));
        Put("windGlyphs", l => l.WindGlyphs);
        Put("windHeight", l => l.WindHeight);
        Put("crossSection", l => l.CrossSection, v => v.ToWire());
        Put("insightMarkers", l => l.InsightMarkers);
        Put("verticalExaggeration", l => l.VerticalExaggeration);
        Put("legend", l => l.Legend);
        Put("roads", l => l.Roads);
        Put("fireTrails", l => l.FireTrails);
        Put("homes", l => l.Homes);
        Put("zones", l => l.Zones);
        Put("placeNames", l => l.PlaceNames);
        Put("understorey", l => l.Understorey);
        Put("canopyStyle", l => l.CanopyStyle);
        Put("canopyCode", l => l.CanopyCode);
        Put("windSway", l => l.WindSway);
        Put("soloHeat", l => l.SoloHeat);
        return o;
    }

    /// <summary>Switch a scene layer by its key (sceneLayerPatch); an unknown key or a setting changes nothing.</summary>
    public static LayerState SwitchScene(LayerState s, string key, bool on) => key switch
    {
        "vegetation" => s with { Vegetation = on },
        "imagery" => s with { Imagery = on },
        "flames" => s with { Flames = on },
        "smoke" => s with { Smoke = on },
        "embers" => s with { Embers = on },
        "wind" => s with { Wind = on ? (s.Wind == WindParticles.Off ? WindParticles.Surface : s.Wind) : WindParticles.Off },
        "windGlyphs" => s with { WindGlyphs = on },
        "crossSection" => s with { CrossSection = s.CrossSection with { Enabled = on } },
        "insightMarkers" => s with { InsightMarkers = on },
        "roads" => s with { Roads = on },
        "fireTrails" => s with { FireTrails = on },
        "homes" => s with { Homes = on },
        "zones" => s with { Zones = on },
        "placeNames" => s with { PlaceNames = on },
        "understorey" => s with { Understorey = on },
        _ => s,
    };

    private static readonly IReadOnlyDictionary<OverlayKind, string> Titles = new Dictionary<OverlayKind, string>
    {
        [OverlayKind.Elevation] = "Ground height", [OverlayKind.Slope] = "Slope steepness", [OverlayKind.Aspect] = "Which way slopes face",
        [OverlayKind.Landform] = "Ridges and gullies", [OverlayKind.Insolation] = "Sun on the slope", [OverlayKind.CanopyHeight] = "Tree height",
        [OverlayKind.CanopyCover] = "Tree cover", [OverlayKind.ElevatedHazard] = "Shrub fire hazard", [OverlayKind.SurfaceHazard] = "Leaf litter hazard",
        [OverlayKind.NearSurfaceHazard] = "Grass and low shrubs", [OverlayKind.BarkHazard] = "Bark (ember) hazard",
        [OverlayKind.GrassCuring] = "Grass dryness (curing)", [OverlayKind.FuelType] = "Fuel type", [OverlayKind.FuelLoad] = "Fuel amount (load)",
        [OverlayKind.TimeSinceFire] = "Years since last fire", [OverlayKind.FireHistoryKind] = "Wildfire or planned burn",
        [OverlayKind.Arrival] = "Fire arrival time", [OverlayKind.Ros] = "Rate of spread", [OverlayKind.Intensity] = "Fire intensity",
        [OverlayKind.Driver] = "Why it spread", [OverlayKind.Moisture] = "Dead fuel moisture", [OverlayKind.WindSpeed] = "Wind speed",
        [OverlayKind.Landing] = "Ember landings", [OverlayKind.Trench] = "Gullies and chimneys", [OverlayKind.Attach] = "Flame attachment",
        [OverlayKind.Vls] = "Sideways runs (VLS)", [OverlayKind.Dmz] = "Dead man zone",
    };

    /// <summary>The title of the heat layer of an overlay, else the overlay's word.</summary>
    public static string OverlayTitle(OverlayKind overlay) => Titles.TryGetValue(overlay, out var t) ? t : Word(overlay);
}
