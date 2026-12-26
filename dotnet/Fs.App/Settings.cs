// User settings (persisted) and what they make the page look like. From src/ui/settings.ts.
// bindStepSettings needs the simulation session and comes with it.
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fs.App;

public enum ThemeSetting { System, Light, Dark }

public enum PerformanceMode { Auto, Battery, Quality }

public enum PictureQuality { Auto, Low, Medium, High }

public enum Handedness { Right, Left }

public sealed record Settings
{
    public ThemeSetting Theme { get; init; } = ThemeSetting.System;
    public SpeedUnit Units { get; init; } = SpeedUnit.Kmh;
    public PerformanceMode Performance { get; init; } = PerformanceMode.Auto;
    public PictureQuality PictureQuality { get; init; } = PictureQuality.Auto;
    /// <summary>Settings, Graphics (a computer).</summary>
    public GraphicsChoice Graphics { get; init; } = new();
    /// <summary>Settings, Performance (a phone).</summary>
    public PhoneChoice Phone { get; init; } = new();
    public Handedness Handedness { get; init; } = Handedness.Right;
    public bool PauseOnDanger { get; init; }
    public bool Haptics { get; init; }
    public bool HighContrast { get; init; }
    /// <summary>Display step (s).</summary>
    public double TimeStep { get; init; } = 60;
    /// <summary>Solver step limit (s); 0 = automatic.</summary>
    public double SolverStep { get; init; }
    /// <summary>Simulated seconds per second; 0 = as fast as possible.</summary>
    public double DefaultSpeed { get; init; } = 60;
    public int SettingsVersion { get; init; } = SettingsModel.SETTINGS_VERSION;
}

/// <summary>System bar colours of a theme (shells paint their status and navigation bars with them).</summary>
public sealed record ThemeChrome(string StatusBar, string StatusBarIcons, string NavigationBar, string NavigationBarIcons, string Background);

public sealed record Appearance(string Theme, bool HighContrast, string ThemeColor, ThemeChrome Chrome);

public sealed record PerformanceProfile(int MaxEmbers, bool Smoke, bool Vegetation, QualityTier? Tier);

public static class SettingsModel
{
    public const int SETTINGS_VERSION = 2;
    public static readonly IReadOnlyList<double> TIME_STEPS = [10, 30, 60, 120, 300, 600];
    public static readonly IReadOnlyList<double> SOLVER_STEPS = [0, 5, 2, 1];

    public static double SpeedToStored(double speed) => double.IsFinite(speed) ? speed : 0;
    public static double SpeedFromStored(double stored) => stored > 0 ? stored : double.PositiveInfinity;

    /// <summary>Keep only the well-formed fields of a saved settings object.</summary>
    public static JsonObject Sanitise(JsonObject s)
    {
        var o = new JsonObject();

        void Word(string key, params string[] allowed)
        {
            if (s[key] is JsonValue v && v.TryGetValue(out string? w) && allowed.Contains(w)) o[key] = w;
        }

        void Flag(string key)
        {
            if (s[key] is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False) o[key] = v.GetValueKind() == JsonValueKind.True;
        }

        double? Number(string key) => s[key] is JsonValue v && v.GetValueKind() == JsonValueKind.Number ? double.Parse(v.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture) : null;

        Word("theme", "system", "light", "dark");
        Word("units", "kmh", "ms");
        Word("performance", "auto", "battery", "quality");
        Word("pictureQuality", "auto", "low", "medium", "high");
        if (s["graphics"] is JsonObject graphics) o["graphics"] = GraphicsModel.Sanitise(graphics);
        if (s["phone"] is JsonObject phone) o["phone"] = PhoneModel.Sanitise(phone);
        Word("handedness", "left", "right");
        // Settings saved before version 2 hold the old defaults (pause and vibrate ON), not a choice the user made.
        if (Number("settingsVersion") == SETTINGS_VERSION)
        {
            Flag("pauseOnDanger");
            Flag("haptics");
        }

        Flag("highContrast");
        if (Number("timeStep") is { } ts && TIME_STEPS.Contains(ts)) o["timeStep"] = ts;
        if (Number("solverStep") is { } ss && SOLVER_STEPS.Contains(ss)) o["solverStep"] = ss;
        if (Number("defaultSpeed") is { } sp and >= 0 and <= 86400) o["defaultSpeed"] = sp;
        return o;
    }

    public static string ResolveTheme(ThemeSetting setting, bool systemDark) =>
        setting == ThemeSetting.System ? systemDark ? "dark" : "light" : setting == ThemeSetting.Dark ? "dark" : "light";

    public static ThemeChrome ThemeChromeOf(string theme, bool highContrast = false) => (theme, highContrast) switch
    {
        ("dark", false) => new("#e0a100", "dark", "#303134", "light", "#202124"),
        ("dark", true) => new("#e0a100", "dark", "#121314", "light", "#000000"),
        (_, true) => new("#fbbc04", "dark", "#ffffff", "dark", "#ffffff"),
        _ => new("#fbbc04", "dark", "#ffffff", "dark", "#f1f3f4"),
    };

    public static Appearance ResolveAppearance(Settings s, bool systemDark)
    {
        var theme = ResolveTheme(s.Theme, systemDark);
        var chrome = ThemeChromeOf(theme, s.HighContrast);
        return new(theme, s.HighContrast, chrome.StatusBar, chrome);
    }

    /// <summary>Tier null = the engine picks from the device.</summary>
    public static PerformanceProfile PerformanceProfileOf(PerformanceMode mode) => mode switch
    {
        PerformanceMode.Battery => new(1500, false, false, QualityTier.Fast),
        PerformanceMode.Quality => new(4000, true, true, QualityTier.High),
        _ => new(3000, true, true, null),
    };

    /// <summary>"low", "medium", "high", or null to let the 3-D view guess from the device.</summary>
    public static string? ResolveRenderQuality(PictureQuality picture, PerformanceMode performance) =>
        picture != PictureQuality.Auto ? picture.ToString().ToLowerInvariant() : performance == PerformanceMode.Quality ? "high" : null;

    /// <summary>"set", "detail" or null: why the 3-D view got its tier.</summary>
    public static string? PictureQualityAsk(PictureQuality picture, PerformanceMode performance) =>
        picture != PictureQuality.Auto ? "set" : performance == PerformanceMode.Quality ? "detail" : null;
}

/// <summary>The settings of this session, loaded from the preferences and saved on change (initSettings).</summary>
public sealed class SettingsStore(Prefs prefs)
{
    private readonly Store<Settings> _store = new(new Settings());
    private Action? _unsubscribe;

    public Settings Get() => _store.Get();
    public void Set(Func<Settings, Settings> patch) => _store.Set(patch);
    public Action Subscribe(Action<Settings, Settings> fn, params Func<Settings, object?>[] keys) => _store.Subscribe(fn, keys);

    /// <summary>Overrides (such as "?theme=dark") apply to the session and are not saved until the user changes them.</summary>
    public void Init(JsonObject? overrides = null)
    {
        overrides ??= [];
        var saved = SettingsModel.Sanitise(prefs.GetPref(PrefKeys.Settings, new JsonObject()));
        var baseline = Merge(ToJson(new Settings()), saved);
        _unsubscribe?.Invoke();
        _store.Set(_ => FromJson(Merge((JsonObject)baseline.DeepClone(), overrides)));
        _unsubscribe = _store.Subscribe((s, prev) =>
        {
            var now = ToJson(s);
            var before = ToJson(prev);
            foreach (var (key, value) in now)
            {
                if (!overrides.ContainsKey(key) || !JsonNode.DeepEquals(value, before[key])) baseline[key] = value?.DeepClone();
            }

            prefs.SetPref(PrefKeys.Settings, baseline);
        });
    }

    private static JsonObject Merge(JsonObject into, JsonObject patch)
    {
        foreach (var (key, value) in patch) into[key] = value?.DeepClone();
        return into;
    }

    private static JsonObject ToJson(Settings s) => (JsonObject)JsonSerializer.SerializeToNode(s, Prefs.Json)!;
    private static Settings FromJson(JsonObject o) => o.Deserialize<Settings>(Prefs.Json)!;
}
