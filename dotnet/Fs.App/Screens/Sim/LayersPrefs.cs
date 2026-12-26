// The user's layer choices, remembered between runs: only what was set in the panel is stored, never a default.
// From src/ui/screens/sim/layersPrefs.ts (same key, same record).
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fs.App.Screens.Sim;

public sealed record LayerPrefs
{
    public int V { get; init; } = LayersPrefs.Version;
    public LayerChange Layers { get; init; } = new();
    /// <summary>Map type "Plain" (a view setting, not a LayerState key).</summary>
    public bool? PlainGround { get; init; }
    public string? NightLook { get; init; }
    /// <summary>Heat-map groups the user opened (true) or closed (false).</summary>
    public IReadOnlyDictionary<string, bool>? Groups { get; init; }
}

public sealed class LayersPrefs(Prefs prefs)
{
    public const string Key = "layers";
    public const int Version = 1;

    private static readonly string[] BoolKeys =
        ["imagery", "vegetation", "understorey", "flames", "smoke", "embers", "windGlyphs", "insightMarkers", "roads", "fireTrails", "homes", "zones", "placeNames", "windSway", "soloHeat"];

    private static bool OneOf(JsonElement v, params string[] allowed) => v.ValueKind == JsonValueKind.String && allowed.Contains(v.GetString());

    /// <summary>Keep only well-formed values (an old or damaged record never breaks the start of a run).</summary>
    public static LayerPrefs Sanitize(JsonElement? raw)
    {
        if (raw is not { ValueKind: JsonValueKind.Object } r) return new();
        if (!r.TryGetProperty("v", out var v) || v.ValueKind != JsonValueKind.Number || v.GetDouble() != Version) return new();
        var layers = new JsonObject();
        if (r.TryGetProperty("layers", out var src) && src.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in src.EnumerateObject())
            {
                var (k, x) = (p.Name, p.Value);
                var number = x.ValueKind == JsonValueKind.Number ? x.GetDouble() : double.NaN;
                if (BoolKeys.Contains(k))
                {
                    if (x.ValueKind is JsonValueKind.True or JsonValueKind.False) layers[k] = x.GetBoolean();
                }
                else if (k == "overlay")
                {
                    if (x.ValueKind == JsonValueKind.String && (x.GetString() == "none" || Legends.LegendFor(x.GetString()!) is not null)) layers[k] = x.GetString();
                }
                else if (k == "wind")
                {
                    if (OneOf(x, "off", "surface", "volume")) layers[k] = x.GetString();
                }
                else if (k == "windHeight")
                {
                    if (OneOf(x, "felt", "fire")) layers[k] = x.GetString();
                    else if (WindHeights.All.Contains(number.ToString(System.Globalization.CultureInfo.InvariantCulture))) layers[k] = number;
                }
                else if (k == "canopyStyle")
                {
                    if (OneOf(x, "natural", "simple", "coded")) layers[k] = x.GetString();
                }
                else if (k == "canopyCode")
                {
                    if (OneOf(x, "height", "cover", "bark", "understorey")) layers[k] = x.GetString();
                }
                else if (k == "overlayOpacity")
                {
                    if (double.IsFinite(number)) layers[k] = Math.Min(1, Math.Max(0.2, number));
                }
                else if (k == "isochroneMinutes")
                {
                    if (number is 0 or 15 or 30 or 60) layers[k] = (int)number;
                }
                else if (k == "verticalExaggeration")
                {
                    if (double.IsFinite(number)) layers[k] = Math.Min(3, Math.Max(1, number));
                }
            }
        }

        Dictionary<string, bool>? groups = null;
        if (r.TryGetProperty("groups", out var g) && g.ValueKind == JsonValueKind.Object)
        {
            groups = [];
            foreach (var p in g.EnumerateObject())
                if (p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False && p.Name.Length < 64) groups[p.Name] = p.Value.GetBoolean();
        }

        var look = r.TryGetProperty("nightLook", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
        return new()
        {
            Layers = layers.Deserialize<LayerChange>(Prefs.Json)!,
            PlainGround = r.TryGetProperty("plainGround", out var pg) && pg.ValueKind is JsonValueKind.True or JsonValueKind.False ? pg.GetBoolean() : null,
            NightLook = LayersModel.IsNightLook(look) ? look : null,
            Groups = groups,
        };
    }

    public LayerPrefs Load() => Sanitize(prefs.GetPref<JsonElement?>(Key, null));

    private static JsonObject Object(LayerChange p) => JsonSerializer.SerializeToNode(p, Prefs.Json)!.AsObject();

    /// <summary>Merge a choice into the remembered ones and save.</summary>
    public void Remember(LayerChange? layers = null, bool? plainGround = null, string? nightLook = null, IReadOnlyDictionary<string, bool>? groups = null)
    {
        var cur = Load();
        var merged = Object(cur.Layers);
        if (layers is not null)
        {
            foreach (var (k, v) in Object(layers)) merged[k] = v?.DeepClone();
        }

        var allGroups = new Dictionary<string, bool>(cur.Groups ?? new Dictionary<string, bool>());
        foreach (var (k, v) in groups ?? new Dictionary<string, bool>()) allGroups[k] = v;
        var next = new JsonObject
        {
            ["v"] = Version,
            ["layers"] = merged,
            ["groups"] = JsonSerializer.SerializeToNode(allGroups, Prefs.Json),
        };
        if ((plainGround ?? cur.PlainGround) is { } plain) next["plainGround"] = plain;
        if ((nightLook ?? cur.NightLook) is { } look) next["nightLook"] = look;
        var clean = Sanitize(JsonSerializer.SerializeToElement(next, Prefs.Json));
        var record = new JsonObject
        {
            ["v"] = Version,
            ["layers"] = Object(clean.Layers),
            ["groups"] = JsonSerializer.SerializeToNode(clean.Groups, Prefs.Json),
        };
        if (clean.PlainGround is { } p2) record["plainGround"] = p2;
        if (clean.NightLook is { } l2) record["nightLook"] = l2;
        prefs.SetPref(Key, record);
    }

    /// <summary>Forget every remembered choice (Reset layers).</summary>
    public void Forget() => prefs.SetPref<object?>(Key, null);

    /// <summary>The device's starting layers: the performance mode's smoke and canopy, the photo where there is one, and the trees' sway only where it is affordable.</summary>
    /// <param name="start">On a phone: the parts that Settings, Performance draws. They stand in for the performance mode's.</param>
    public static LayerState Defaults(PerformanceMode performance, string? renderQuality, bool hasImagery, StartLayers? start = null)
    {
        var p = SettingsModel.PerformanceProfileOf(performance);
        var d = new LayerState();
        return d with
        {
            Flames = start?.Flames ?? d.Flames,
            Embers = start?.Embers ?? d.Embers,
            Smoke = start?.Smoke ?? p.Smoke,
            Vegetation = start?.Vegetation ?? p.Vegetation,
            Imagery = hasImagery,
            WindSway = d.WindSway && performance != PerformanceMode.Battery && renderQuality != "low",
        };
    }

    /// <summary>The remembered choices as far as they can be shown here: a heat map only if it is available now, the photo only if there is one.</summary>
    public static LayerChange RestorePatch(LayerPrefs saved, LayerCatalogData catalog, bool hasImagery)
    {
        var patch = saved.Layers;
        if (patch.Imagery == true && !hasImagery) patch = patch with { Imagery = null };
        if (patch.Overlay is { } ov && ov != "none" && catalog.Rows.FirstOrDefault(r => r.Heat?.Overlay == ov) is not { Ok: true })
            patch = patch with { Overlay = null };
        return patch;
    }
}
