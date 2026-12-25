// What the layers, wind and air panels add to LayerState (LayerState.cs): the partial change that is remembered and sent to
// the map, with the TypeScript's words for every key, and the wind-height rules of src/render/layers.ts.
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fs.App.Screens.Sim;

/// <summary>A partial LayerState: what one choice changes (and what is remembered of it). A key left null is not touched.</summary>
public sealed record LayerChange
{
    public string? Overlay { get; init; }
    public double? OverlayOpacity { get; init; }
    public double? IsochroneMinutes { get; init; }
    public bool? Vegetation { get; init; }
    public bool? Imagery { get; init; }
    public bool? Flames { get; init; }
    public bool? Smoke { get; init; }
    public bool? Embers { get; init; }
    /// <summary>"off", "surface" or "volume".</summary>
    public string? Wind { get; init; }
    public bool? WindGlyphs { get; init; }
    /// <summary>"felt", "fire" or metres above the ground as digits.</summary>
    [JsonConverter(typeof(WindHeightConverter))]
    public string? WindHeight { get; init; }
    [JsonConverter(typeof(CrossSectionConverter))]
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
    public bool IsEmpty => this == new LayerChange();

    /// <summary>Every key of a state (Reset layers).</summary>
    public static LayerChange Of(LayerState s) => new()
    {
        Overlay = s.OverlayWord, OverlayOpacity = s.OverlayOpacity, IsochroneMinutes = s.IsochroneMinutes, Vegetation = s.Vegetation,
        Imagery = s.Imagery, Flames = s.Flames, Smoke = s.Smoke, Embers = s.Embers, Wind = s.WindWord, WindGlyphs = s.WindGlyphs,
        WindHeight = s.HeightWord, CrossSection = s.CrossSection, InsightMarkers = s.InsightMarkers, VerticalExaggeration = s.VerticalExaggeration,
        Legend = s.Legend, Roads = s.Roads, FireTrails = s.FireTrails, Homes = s.Homes, Zones = s.Zones, PlaceNames = s.PlaceNames,
        Understorey = s.Understorey, CanopyStyle = s.CanopyStyle, CanopyCode = s.CanopyCode, WindSway = s.WindSway, SoloHeat = s.SoloHeat,
    };

    /// <summary>The state with this change. A word that names no overlay or streak kind changes nothing.</summary>
    public LayerState Apply(LayerState s) => s with
    {
        Overlay = LayerWords.Parse(Overlay, s.Overlay),
        OverlayOpacity = OverlayOpacity ?? s.OverlayOpacity,
        IsochroneMinutes = IsochroneMinutes ?? s.IsochroneMinutes,
        Vegetation = Vegetation ?? s.Vegetation,
        Imagery = Imagery ?? s.Imagery,
        Flames = Flames ?? s.Flames,
        Smoke = Smoke ?? s.Smoke,
        Embers = Embers ?? s.Embers,
        Wind = LayerWords.Parse(Wind, s.Wind),
        WindGlyphs = WindGlyphs ?? s.WindGlyphs,
        WindHeight = WindHeight is null ? s.WindHeight : WindHeights.Value(WindHeight),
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

/// <summary>The TypeScript's words for the values of a LayerState.</summary>
public static class LayerWords
{
    extension(LayerState s)
    {
        public string OverlayWord => Layers.Word(s.Overlay);
        public string WindWord => Layers.Word(s.Wind);
        public string HeightWord => s.WindHeight as string ?? Convert.ToString(s.WindHeight, CultureInfo.InvariantCulture)!;
    }

    public static T Parse<T>(string? word, T fallback)
        where T : struct, Enum =>
        word is { Length: > 0 } && char.IsAsciiLetter(word[0]) && Enum.TryParse<T>(word, ignoreCase: true, out var value) ? value : fallback;
}

/// <summary>The wind heights of the arrows (src/render/wind/glyphTypes.ts) and the rules of src/render/layers.ts.</summary>
public static class WindHeights
{
    public static readonly IReadOnlyList<string> All = ["felt", "fire", "50", "100", "300", "1000", "2000"];

    /// <summary>LayerState.WindHeight of a word: a number of metres is held as a number.</summary>
    public static object Value(string word) => double.TryParse(word, CultureInfo.InvariantCulture, out var metres) ? metres : word;

    /// <summary>The height the Wind speed map follows: the arrows' height while they are on, else the 10 m wind.</summary>
    public static string MapHeight(LayerState l) => l.WindGlyphs ? l.HeightWord : "fire";

    /// <summary>The height really drawn: "felt" needs the snapshot's fire wind, else the 10 m wind is shown.</summary>
    public static string Shown(string h, bool haveFelt) => h == "felt" && !haveFelt ? "fire" : h;

    /// <summary>A numeric height reads the picture's 3-D wind; without one the Wind speed map is empty.</summary>
    public static bool MapNoData(string h, bool hasAirWind) => h is not ("felt" or "fire") && !hasAirWind;
}

/// <summary>"felt" and "fire" are strings on the wire, a height in metres is a number.</summary>
public sealed class WindHeightConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Number ? reader.GetDouble().ToString(CultureInfo.InvariantCulture) : reader.GetString();

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        if (double.TryParse(value, CultureInfo.InvariantCulture, out var n)) writer.WriteNumberValue(n);
        else writer.WriteStringValue(value);
    }
}

/// <summary>A cross-section as CrossSection.ToWire writes it (its points are [x, y]).</summary>
public sealed class CrossSectionConverter : JsonConverter<CrossSection>
{
    public override CrossSection Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var o = JsonElement.ParseValue(ref reader);
        return new CrossSection
        {
            Enabled = o.TryGetProperty("enabled", out var enabled) && enabled.ValueKind == JsonValueKind.True,
            Azimuth = o.TryGetProperty("azimuth", out var azimuth) && azimuth.ValueKind == JsonValueKind.Number ? azimuth.GetDouble() : 0,
            Centre = Point(o, "centre") ?? default,
            A = Point(o, "a"),
            B = Point(o, "b"),
            Preset = Text(o, "preset"),
            Field = Text(o, "field"),
        };
    }

    public override void Write(Utf8JsonWriter writer, CrossSection value, JsonSerializerOptions options) => JsonSerializer.Serialize(writer, value.ToWire(), options);

    private static string? Text(JsonElement o, string key) => o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static (double X, double Y)? Point(JsonElement o, string key) =>
        o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() == 2 ? (v[0].GetDouble(), v[1].GetDouble()) : null;
}
