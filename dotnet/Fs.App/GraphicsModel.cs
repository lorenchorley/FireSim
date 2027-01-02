// Settings, "Graphics" (a computer): which looks and which detail each quality gives, what one press changes, and what the
// measurement says. Pure functions on the list of Fs.Map/MapLooks.cs. No TypeScript behind it (docs/plans/dotnet/GRAPHICS.md).
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Fs.Map;
using Fs.Solver.Core;

namespace Fs.App;

public enum GraphicsQuality { Everything, Balanced, Light, Plain, Own }

/// <summary>What the person chose in Settings, Graphics. Saved in the settings.</summary>
public sealed record GraphicsChoice
{
    /// <summary>Null: nothing was chosen, the start value holds.</summary>
    public GraphicsQuality? Quality { get; init; }
    /// <summary>The looks of "My own" (ids, and <see cref="GraphicsModel.SMALL"/>); kept when another quality is chosen, so that the person can go back.</summary>
    public IReadOnlyList<string>? Looks { get; init; }
    /// <summary>The detail of "My own": that of the quality it was made from.</summary>
    public int Detail { get; init; } = 1;
    public bool LowerWhenSlow { get; init; } = true;
    public bool Calm { get; init; }
}

/// <summary>What the map draws with now. Chosen: false for the start value.</summary>
public sealed record GraphicsNow(GraphicsQuality Quality, string[] Looks, int Detail, bool Chosen);

/// <summary>What a look costs on this computer.</summary>
public enum LookWeight { NotMeasured, Light, Medium, Heavy }

public static class GraphicsModel
{
    /// <summary>Stands in a saved list for every small extra, also those that a later version adds.</summary>
    public const string SMALL = "small";

    // ── the limits, all in this place ──

    /// <summary>More time for one picture (ms) than the plain map. A picture has 33 ms at 30 pictures per second: light is under a tenth of that, heavy is a quarter or more.</summary>
    public const double MEDIUM_FROM_MS = 3.3;
    public const double HEAVY_FROM_MS = 8.3;
    /// <summary>"Everything" is the start value when one picture with all looks at the finest detail takes no longer than this (ms): three quarters of the 33 ms, the rest is for the screens and new pictures of the fire.</summary>
    public const double EVERYTHING_UP_TO_MS = 25;
    /// <summary>A measurement chooses the start value only with this much burning edge on the map (km). With a small fire the costly looks have little to draw. The studied demo fires have
    /// 2.5 km of edge while they are still small and 16 km or more when they are large (studies/adaptive-simulation-quality, hours 1 and 2); 5 km lies between.</summary>
    public const double FIRE_FROM_KM = 5;

    /// <summary>The detail of the looks: 0 is the finest, 3 the coarsest (bridge/looks/stepDown.ts).</summary>
    public static int DetailOf(GraphicsQuality quality) => quality switch { GraphicsQuality.Everything => 0, GraphicsQuality.Light => 2, _ => 1 };

    /// <summary>The looks of a quality that can be drawn now. "My own" has no list of its own here.</summary>
    public static string[] LooksOf(GraphicsQuality quality, IReadOnlyList<MapLook>? list = null)
    {
        var all = list ?? MapLooks.All;
        var up = quality switch { GraphicsQuality.Everything => LookFrom.Everything, GraphicsQuality.Balanced => LookFrom.Balanced, GraphicsQuality.Light => LookFrom.Light, _ => (LookFrom?)null };
        return up is null ? [] : MapLooks.Clean(all.Where(l => l.From <= up && l.Control is not (LookControl.View or LookControl.Phone)).Select(l => l.Id), all);
    }

    /// <summary>The qualities to offer: "Light" only when it draws something that "Plain" does not, "My own" only when there is one.</summary>
    public static IReadOnlyList<GraphicsQuality> Offered(GraphicsChoice choice, GraphicsQuality now, IReadOnlyList<MapLook>? list = null)
    {
        var offered = new List<GraphicsQuality> { GraphicsQuality.Everything, GraphicsQuality.Balanced };
        if (LooksOf(GraphicsQuality.Light, list).Length > 0 || now == GraphicsQuality.Light) offered.Add(GraphicsQuality.Light);
        offered.Add(GraphicsQuality.Plain);
        if (choice.Looks is not null || now == GraphicsQuality.Own) offered.Add(GraphicsQuality.Own);
        return offered;
    }

    /// <summary>The start value: "Everything" on a computer whose measured speed with enough fire allows it, otherwise "Balanced".</summary>
    public static GraphicsQuality Start(LookMeasurement? measured) =>
        measured is { EnoughFire: true, EverythingMs: <= EVERYTHING_UP_TO_MS } ? GraphicsQuality.Everything : GraphicsQuality.Balanced;

    /// <param name="older">The list of the older preference "looks", null without one. It holds as long as nothing was chosen here.</param>
    public static GraphicsNow Resolve(GraphicsChoice choice, LookMeasurement? measured, IReadOnlyList<string>? older = null, IReadOnlyList<MapLook>? list = null)
    {
        if (choice.Quality is { } q && (q != GraphicsQuality.Own || choice.Looks is not null))
            return new(q, q == GraphicsQuality.Own ? Expand(choice.Looks!, list) : LooksOf(q, list), q == GraphicsQuality.Own ? choice.Detail : DetailOf(q), true);
        if (older is not null) return new(GraphicsQuality.Own, Expand(older, list), 0, true);
        var start = Start(measured);
        return new(start, LooksOf(start, list), DetailOf(start), false);
    }

    private static string[] Expand(IEnumerable<string> ids, IReadOnlyList<MapLook>? list)
    {
        var all = list ?? MapLooks.All;
        var wanted = ids.ToHashSet();
        return MapLooks.Clean(all.Where(l => wanted.Contains(l.Id) || (l.Control == LookControl.Small && wanted.Contains(SMALL))).Select(l => l.Id), all);
    }

    // ── one press ──

    /// <summary>One switch, or all small extras with <see cref="SMALL"/>.</summary>
    public static GraphicsChoice Switch(GraphicsChoice choice, GraphicsNow now, string id, bool on, IReadOnlyList<MapLook>? list = null) =>
        Changed(choice, now, on ? [.. Wanted(choice, now, list), id] : Wanted(choice, now, list).Where(i => i != id && !(id == SMALL && Is(i, LookControl.Small, list))), list);

    /// <summary>One way to draw the flames or the smoke; null: the plain one.</summary>
    public static GraphicsChoice Style(GraphicsChoice choice, GraphicsNow now, string style, string? id, IReadOnlyList<MapLook>? list = null)
    {
        var others = (list ?? MapLooks.All).Where(l => l.Style == style).Select(l => l.Id).ToHashSet();
        return Changed(choice, now, Wanted(choice, now, list).Where(i => !others.Contains(i)).Concat(id is null ? [] : [id]), list);
    }

    /// <summary>
    /// What is drawn, and the parts that wait for a look that is off: they come back with it. Those of "My own" are the
    /// person's; any other quality has the parts of "Balanced" ready.
    /// </summary>
    private static IEnumerable<string> Wanted(GraphicsChoice choice, GraphicsNow now, IReadOnlyList<MapLook>? list)
    {
        var all = list ?? MapLooks.All;
        var source = choice.Quality == GraphicsQuality.Own && choice.Looks is not null ? choice.Looks : LooksOf(GraphicsQuality.Balanced, list);
        return now.Looks.Concat(all.Where(l => l.Control == LookControl.Part && source.Contains(l.Id) && Missing(l, now.Looks, list).Count > 0).Select(l => l.Id));
    }

    private static bool Is(string id, LookControl control, IReadOnlyList<MapLook>? list) => (list ?? MapLooks.All).Any(l => l.Id == id && l.Control == control);

    /// <summary>"My own" as soon as one switch differs; the quality again when the last difference is taken back.</summary>
    private static GraphicsChoice Changed(GraphicsChoice choice, GraphicsNow now, IEnumerable<string> ids, IReadOnlyList<MapLook>? list)
    {
        var wanted = ids.ToList();
        var looks = Expand(wanted, list);
        foreach (var q in new[] { now.Quality, GraphicsQuality.Everything, GraphicsQuality.Balanced, GraphicsQuality.Light, GraphicsQuality.Plain })
        {
            if (q != GraphicsQuality.Own && LooksOf(q, list).SequenceEqual(looks) && (looks.Length == 0 || DetailOf(q) == now.Detail)) return choice with { Quality = q };
        }

        // The small extras are kept as one word, so that a later version's belong to them too.
        var small = looks.Any(i => Is(i, LookControl.Small, list));
        var waiting = wanted.Where(i => !looks.Contains(i) && Is(i, LookControl.Part, list));
        string[] saved = [.. looks.Where(i => !Is(i, LookControl.Small, list)), .. waiting, .. small ? [SMALL] : Array.Empty<string>()];
        return choice with { Quality = GraphicsQuality.Own, Looks = saved, Detail = now.Detail };
    }

    // ── what Settings shows ──

    public static IReadOnlyList<MapLook> Shown(LookControl control, IReadOnlyList<MapLook>? list = null) => [.. (list ?? MapLooks.All).Where(l => l.Built && l.Control == control)];

    /// <summary>The parts of a look, for the switches under it. A part of two looks stands under the first.</summary>
    public static IReadOnlyList<MapLook> PartsOf(string id, IReadOnlyList<MapLook>? list = null) => [.. Shown(LookControl.Part, list).Where(l => l.Needs![0] == id)];

    /// <summary>The looks that a part needs and that are off.</summary>
    public static IReadOnlyList<MapLook> Missing(MapLook part, IReadOnlyList<string> on, IReadOnlyList<MapLook>? list = null) =>
        [.. (list ?? MapLooks.All).Where(l => part.Needs?.Contains(l.Id) == true && !on.Contains(l.Id))];

    public static LookWeight Weight(double? moreMs) => moreMs switch { null => LookWeight.NotMeasured, >= HEAVY_FROM_MS => LookWeight.Heavy, >= MEDIUM_FROM_MS => LookWeight.Medium, _ => LookWeight.Light };

    public static string WeightWord(LookWeight weight) => weight switch
    {
        LookWeight.Light => "light", LookWeight.Medium => "medium", LookWeight.Heavy => "heavy", _ => "not measured yet",
    };

    public static string GroupTitle(LookGroup group) => group switch
    {
        LookGroup.Fire => "Fire", LookGroup.Smoke => "Smoke", LookGroup.Embers => "Embers", LookGroup.Land => "Land and plants", LookGroup.Sky => "Light and sky", _ => "Camera",
    };

    /// <summary>One line for Settings when the open map lowered something by itself (PictureControl.LoweredByItself); null when it did not.</summary>
    public static string? LoweredText(IReadOnlyCollection<string>? lowered)
    {
        if (lowered is null or { Count: 0 }) return null;
        string[] what = [.. lowered.Contains("detail") ? ["the detail"] : Array.Empty<string>(), .. lowered.Contains("sharpness") ? ["the sharpness"] : Array.Empty<string>()];
        if (what.Length == 0) return "The open map is slow, also with the least detail.";
        var said = $"The open map got slow and lowered {string.Join(" and ", what)} by itself.";
        return lowered.Contains("tooSlow") ? $"{said} It is still slow with the least detail." : said;
    }

    /// <summary>The names in one line; after the first four only how many more there are.</summary>
    public static string Names(IReadOnlyList<MapLook> looks) =>
        string.Join(", ", looks.Take(4).Select((l, i) => i == 0 ? l.Name : l.Name.ToLowerInvariant())) + (looks.Count > 4 ? $" and {looks.Count - 4} more" : "");

    /// <summary>The short word of a style in its choice.</summary>
    public static string StyleWord(string id) => id switch
    {
        "g4" or "g9" => "Volume", "h5" or "h10" => "Light version", "g3" => "Layered", "g2" => "Painted", "g8" => "Soft puffs", _ => MapLooks.All.First(l => l.Id == id).Name,
    };

    // ── the saved value ──

    /// <summary>Only the well-formed fields of a saved choice.</summary>
    public static JsonObject Sanitise(JsonObject s)
    {
        var o = new JsonObject();
        if (Json.Word<GraphicsQuality>(s["quality"]) is { } q) o["quality"] = q;
        if (s["looks"] is JsonArray looks) o["looks"] = new JsonArray([.. looks.Select(Json.Text).Where(t => t is { Length: > 0 and < 20 }).Take(200).Select(t => (JsonNode)t!)]);
        if (Json.Number(s["detail"]) is { } d and >= 0 and <= 3) o["detail"] = (int)d;
        if (Json.Flag(s["lowerWhenSlow"]) is { } lower) o["lowerWhenSlow"] = lower;
        if (Json.Flag(s["calm"]) is { } calm) o["calm"] = calm;
        return o;
    }

    /// <summary>Reads one value of a saved object, null when it has another form.</summary>
    internal static class Json
    {
        public static string? Text(JsonNode? n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;
        public static bool? Flag(JsonNode? n) => n is JsonValue v ? v.GetValueKind() switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null } : null;
        public static double? Number(JsonNode? n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.Number ? double.Parse(v.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture) : null;
        /// <summary>The word of an enum as it is saved ("balanced").</summary>
        public static string? Word<T>(JsonNode? n)
            where T : struct, Enum => Text(n) is { } t && Enum.GetNames<T>().Any(name => JsonNamingPolicy.CamelCase.ConvertName(name) == t) ? t : null;
    }
}

/// <summary>One thing to measure. Its cost is its time minus that of the step <paramref name="Over"/>.</summary>
public sealed record MeasureStep(string Key, string[] Looks, string Over = LookMeasurement.PLAIN);

/// <summary>What the looks cost on one computer, measured on an open map ("Measure on this computer").</summary>
public sealed record LookMeasurement
{
    /// <summary>The graphics chip as the browser names it; null when it does not say.</summary>
    public string? Chip { get; init; }
    public string Version { get; init; } = "";
    /// <summary>One picture of the plain map (ms).</summary>
    public double PlainMs { get; init; }
    /// <summary>One picture with all looks at the finest detail (ms).</summary>
    public double? EverythingMs { get; init; }
    /// <summary>How much burning edge was on the map (km, <see cref="BurningKm"/>); null when it is not known.</summary>
    public double? FireKm { get; init; }
    /// <summary>What each look adds to a picture (ms), by its id; a part: what it adds to the looks that it needs; the small extras together under <see cref="GraphicsModel.SMALL"/>.</summary>
    public IReadOnlyDictionary<string, double> MoreMs { get; init; } = new Dictionary<string, double>();

    /// <summary>The preference. The 2: until 2026-12-26 the map drew its own pictures in between, and the times were too long.</summary>
    public const string KEY = "lookCosts2";
    public const string PLAIN = "plain";
    public const string EVERYTHING = "everything";

    /// <summary>The finest detail: what is shown is the most that a look can cost.</summary>
    public const int DETAIL = 0;

    /// <summary>What to measure, in order: the plain map, each choice of Settings, all looks. A part draws nothing alone, so it is measured with the looks that it needs, and compared with them.</summary>
    public static IReadOnlyList<MeasureStep> Plan(IReadOnlyList<MapLook>? list = null)
    {
        var plan = new List<MeasureStep> { new(PLAIN, []) };
        plan.AddRange((list ?? MapLooks.All).Where(l => l.Built && l.Control is (LookControl.Switch or LookControl.Style)).Select(l => new MeasureStep(l.Id, [l.Id])));
        foreach (var part in GraphicsModel.Shown(LookControl.Part, list))
        {
            var with = MapLooks.Clean([.. part.Needs!, part.Id], list ?? MapLooks.All);
            if (!with.Contains(part.Id)) continue; // a look that it needs is not built
            var over = string.Join('+', part.Needs!);
            if (plan.All(p => p.Key != over)) plan.Add(new(over, [.. with.Where(i => i != part.Id)]));
            plan.Add(new(part.Id, with, over));
        }

        var small = GraphicsModel.Shown(LookControl.Small, list).Select(l => l.Id).ToArray();
        if (small.Length > 0) plan.Add(new(GraphicsModel.SMALL, small));
        plan.Add(new(EVERYTHING, GraphicsModel.LooksOf(GraphicsQuality.Everything, list)));
        return plan;
    }

    /// <summary>Null when the map did not answer every line of the plan: it was stopped, or it cannot draw the looks.</summary>
    public static LookMeasurement? From(IReadOnlyList<MeasureStep> plan, IReadOnlyList<LookCost> costs, string? chip, string version, double? fireKm = null)
    {
        if (costs.Count != plan.Count || plan.Where((p, i) => !p.Looks.SequenceEqual(costs[i].Looks)).Any()) return null;
        var ms = plan.Select((p, i) => (p.Key, costs[i].FrameMs)).ToDictionary(x => x.Key, x => x.FrameMs);
        return new LookMeasurement
        {
            Chip = chip, Version = version, FireKm = fireKm, PlainMs = ms[PLAIN], EverythingMs = ms[EVERYTHING],
            MoreMs = plan.Where(p => p.Key is not (PLAIN or EVERYTHING)).ToDictionary(p => p.Key, p => Math.Round(Math.Max(0, ms[p.Key] - ms[p.Over]), 2)),
        };
    }

    /// <summary>The saved measurement, when it was made with this version of the application and, as far as both are known, with this graphics chip.</summary>
    public static LookMeasurement? Load(Prefs prefs, string? chip = null)
    {
        var m = prefs.GetPref<LookMeasurement?>(KEY, null);
        if (m is null || m.MoreMs is null || m.Version != BuildInfo.APP_VERSION) return null;
        return chip is null || m.Chip is null || m.Chip == chip ? m : null;
    }

    /// <summary>There was enough fire on the map to choose a quality from this.</summary>
    [JsonIgnore]
    public bool EnoughFire => FireKm >= GraphicsModel.FIRE_FROM_KM;

    /// <summary>The burning edge of the fire (km): the length of its whole edge, but no more than its burning cells side by side, because an edge that is burnt out draws no flames.</summary>
    public static double BurningKm(SimSnapshot? fire) => fire is null ? 0 : Math.Min(fire.Stats.PerimeterKm, fire.Stats.BurningCells * fire.Fire.Grid.CellSize / 1000);

    /// <summary>What was missing, null when there was enough fire.</summary>
    public string? FireMissing() => EnoughFire ? null : string.Create(CultureInfo.InvariantCulture,
        $"{(FireKm is not { } km ? "it is not known how much fire was on the map" : km <= 0 ? "no fire was burning on the map" : $"the fire was too small, {(km < 0.1 ? "less than 0.1" : $"about {Math.Floor(km * 10) / 10:0.#}")} km of burning edge")}. It takes {GraphicsModel.FIRE_FROM_KM:0.#} km");

    public double? MoreOf(string key) => MoreMs.TryGetValue(key, out var ms) ? ms : null;
}
