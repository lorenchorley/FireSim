// Settings, "Performance" (a phone): what each quality draws, what one press changes, what the test of the phone proposes, and
// what is lowered when the phone gets warm. Pure functions. No TypeScript behind it (docs/plans/dotnet/GRAPHICS.md).
using System.Globalization;
using System.Text.Json.Nodes;
using Fs.App.Contracts;
using Fs.Map;

namespace Fs.App;

public enum PhoneQuality { Automatic, Battery, Balanced, Best, Own }

public enum PartLevel { Off, Simple, Full }

public enum PhonePart { Fire, Smoke, Embers, Land, Sky }

/// <summary>How a phone draws the map.</summary>
public sealed record PhonePicture
{
    /// <summary>Pictures per second: 15, 30 or 60.</summary>
    public int Fps { get; init; } = 30;
    /// <summary>50, 75 or 100: the side of the picture in % of the sharpest one of this phone. Settings says Low, Middle, All dots.</summary>
    public int Sharpness { get; init; } = 100;
    public PartLevel Fire { get; init; } = PartLevel.Simple;
    public PartLevel Smoke { get; init; } = PartLevel.Simple;
    public PartLevel Embers { get; init; } = PartLevel.Simple;
    public PartLevel Land { get; init; } = PartLevel.Simple;
    public PartLevel Sky { get; init; } = PartLevel.Simple;

    public PartLevel Of(PhonePart part) => part switch { PhonePart.Fire => Fire, PhonePart.Smoke => Smoke, PhonePart.Embers => Embers, PhonePart.Land => Land, _ => Sky };

    public PhonePicture With(PhonePart part, PartLevel level) => part switch
    {
        PhonePart.Fire => this with { Fire = level }, PhonePart.Smoke => this with { Smoke = level }, PhonePart.Embers => this with { Embers = level },
        PhonePart.Land => this with { Land = level }, _ => this with { Sky = level },
    };
}

/// <summary>What the person chose in Settings, Performance. Saved in the settings.</summary>
public sealed record PhoneChoice
{
    /// <summary>Null: nothing was chosen. The older settings hold (see <see cref="PhoneModel.Resolve"/>), else Automatic.</summary>
    public PhoneQuality? Quality { get; init; }
    /// <summary>"My own"; kept when another quality is chosen.</summary>
    public PhonePicture? Own { get; init; }
    public bool LowerWhenWarm { get; init; } = true;
    public bool FewerUntouched { get; init; } = true;
}

/// <summary>The window in CSS pixels, and the dots of the screen for one of them.</summary>
public sealed record ScreenFacts(double Width, double Height, double Dpr);

/// <summary>What the phone draws with now. Tier: the map's own detail of land ("low", "medium", "high"), null to let the map choose from the phone.</summary>
public sealed record PhoneNow(PhoneQuality Quality, PhonePicture Picture, string? Tier);

/// <summary>The layers a run starts with. A layer that is off here can still be switched on in Layers.</summary>
public sealed record StartLayers(bool Flames = true, bool Smoke = true, bool Embers = true, bool Vegetation = true);

/// <summary>
/// The light looks of a phone. The lane that builds one adds a row here, and a row with <see cref="LookControl.Phone"/> to
/// Fs.Map/MapLooks.cs and looks.ts; the choice in Settings and the map then follow by themselves.
/// </summary>
public sealed record PhoneLook(string Id, PhonePart Part, PartLevel From, bool Built);

public static class PhoneLooks
{
    public static readonly IReadOnlyList<PhoneLook> All = [];

    /// <summary>
    /// The levels that make a difference today. "Simple" is the drawing of today's map and "full" needs a look; the land has all
    /// three in the map itself. Light and sky have nothing to choose until a look is built: one level, and no row in Settings.
    /// </summary>
    public static IReadOnlyList<PartLevel> Levels(PhonePart part, IReadOnlyList<PhoneLook>? list = null)
    {
        var built = (list ?? All).Where(l => l.Built && l.Part == part).ToList();
        if (part == PhonePart.Land || built.Any(l => l.From == PartLevel.Full)) return [PartLevel.Off, PartLevel.Simple, PartLevel.Full];
        return part == PhonePart.Sky && built.Count == 0 ? [PartLevel.Simple] : [PartLevel.Off, PartLevel.Simple];
    }

    /// <summary>The level that is really drawn: "full" is "simple" as long as no look is built for it.</summary>
    public static PartLevel Drawn(PhonePart part, PartLevel wanted, IReadOnlyList<PhoneLook>? list = null) => Levels(part, list).Where(l => l <= wanted).DefaultIfEmpty(Levels(part, list)[0]).Max();

    /// <summary>The looks to switch on for this picture.</summary>
    public static string[] For(PhonePicture picture, IReadOnlyList<PhoneLook>? list = null) =>
        [.. (list ?? All).Where(l => l.Built && l.From != PartLevel.Off && picture.Of(l.Part) >= l.From).Select(l => l.Id)];
}

/// <summary>What "Test this phone" measured, and what follows from it.</summary>
public sealed record PhoneTest
{
    public string? Chip { get; init; }
    public string Version { get; init; } = "";
    public IReadOnlyList<PictureCost> Costs { get; init; } = [];

    /// <summary>The preference.</summary>
    public const string KEY = "phoneTest";

    public static readonly IReadOnlyList<double> SHARPNESS = [1, 0.75, 0.5];
    /// <summary>The whole test (ms); each sharpness has a third.</summary>
    public const int LENGTH_MS = 20_000;

    /// <summary>The saved test, when it was made with this version of the application.</summary>
    public static PhoneTest? Load(Prefs prefs)
    {
        var t = prefs.GetPref<PhoneTest?>(KEY, null);
        return t is { Costs.Count: > 0 } && t.Version == BuildInfo.APP_VERSION ? t : null;
    }

    public string AsText()
    {
        static string N(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
        var (quality, picture) = PhoneModel.Propose(Costs);
        var lines = new List<string> { "FireSim, test of the picture", $"Version: {Version}", $"Graphics chip: {Chip ?? "not reported"}" };
        lines.AddRange(Costs.Select(c => $"Sharpness {PhoneModel.SharpnessWord((int)Math.Round(c.Sharpness * 100))}: {N(c.FrameMs)} ms for one picture, 19 of 20 in {N(c.P95Ms)} ms or less"));
        lines.Add($"Proposal: {PhoneModel.Words(quality, picture)}");
        return string.Join('\n', lines);
    }
}

public static class PhoneModel
{
    public static readonly IReadOnlyList<int> FPS = [15, 30, 60];
    public static readonly IReadOnlyList<int> SHARPNESS = [50, 75, 100];
    /// <summary>Pictures per second when nobody has touched the map for ten seconds.</summary>
    public const int REST_FPS = 15;
    /// <summary>The detail that looks start with on a phone (0 finest, 3 coarsest).</summary>
    public const int LOOK_DETAIL = 2;

    // ── the limits of the test, both in this place: the slowest pictures (ms) ──

    /// <summary>60 pictures per second leave 16.7 ms for one.</summary>
    public const double BEST_UP_TO_MS = 14;
    /// <summary>30 pictures per second leave 33 ms, and the simulation runs on the same phone.</summary>
    public const double BALANCED_UP_TO_MS = 22;

    public static PhonePicture PictureOf(PhoneQuality quality) => quality switch
    {
        PhoneQuality.Battery => new() { Fps = 15, Sharpness = 50, Smoke = PartLevel.Off, Land = PartLevel.Off, Sky = PartLevel.Off },
        PhoneQuality.Best => new() { Fps = 60, Fire = PartLevel.Full, Smoke = PartLevel.Full, Embers = PartLevel.Full, Land = PartLevel.Full, Sky = PartLevel.Full },
        _ => new(),
    };

    /// <summary>The proposal of a test: a quality, or "Balanced" with a lower sharpness.</summary>
    public static (PhoneQuality Quality, PhonePicture Picture) Propose(IReadOnlyList<PictureCost> costs)
    {
        double? At(double sharpness) => costs.FirstOrDefault(c => c.Sharpness == sharpness)?.P95Ms;
        if (At(1) <= BEST_UP_TO_MS) return (PhoneQuality.Best, PictureOf(PhoneQuality.Best));
        if (At(1) <= BALANCED_UP_TO_MS) return (PhoneQuality.Balanced, PictureOf(PhoneQuality.Balanced));
        if (At(0.75) <= BALANCED_UP_TO_MS) return (PhoneQuality.Balanced, PictureOf(PhoneQuality.Balanced) with { Sharpness = 75 });
        return (PhoneQuality.Battery, PictureOf(PhoneQuality.Battery));
    }

    public static string Words(PhoneQuality quality, PhonePicture picture) =>
        QualityWord(quality) + (quality is not (PhoneQuality.Own or PhoneQuality.Automatic) && picture.Sharpness != PictureOf(quality).Sharpness ? $", with the sharpness {SharpnessWord(picture.Sharpness)}" : "");

    public static string SharpnessWord(int sharpness) => sharpness switch { 50 => "Low", 75 => "Middle", _ => "All dots" };

    /// <summary>The size of the picture in dots, as the map works it out: the window, the dots of the screen, and the most that the detail of the land allows (src/render/SceneView.ts).</summary>
    public static string DotsOf(ScreenFacts screen, string? tier, int sharpness)
    {
        var most = tier switch { "low" => 1.25, "medium" => 1.75, _ => 2 };
        var dots = Math.Max(0.25, Math.Min(screen.Dpr, most) * sharpness / 100);
        return string.Create(CultureInfo.InvariantCulture, $"{Math.Floor(screen.Width * dots):0} × {Math.Floor(screen.Height * dots):0}");
    }

    public static string QualityWord(PhoneQuality quality) => quality switch
    {
        PhoneQuality.Automatic => "Automatic", PhoneQuality.Battery => "Save battery", PhoneQuality.Balanced => "Balanced", PhoneQuality.Best => "Best picture", _ => "My own",
    };

    /// <summary>
    /// What holds now. Nothing chosen here yet: "Saver" of the older settings is "Save battery", else "Automatic". Automatic
    /// takes the proposal of the test; without a test it is "Balanced", and the map chooses the land from the phone, as before.
    /// An older "Picture quality" holds until the land is chosen here.
    /// </summary>
    /// <param name="guess">What the phone's cores and memory suggest ("low", "medium", "high"), null when not known.</param>
    public static PhoneNow Resolve(Settings s, PhoneTest? test, string? guess = null)
    {
        var c = s.Phone;
        var quality = c.Quality ?? (s.Performance == PerformanceMode.Battery ? PhoneQuality.Battery : PhoneQuality.Automatic);
        if (quality == PhoneQuality.Own && c.Own is null) quality = PhoneQuality.Automatic;
        var older = s.PictureQuality == PictureQuality.Auto ? null : s.PictureQuality.ToString().ToLowerInvariant();
        if (quality == PhoneQuality.Automatic && test is null)
        {
            var asked = older ?? SettingsModel.ResolveRenderQuality(PictureQuality.Auto, s.Performance);
            return new(quality, new PhonePicture { Land = (asked ?? guess) == "high" ? PartLevel.Full : PartLevel.Simple }, asked);
        }

        var picture = quality switch { PhoneQuality.Own => c.Own!, PhoneQuality.Automatic => Propose(test!.Costs).Picture, _ => PictureOf(quality) };
        if (older is not null && quality == PhoneQuality.Automatic) picture = picture with { Land = older == "high" ? PartLevel.Full : PartLevel.Simple };
        return new(quality, picture, older ?? TierOf(picture.Land, guess));
    }

    /// <summary>The map's detail of a level of the land: "simple" is medium at most, and low on a phone that looks weak.</summary>
    public static string TierOf(PartLevel land, string? guess) => land switch { PartLevel.Full => "high", PartLevel.Off => "low", _ => guess == "low" ? "low" : "medium" };

    public static StartLayers Layers(PhonePicture p) => new(p.Fire != PartLevel.Off, p.Smoke != PartLevel.Off, p.Embers != PartLevel.Off, p.Land != PartLevel.Off);

    /// <summary>A quality was chosen: the older picture setting has no say any more.</summary>
    public static Settings Choose(Settings s, PhoneQuality quality) => s with { PictureQuality = PictureQuality.Auto, Phone = s.Phone with { Quality = quality } };

    /// <summary>One control was changed: "My own", or the quality that draws exactly this.</summary>
    public static Settings Change(Settings s, PhoneNow now, Func<PhonePicture, PhonePicture> change)
    {
        var picture = change(now.Picture);
        if (picture == now.Picture) return s;
        if (picture.Land != now.Picture.Land) s = s with { PictureQuality = PictureQuality.Auto }; // the older setting has no say any more
        foreach (var q in new[] { PhoneQuality.Battery, PhoneQuality.Balanced, PhoneQuality.Best })
            if (Same(PictureOf(q), picture)) return s with { Phone = s.Phone with { Quality = q } };
        return s with { Phone = s.Phone with { Quality = PhoneQuality.Own, Own = picture } };
    }

    /// <summary>The same drawing: a level that is not built yet counts as the one that is drawn in its place.</summary>
    private static bool Same(PhonePicture a, PhonePicture b) =>
        a.Fps == b.Fps && a.Sharpness == b.Sharpness && Enum.GetValues<PhonePart>().All(p => PhoneLooks.Drawn(p, a.Of(p)) == PhoneLooks.Drawn(p, b.Of(p)));

    /// <summary>What is drawn while the phone is warm. Parts are not switched off, and the land stays: the map would have to be built again.</summary>
    public static PhonePicture WhenWarm(PhonePicture p, PhoneWarmth warmth)
    {
        static PartLevel AtMostSimple(PartLevel l) => l == PartLevel.Full ? PartLevel.Simple : l;
        if (warmth is not (PhoneWarmth.Warm or PhoneWarmth.Hot)) return p;
        var less = p with { Fire = AtMostSimple(p.Fire), Smoke = AtMostSimple(p.Smoke), Embers = AtMostSimple(p.Embers), Sky = AtMostSimple(p.Sky) };
        return warmth == PhoneWarmth.Hot ? less with { Fps = 15, Sharpness = 50 } : less with { Fps = Math.Min(30, p.Fps), Sharpness = p.Sharpness == 100 ? 75 : 50 };
    }

    public static MapPicture ForMap(PhonePicture p, bool fewerUntouched) => new()
    {
        Detail = LOOK_DETAIL, MaxFps = p.Fps, RestFps = fewerUntouched && p.Fps > REST_FPS ? REST_FPS : null, Sharpness = p.Sharpness / 100.0,
    };

    // ── the saved value ──

    /// <summary>Only the well-formed fields of a saved choice.</summary>
    public static JsonObject Sanitise(JsonObject s)
    {
        var o = new JsonObject();
        if (GraphicsModel.Json.Word<PhoneQuality>(s["quality"]) is { } q) o["quality"] = q;
        if (GraphicsModel.Json.Flag(s["lowerWhenWarm"]) is { } warm) o["lowerWhenWarm"] = warm;
        if (GraphicsModel.Json.Flag(s["fewerUntouched"]) is { } fewer) o["fewerUntouched"] = fewer;
        if (s["own"] is JsonObject own)
        {
            var p = new JsonObject();
            if (GraphicsModel.Json.Number(own["fps"]) is { } fps && FPS.Contains((int)fps)) p["fps"] = (int)fps;
            if (GraphicsModel.Json.Number(own["sharpness"]) is { } sharp && SHARPNESS.Contains((int)sharp)) p["sharpness"] = (int)sharp;
            foreach (var part in new[] { "fire", "smoke", "embers", "land", "sky" })
                if (GraphicsModel.Json.Word<PartLevel>(own[part]) is { } level) p[part] = level;
            o["own"] = p;
        }

        return o;
    }
}
