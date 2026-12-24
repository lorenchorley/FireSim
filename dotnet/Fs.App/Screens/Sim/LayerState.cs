// The display options of the map, as the screens hold them. From src/render/layers.ts (LayerState, DEFAULT_LAYERS and
// the wind-height rules). The names on the wire are those of the TypeScript: SceneView.SetLayers takes them as they are.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fs.App.Screens.Sim;

public sealed record CrossSection
{
    public bool Enabled { get; init; }
    /// <summary>Degrees of the section line through Centre.</summary>
    public double Azimuth { get; init; }
    public double[] Centre { get; init; } = [0, 0];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double[]? A { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double[]? B { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Preset { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Field { get; init; }

    public bool Equals(CrossSection? o) => o is not null && Enabled == o.Enabled && Azimuth == o.Azimuth && SamePoint(Centre, o.Centre)
        && SamePoint(A, o.A) && SamePoint(B, o.B) && Preset == o.Preset && Field == o.Field;

    public override int GetHashCode() => HashCode.Combine(Enabled, Azimuth, Preset, Field);

    internal static bool SamePoint(double[]? p, double[]? q) => p == q || (p is not null && q is not null && p[0] == q[0] && p[1] == q[1]);
}

public sealed record LayerState
{
    public string Overlay { get; init; } = "none";
    public double OverlayOpacity { get; init; } = 0.7;
    public int IsochroneMinutes { get; init; } = 30;
    public bool Vegetation { get; init; } = true;
    public bool Imagery { get; init; } = true;
    public bool Flames { get; init; } = true;
    public bool Smoke { get; init; } = true;
    public bool Embers { get; init; } = true;
    /// <summary>"off", "surface" or "volume".</summary>
    public string Wind { get; init; } = "surface";
    public bool WindGlyphs { get; init; }
    /// <summary>"felt", "fire" or metres above the ground as digits.</summary>
    [JsonConverter(typeof(WindHeightConverter))]
    public string WindHeight { get; init; } = "felt";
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

/// <summary>A partial LayerState: what one choice changes (and what is remembered of it). A key left null is not touched.</summary>
public sealed record LayerPatch
{
    public string? Overlay { get; init; }
    public double? OverlayOpacity { get; init; }
    public int? IsochroneMinutes { get; init; }
    public bool? Vegetation { get; init; }
    public bool? Imagery { get; init; }
    public bool? Flames { get; init; }
    public bool? Smoke { get; init; }
    public bool? Embers { get; init; }
    public string? Wind { get; init; }
    public bool? WindGlyphs { get; init; }
    [JsonConverter(typeof(WindHeightConverter))]
    public string? WindHeight { get; init; }
    public CrossSection? CrossSection { get; init; }
    public bool? InsightMarkers { get; init; }
    public double? VerticalExaggeration { get; init; }
    public bool? Legend { get; init; }
    public bool? Roads { get; init; }
    public bool? FireTrails { get; init; }
    public bool? Homes { get; init; }
    public bool? Zones { get; init; }
    public bool? PlaceNames { get; init; }
    public bool? Understorey { get; init; }
    public string? CanopyStyle { get; init; }
    public string? CanopyCode { get; init; }
    public bool? WindSway { get; init; }
    public bool? SoloHeat { get; init; }

    [JsonIgnore]
    public bool IsEmpty => this == new LayerPatch();

    /// <summary>Every key of a state (Reset layers).</summary>
    public static LayerPatch Of(LayerState s) => new()
    {
        Overlay = s.Overlay, OverlayOpacity = s.OverlayOpacity, IsochroneMinutes = s.IsochroneMinutes, Vegetation = s.Vegetation,
        Imagery = s.Imagery, Flames = s.Flames, Smoke = s.Smoke, Embers = s.Embers, Wind = s.Wind, WindGlyphs = s.WindGlyphs,
        WindHeight = s.WindHeight, CrossSection = s.CrossSection, InsightMarkers = s.InsightMarkers, VerticalExaggeration = s.VerticalExaggeration,
        Legend = s.Legend, Roads = s.Roads, FireTrails = s.FireTrails, Homes = s.Homes, Zones = s.Zones, PlaceNames = s.PlaceNames,
        Understorey = s.Understorey, CanopyStyle = s.CanopyStyle, CanopyCode = s.CanopyCode, WindSway = s.WindSway, SoloHeat = s.SoloHeat,
    };

    public LayerState Apply(LayerState s) => s with
    {
        Overlay = Overlay ?? s.Overlay,
        OverlayOpacity = OverlayOpacity ?? s.OverlayOpacity,
        IsochroneMinutes = IsochroneMinutes ?? s.IsochroneMinutes,
        Vegetation = Vegetation ?? s.Vegetation,
        Imagery = Imagery ?? s.Imagery,
        Flames = Flames ?? s.Flames,
        Smoke = Smoke ?? s.Smoke,
        Embers = Embers ?? s.Embers,
        Wind = Wind ?? s.Wind,
        WindGlyphs = WindGlyphs ?? s.WindGlyphs,
        WindHeight = WindHeight ?? s.WindHeight,
        CrossSection = CrossSection ?? s.CrossSection,
        InsightMarkers = InsightMarkers ?? s.InsightMarkers,
        VerticalExaggeration = VerticalExaggeration ?? s.VerticalExaggeration,
        Legend = Legend ?? s.Legend,
        Roads = Roads ?? s.Roads,
        FireTrails = FireTrails ?? s.FireTrails,
        Homes = Homes ?? s.Homes,
        Zones = Zones ?? s.Zones,
        PlaceNames = PlaceNames ?? s.PlaceNames,
        Understorey = Understorey ?? s.Understorey,
        CanopyStyle = CanopyStyle ?? s.CanopyStyle,
        CanopyCode = CanopyCode ?? s.CanopyCode,
        WindSway = WindSway ?? s.WindSway,
        SoloHeat = SoloHeat ?? s.SoloHeat,
    };
}

/// <summary>The wind heights of the arrows (src/render/wind/glyphTypes.ts) and the rules of src/render/layers.ts.</summary>
public static class WindHeights
{
    public static readonly IReadOnlyList<string> All = ["felt", "fire", "50", "100", "300", "1000", "2000"];

    /// <summary>The height the Wind speed map follows: the arrows' height while they are on, else the 10 m wind.</summary>
    public static string MapHeight(LayerState l) => l.WindGlyphs ? l.WindHeight : "fire";

    /// <summary>The height really drawn: "felt" needs the snapshot's fire wind, else the 10 m wind is shown.</summary>
    public static string Shown(string h, bool haveFelt) => h == "felt" && !haveFelt ? "fire" : h;

    /// <summary>A numeric height reads the picture's 3-D wind; without one the Wind speed map is empty.</summary>
    public static bool MapNoData(string h, bool hasAirWind) => h is not ("felt" or "fire") && !hasAirWind;
}

/// <summary>"felt" and "fire" are strings on the wire, a height in metres is a number.</summary>
public sealed class WindHeightConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Number ? reader.GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture) : reader.GetString();

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        if (double.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out var n)) writer.WriteNumberValue(n);
        else writer.WriteStringValue(value);
    }
}
