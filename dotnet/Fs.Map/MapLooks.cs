// Every graphical look of the plan (docs/plans/dotnet/GRAPHICS.md, "Desktop: everything"), one row each. A look changes the
// drawing only, never the fire. This is the one list: Settings, the presets and the measurement read it.
// Id, name, style and built are also in bridge/looks/looks.ts, because the map needs them: MapLooksTests compares the two.
// A lane that finishes a look sets built in both files; nothing else is needed for its switch to appear in Settings.
using System.Text.Json;

namespace Fs.Map;

/// <summary>Where a look stands in Settings.</summary>
public enum LookGroup { Fire, Smoke, Embers, Land, Sky, Camera }

/// <summary>How a person chooses a look.</summary>
public enum LookControl
{
    /// <summary>Costly: a switch of its own.</summary>
    Switch,
    /// <summary>Cheap: all of these have one common switch, "Small extras".</summary>
    Small,
    /// <summary>One of several ways to draw the same thing: a choice, never two at once.</summary>
    Style,
    /// <summary>A part of other looks (MapLook.Needs): it draws nothing without them. Its switch stands under the first of them.</summary>
    Part,
    /// <summary>Another way to look at the map. It is opened on the map, so Settings and the presets leave it alone.</summary>
    View,
    /// <summary>A light look made for a phone. PhoneLooks (Fs.App) says which part and level of the phone's settings draws it.</summary>
    Phone,
}

/// <summary>The lightest preset that has the look. "Everything" has all of them.</summary>
public enum LookFrom { Light, Balanced, Everything, OnlyByHand }

/// <summary>One look: its number in GRAPHICS.md, its name, whether the application can draw it now, and its place in Settings.</summary>
public sealed record MapLook(string Id, string Name, bool Built, LookGroup Group, LookControl Control, LookFrom From, string Text, string? Style = null, IReadOnlyList<string>? Needs = null);

public static class MapLooks
{
    /// <summary>The key of the older preference: a JSON list of ids, for example ["g4","g9"]. It is still read (GraphicsModel) as long as nothing was chosen in Settings.</summary>
    public const string PreferenceKey = "looks";

    public const string Flames = "flames";
    public const string Smoke = "smoke";

    public static readonly IReadOnlyList<MapLook> All =
    [
        // Fire
        new("g4", "Flames with volume", true, LookGroup.Fire, LookControl.Style, LookFrom.Balanced, "Fire that fills space, with torn tips.", Flames),
        new("h5", "Real flames, light version", true, LookGroup.Fire, LookControl.Style, LookFrom.Light, "Close to flames with volume, for less work.", Flames),
        new("g3", "Layered flames", true, LookGroup.Fire, LookControl.Style, LookFrom.OnlyByHand, "Thin sheets of flame, one behind the other.", Flames),
        new("g2", "Painted flames", true, LookGroup.Fire, LookControl.Style, LookFrom.OnlyByHand, "Flames made of brush strokes.", Flames),
        new("h1", "Crown fire", true, LookGroup.Fire, LookControl.Part, LookFrom.Everything, "A wall of flame where the fire burns the tops of the trees.", Needs: ["g4"]),
        new("h2", "Fire whirl", false, LookGroup.Fire, LookControl.Switch, LookFrom.Everything, "A turning column of flame and ash."),
        new("h3", "Flames that fit the plants", true, LookGroup.Fire, LookControl.Small, LookFrom.Light, "Low in grass, thick in shrubs, thin along bark."),
        new("h4", "Flames behind dark smoke", true, LookGroup.Fire, LookControl.Part, LookFrom.Balanced, "Deep red shows through gaps in the smoke.", Needs: ["g4", "g9"]),
        new("j1", "Head, flanks and rear", true, LookGroup.Fire, LookControl.Part, LookFrom.Balanced, "High flames at the head, low ones along the sides and at the rear.", Needs: ["g4"]),
        new("j2", "Fire in a gully", true, LookGroup.Fire, LookControl.Part, LookFrom.Balanced, "The fire is drawn up a narrow gully.", Needs: ["g4"]),
        new("j4", "Two fronts meet", true, LookGroup.Fire, LookControl.Part, LookFrom.Balanced, "Two lines of fire lean towards each other and rise.", Needs: ["g4"]),
        new("k1", "Show the fire edge through smoke", true, LookGroup.Fire, LookControl.Switch, LookFrom.Balanced, "A drawn line, not a flame: bright where the edge burns, dark where it is out."),
        // Smoke
        new("g9", "Smoke with volume", true, LookGroup.Smoke, LookControl.Style, LookFrom.Balanced, "Smoke in full depth, with sunlight inside it.", Smoke),
        new("h10", "Real smoke, light version", true, LookGroup.Smoke, LookControl.Style, LookFrom.Light, "Close to smoke with volume, for less work.", Smoke),
        new("g8", "Soft smoke column", true, LookGroup.Smoke, LookControl.Style, LookFrom.OnlyByHand, "Many soft puffs with a bright and a dark side.", Smoke),
        new("g10", "Inside the smoke", true, LookGroup.Smoke, LookControl.Small, LookFrom.Light, "Banks of smoke drift past when you stand in the smoke."),
        new("h6", "Smoke that shows the fuel", true, LookGroup.Smoke, LookControl.Part, LookFrom.Balanced, "White, grey or black, from what burns.", Needs: ["g9"]),
        new("h7", "Smoke in the valley", true, LookGroup.Smoke, LookControl.Part, LookFrom.Everything, "In the evening the smoke sinks into the low ground.", Needs: ["g9"]),
        new("j5", "The long plume", true, LookGroup.Smoke, LookControl.Part, LookFrom.Everything, "Strong wind bends the smoke flat over the ridges.", Needs: ["g9"]),
        new("j7", "Smoke under a lid", true, LookGroup.Smoke, LookControl.Part, LookFrom.Balanced, "In still air the smoke spreads flat at one height.", Needs: ["g9"]),
        // Embers
        new("g12", "Glowing embers", true, LookGroup.Embers, LookControl.Small, LookFrom.Light, "Each ember glows, leaves a trail and gets darker."),
        new("g13", "Ember storm", true, LookGroup.Embers, LookControl.Switch, LookFrom.Everything, "Close up: burning bark, leaves and twigs in the wind."),
        new("h11", "Embers that fly far", true, LookGroup.Embers, LookControl.Small, LookFrom.Light, "Embers fly ahead, and small fires start there."),
        new("h13", "Falling ash", true, LookGroup.Embers, LookControl.Switch, LookFrom.Everything, "Grey flakes sink, and the ground turns pale. Computed from the start of the next run."),
        new("j8", "Embers along the ground", true, LookGroup.Embers, LookControl.Switch, LookFrom.Everything, "Strong wind rolls embers over the ground."),
        new("j9", "Small fires join", true, LookGroup.Embers, LookControl.Small, LookFrom.Light, "Small fires ahead of the front grow into one."),
        new("j10", "Embers over the edge", true, LookGroup.Embers, LookControl.Switch, LookFrom.Everything, "Embers fall over a cliff, and the wind lifts some again."),
        // Land and plants
        new("g15", "Trees that burn", true, LookGroup.Land, LookControl.Switch, LookFrom.Balanced, "A tree catches fire from below, then stays black."),
        new("k2", "Local trees and shrubs", true, LookGroup.Land, LookControl.Part, LookFrom.Balanced, "Twenty kinds, drawn where they grow. They are decoration: the fire is computed from the fuel type.", Needs: ["g15"]),
        new("g16", "Burnt ground", true, LookGroup.Land, LookControl.Small, LookFrom.Light, "Black soil, white ash, glowing logs."),
        new("g17", "Real ground and rock", true, LookGroup.Land, LookControl.Switch, LookFrom.Everything, "Close detail of soil, grass and rock."),
        new("g18", "Wind you can see", true, LookGroup.Land, LookControl.Part, LookFrom.OnlyByHand, "Drawn ribbons of the simulated wind near the ground.", Needs: ["h18"]),
        new("h15", "Leaves that dry before the fire", true, LookGroup.Land, LookControl.Switch, LookFrom.Balanced, "Leaves turn brown in the heat before the flames arrive. Computed from the start of the next run."),
        new("h16", "Fire at the cliff", true, LookGroup.Land, LookControl.Switch, LookFrom.Everything, "Light, soot and sparks on a rock wall."),
        new("h17", "The morning after", true, LookGroup.Land, LookControl.Small, LookFrom.Light, "Ash where logs lay, last threads of smoke."),
        new("h18", "Wind in grass and trees", true, LookGroup.Land, LookControl.Switch, LookFrom.Balanced, "Gusts run over the grass, trees bend, leaves and dust fly."),
        new("j11", "Four kinds of country", true, LookGroup.Land, LookControl.Switch, LookFrom.Balanced, "Woodland, wet forest, heath and grass, each with its own plants."),
        new("j12", "What the fire left", true, LookGroup.Land, LookControl.Small, LookFrom.Light, "Black, brown or green, from how hard it burnt."),
        new("j13", "Rain on the burnt ground", true, LookGroup.Land, LookControl.Switch, LookFrom.Everything, "Steam rises, and the soil turns dark and shiny."),
        new("j15", "Green creeks", true, LookGroup.Land, LookControl.Small, LookFrom.Light, "Damp gullies with ferns and dark trees."),
        // Light and sky
        new("g5", "Light from the fire", true, LookGroup.Sky, LookControl.Switch, LookFrom.Balanced, "The fire lights the ground, the trees and the smoke."),
        new("g19", "Real sky, sun and haze", true, LookGroup.Sky, LookControl.Switch, LookFrom.Balanced, "Sky and light from the date, the time and the weather of the run."),
        new("h8", "Sunbeams through smoke", true, LookGroup.Sky, LookControl.Part, LookFrom.Everything, "Beams of light and shadows of the land in the smoke.", Needs: ["g9"]),
        new("h9", "Day turned to night", true, LookGroup.Sky, LookControl.Switch, LookFrom.Balanced, "It gets dark under thick smoke."),
        new("h19", "Storm made by the fire", false, LookGroup.Sky, LookControl.Switch, LookFrom.Everything, "The cloud over the fire grows and darkens."),
        new("j3", "The range at night", true, LookGroup.Sky, LookControl.Switch, LookFrom.Everything, "The fire lights smoke and cloud from below in red."),
        new("j6", "Copper light", true, LookGroup.Sky, LookControl.Small, LookFrom.Light, "Smoke before the sun turns the day copper."),
        new("j16", "Cliff country at sunset", false, LookGroup.Sky, LookControl.Small, LookFrom.Light, "Orange rock walls and blue ridges."),
        new("j17", "The wind change", true, LookGroup.Sky, LookControl.Switch, LookFrom.Everything, "While the wind turns, dust and ash blow over open and burnt ground in the new direction."),
        // Camera
        new("g6", "Hot air", true, LookGroup.Camera, LookControl.Small, LookFrom.Light, "The view trembles above the flames."),
        new("g20", "Film camera", true, LookGroup.Camera, LookControl.Switch, LookFrom.Balanced, "Brightness that adapts to the flames, and glare."),
        new("h20", "Heat camera", true, LookGroup.Camera, LookControl.View, LookFrom.OnlyByHand, "The view of a fire crew's heat camera."),
        new("j18", "From the helicopter", true, LookGroup.Camera, LookControl.View, LookFrom.OnlyByHand, "A slow flight along the front."),
        new("j19", "Heat lens", true, LookGroup.Camera, LookControl.View, LookFrom.OnlyByHand, "A round window shows the heat camera."),
        new("j20", "Real picture with training lines", true, LookGroup.Camera, LookControl.View, LookFrom.OnlyByHand, "Lines on the ground show where the front is and was."),
    ];

    /// <summary>The known, built looks of a saved list, each once, in the order of <see cref="All"/>; of two styles of one thing, the first; a part only with the looks that it needs. Anything else is left out.</summary>
    public static string[] Clean(IEnumerable<string?>? ids) => Clean(ids, All);

    /// <summary><see cref="Clean(IEnumerable{string?}?)"/> with another list (tests).</summary>
    public static string[] Clean(IEnumerable<string?>? ids, IReadOnlyList<MapLook> list)
    {
        var wanted = (ids ?? []).ToHashSet();
        var styles = new HashSet<string>();
        var kept = list.Where(l => l.Built && wanted.Contains(l.Id) && (l.Style is null || styles.Add(l.Style))).ToList();
        return [.. kept.Where(l => l.Needs is null || l.Needs.All(n => kept.Any(k => k.Id == n))).Select(l => l.Id)];
    }

    /// <summary>The list with one look switched on or off.</summary>
    public static string[] With(IEnumerable<string?>? ids, string id, bool on) => Clean((ids ?? []).Where(i => i != id).Concat(on ? [id] : []));
}

/// <summary>What the looks do now. The times are on the graphics card (ms), null when the browser cannot measure them.</summary>
public sealed record LookStats(
    string? Unavailable, string[] On, string[] Drawn, double? Fps, double? SceneMs, double? MarchMs, double? ComposeMs, int Detail, int Drops, bool TooSlow, JsonElement? Volume = null);

/// <summary>The measured cost of one frame (ms) with these looks on; no look: today's drawing.</summary>
public sealed record LookCost(string[] Looks, double FrameMs, double P95Ms, double? GpuMs, double? SceneMs = null, double? MarchMs = null, double? ComposeMs = null, double? CpuMs = null);

/// <summary>How the map draws (bridge/looks/picture.ts). It changes the picture only.</summary>
public sealed record MapPicture
{
    /// <summary>Detail of the looks at the start: 0 (finest) to 3.</summary>
    public int Detail { get; init; }
    /// <summary>Lower the detail and the sharpness by itself when the map gets slow.</summary>
    public bool Lower { get; init; } = true;
    /// <summary>No trembling and no flicker, as when the system asks for less motion.</summary>
    public bool Calm { get; init; }
    /// <summary>Pictures per second at most; null: as the map does without this setting (30 while it plays).</summary>
    public int? MaxFps { get; init; }
    /// <summary>Pictures per second when nobody has touched the map for some seconds; null: no difference.</summary>
    public int? RestFps { get; init; }
    /// <summary>Side of the picture as a part of the sharpest one: 0.5, 0.75 or 1.</summary>
    public double Sharpness { get; init; } = 1;
}

/// <summary>The measured time of one frame (ms) at one sharpness.</summary>
public sealed record PictureCost(double Sharpness, double FrameMs, double P95Ms);
