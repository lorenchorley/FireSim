// What this phone is, for the "Simulation debug statistics" screen. From src/ui/deviceInfo.ts. The page reads the browser
// (wwwroot/js/device.js); what its answers mean is decided here. A reduced user agent ("Android 10; K") hides the model and
// the Android version: that is said, not guessed. Nothing here is a serial number or an advertising id.
using System.Text.RegularExpressions;

namespace Fs.App;

public sealed record BrandVersion(string? Brand, string? Version);

public sealed record Battery(double Level, bool Charging);

public sealed record StorageUse(double Usage, double Quota);

/// <summary>What the page read of the facts that are cheap to read again. Missing means "the browser has no such thing".</summary>
public sealed record DeviceRawNow
{
    /// <summary>"web", or "windows" in a WebView2 window.</summary>
    public string Shell { get; init; } = "web";
    public string? UserAgent { get; init; }
    public double? Cores { get; init; }
    public double? MemoryGb { get; init; }
    public double? TouchPoints { get; init; }
    public double? ScreenWidth { get; init; }
    public double? ScreenHeight { get; init; }
    public double? WindowWidth { get; init; }
    public double? WindowHeight { get; init; }
    public double? PixelRatio { get; init; }
    public BrandVersion[]? Brands { get; init; }
    public bool HintsPresent { get; init; }
    public string? HintPlatform { get; init; }
    public bool? ReducedMotion { get; init; }
    public bool? MoreContrast { get; init; }
    public bool? DarkScheme { get; init; }
}

public sealed record RawHints(string? Model, string? PlatformVersion, string? Architecture, string? Bitness, BrandVersion[]? FullVersionList);

public sealed record RawBattery(double? Level, bool Charging);

public sealed record RawStorage(double? Usage, double? Quota);

/// <summary>What the page read of the slow facts.</summary>
public sealed record DeviceRawLater
{
    public RawHints? Hints { get; init; }
    public RawBattery? Battery { get; init; }
    public RawStorage? Storage { get; init; }
    /// <summary>The times of 31 animation frames (ms), or null when frames did not come in time.</summary>
    public double[]? FrameTimes { get; init; }
    public GlInfo? Gl { get; init; }
    public GpuInfo? Gpu { get; init; }
    public bool Wasm { get; init; }
    public bool Simd { get; init; }
    public bool SharedArrayBuffer { get; init; }
    public bool? CrossOriginIsolated { get; init; }
    public bool OffscreenCanvas { get; init; }
    public bool ModuleWorkers { get; init; }
}

public sealed record UaFacts(string? Model, string? AndroidVersion, string? Chromium, bool Webview, bool Reduced);

public sealed record DeviceNow
{
    public string Platform { get; init; } = "web";
    public string UserAgent { get; init; } = "";
    public UaFacts Ua { get; init; } = new(null, null, null, false, false);
    public double? Cores { get; init; }
    /// <summary>navigator.deviceMemory in GB: a coarse bucket, not the real size.</summary>
    public double? MemoryGb { get; init; }
    public double? TouchPoints { get; init; }
    public (double Width, double Height)? ScreenCss { get; init; }
    public (double Width, double Height)? WindowCss { get; init; }
    public double? PixelRatio { get; init; }
    public string[] Brands { get; init; } = [];
    public bool HintsPresent { get; init; }
    public string? HintPlatform { get; init; }
    public bool? ReducedMotion { get; init; }
    public bool? MoreContrast { get; init; }
    public bool? DarkScheme { get; init; }
}

public sealed record HighHints(string? Model, string? PlatformVersion, string? Architecture, string? Bitness, string[] FullVersions);

public sealed record GlInfo(
    bool Ok, string? Vendor = null, string? Renderer = null, double? MaxTextureSize = null, bool FloatTargets = false,
    bool HalfFloatTargets = false, bool FloatLinear = false, string[]? Compressed = null);

public sealed record GpuAdapterInfo(string? Vendor, string? Architecture);

public sealed record GpuInfo(bool Present, GpuAdapterInfo? Adapter);

public sealed record DeviceLater
{
    public HighHints? Hints { get; init; }
    public Battery? Battery { get; init; }
    public StorageUse? Storage { get; init; }
    public double? RefreshHz { get; init; }
    public GlInfo Gl { get; init; } = new(false);
    public GpuInfo Gpu { get; init; } = new(false, null);
    public bool Wasm { get; init; }
    public bool Simd { get; init; }
    public bool SharedArrayBuffer { get; init; }
    public bool? CrossOriginIsolated { get; init; }
    public bool OffscreenCanvas { get; init; }
    public bool ModuleWorkers { get; init; }
}

/// <summary>Model and maker are null when neither the Client Hints nor the user agent name the model.</summary>
public sealed record PhoneIdentity(
    string? Model, string? Maker, string ModelFrom, string? AndroidVersion, int? ApiLevel, string AndroidFrom, string? Chromium, bool Webview);

public static partial class DeviceInfo
{
    [GeneratedRegex(@"Android\s+([0-9.]+)(?:;\s*([^;)]*))?")]
    private static partial Regex AndroidRe();

    [GeneratedRegex(@"\s*Build/\S*")]
    private static partial Regex BuildRe();

    [GeneratedRegex(@"(?:Chrome|CriOS)/([0-9]+(?:\.[0-9]+){0,3})")]
    private static partial Regex ChromeRe();

    [GeneratedRegex(@"^[0-9]+\.0\.0\.0$")]
    private static partial Regex ZeroedRe();

    [GeneratedRegex(@";\s*wv\)")]
    private static partial Regex WvRe();

    [GeneratedRegex("not.?a.?brand", RegexOptions.IgnoreCase)]
    private static partial Regex NotABrandRe();

    public static UaFacts ParseUserAgent(string ua)
    {
        var m = AndroidRe().Match(ua);
        var model = m.Success && m.Groups[2].Success ? BuildRe().Replace(m.Groups[2].Value, "", 1).Trim() : "";
        var reduced = model == "K";
        var cm = ChromeRe().Match(ua);
        var c = cm.Success ? cm.Groups[1].Value : null;
        return new UaFacts(
            !reduced && model.Length > 0 ? model : null,
            !reduced && m.Success ? m.Groups[1].Value : null,
            c is not null && ZeroedRe().IsMatch(c) ? c.Split('.')[0] : c,
            WvRe().IsMatch(ua),
            reduced);
    }

    /// <summary>Android API level of a release ("13" gives 33, "8.1" gives 27); null for a version this table does not know.</summary>
    public static int? ApiLevelOf(string? version)
    {
        if (string.IsNullOrEmpty(version)) return null;
        var parts = version.Split('.').Select(JsNumber).ToArray();
        var maj = parts[0];
        var min = parts.Length > 1 ? parts[1] : 0;
        if (!double.IsFinite(maj) || maj < 5) return null;
        if (maj == 5) return min >= 1 ? 22 : 21;
        if (maj == 6) return 23;
        if (maj == 7) return min >= 1 ? 25 : 24;
        if (maj == 8) return min >= 1 ? 27 : 26;
        if (maj == 12) return min >= 1 ? 32 : 31; // 12L / 12.1 is API 32
        if (maj <= 11) return Convert.ToInt32(maj) + 19;
        return maj <= 16 ? Convert.ToInt32(maj) + 20 : null; // 13 is API 33 (32 was the 12L release)
    }

    // Number() of a part of a version: the empty string is 0.
    private static double JsNumber(string s) =>
        s.Length == 0 ? 0 : double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : double.NaN;

    private static readonly (Regex Re, string Maker)[] Makers =
    [
        (new(@"^(Pixel|Nexus)", RegexOptions.IgnoreCase), "Google"),
        (new(@"^(SM-|GT-|SAMSUNG)", RegexOptions.IgnoreCase), "Samsung"),
        (new(@"^(Redmi|POCO|Mi |M[0-9]{4})", RegexOptions.IgnoreCase), "Xiaomi"),
        (new(@"^(moto|XT[0-9]{4})", RegexOptions.IgnoreCase), "Motorola"),
        (new(@"^(XQ-|SO-|SOG)", RegexOptions.IgnoreCase), "Sony"),
        (new(@"^(OnePlus|CPH|IN[0-9]{4}|LE[0-9]{4})", RegexOptions.IgnoreCase), "OnePlus or OPPO"),
    ];

    /// <summary>The maker, guessed from the start of a model name (the WebView never says it); null when not in a short list.</summary>
    public static string? MakerOf(string? model) =>
        string.IsNullOrEmpty(model) ? null : Makers.FirstOrDefault(x => x.Re.IsMatch(model)).Maker;

    private static double? Pos(double? v) => v is { } x && double.IsFinite(x) && x > 0 ? x : null;

    private static (double, double)? Pair(double? a, double? b) => Pos(a) is { } x && Pos(b) is { } y ? (x, y) : null;

    private static string[] Named(BrandVersion[]? list) =>
        (list ?? []).Where(b => b.Brand is { Length: > 0 } && b.Version is { Length: > 0 } && !NotABrandRe().IsMatch(b.Brand)).Select(b => $"{b.Brand} {b.Version}").ToArray();

    /// <summary>`android` is true in the Android app, where the page itself cannot say it.</summary>
    public static DeviceNow Now(DeviceRawNow raw, bool android = false)
    {
        var ua = raw.UserAgent ?? "";
        return new DeviceNow
        {
            Platform = android ? "android" : raw.Shell,
            UserAgent = ua,
            Ua = ParseUserAgent(ua),
            Cores = Pos(raw.Cores),
            MemoryGb = Pos(raw.MemoryGb),
            TouchPoints = raw.TouchPoints,
            ScreenCss = Pair(raw.ScreenWidth, raw.ScreenHeight),
            WindowCss = Pair(raw.WindowWidth, raw.WindowHeight),
            PixelRatio = Pos(raw.PixelRatio),
            Brands = (raw.Brands ?? []).Where(b => !NotABrandRe().IsMatch(b.Brand ?? "")).Select(b => $"{b.Brand} {b.Version}").ToArray(),
            HintsPresent = raw.HintsPresent,
            HintPlatform = raw.HintPlatform,
            ReducedMotion = raw.ReducedMotion,
            MoreContrast = raw.MoreContrast,
            DarkScheme = raw.DarkScheme,
        };
    }

    public static Battery? CleanBattery(RawBattery? b) => b?.Level is { } level && double.IsFinite(level) ? new Battery(level, b.Charging) : null;

    public static StorageUse? CleanStorage(RawStorage? s) => s is not null && Pos(s.Usage) is { } u && Pos(s.Quota) is { } q ? new StorageUse(u, q) : null;

    /// <summary>The median interval of the frame times as Hz.</summary>
    public static double? RefreshHz(double[]? times)
    {
        if (times is not { Length: > 1 }) return null;
        var d = new double[times.Length - 1];
        for (var i = 0; i < d.Length; i++) d[i] = times[i + 1] - times[i];
        Array.Sort(d);
        var med = d[d.Length >> 1];
        return med > 0 ? Math.Floor(1000 / med + 0.5) : null;
    }

    private static string? Text(string? s) => string.IsNullOrEmpty(s) ? null : s;

    public static DeviceLater Later(DeviceRawLater raw)
    {
        var gl = raw.Gl ?? new GlInfo(false);
        var adapter = raw.Gpu?.Adapter;
        return new DeviceLater
        {
            Hints = raw.Hints is { } h ? new HighHints(Text(h.Model), Text(h.PlatformVersion), Text(h.Architecture), Text(h.Bitness), Named(h.FullVersionList)) : null,
            Battery = CleanBattery(raw.Battery),
            Storage = CleanStorage(raw.Storage),
            RefreshHz = RefreshHz(raw.FrameTimes),
            Gl = gl with { Vendor = Text(gl.Vendor), Renderer = Text(gl.Renderer), MaxTextureSize = Pos(gl.MaxTextureSize), Compressed = gl.Compressed ?? [] },
            Gpu = new GpuInfo(raw.Gpu?.Present ?? false, adapter is null ? null : new GpuAdapterInfo(Text(adapter.Vendor), Text(adapter.Architecture))),
            Wasm = raw.Wasm,
            Simd = raw.Simd,
            SharedArrayBuffer = raw.SharedArrayBuffer,
            CrossOriginIsolated = raw.CrossOriginIsolated,
            OffscreenCanvas = raw.OffscreenCanvas,
            ModuleWorkers = raw.ModuleWorkers,
        };
    }

    /// <summary>What the user agent and the Client Hints say about the phone together (the hints win: they are not reduced).</summary>
    public static PhoneIdentity PhoneIdentity(DeviceNow now, DeviceLater? later)
    {
        var h = later?.Hints;
        var onAndroid = now.HintPlatform == "Android" || now.Platform.Contains("android", StringComparison.OrdinalIgnoreCase) || now.Ua.AndroidVersion is not null || now.Ua.Reduced;
        var model = h?.Model ?? now.Ua.Model;
        var modelFrom = h?.Model is not null ? "client hints" : now.Ua.Model is not null ? "user agent" : now.Ua.Reduced ? "hidden" : "none";
        var hintVersion = onAndroid && h?.PlatformVersion is { } pv ? Regex.Replace(pv, @"(\.0)+$", "") : null;
        var hinted = !string.IsNullOrEmpty(hintVersion);
        var androidVersion = hinted ? hintVersion : now.Ua.AndroidVersion;
        var androidFrom = hinted ? "client hints" : now.Ua.AndroidVersion is not null ? "user agent" : now.Ua.Reduced ? "hidden" : "none";
        string? Pick(string re) => h?.FullVersions.FirstOrDefault(v => Regex.IsMatch(v, re, RegexOptions.IgnoreCase));
        var full = Pick("webview") ?? Pick("^chromium") ?? Pick("chrome");
        var chromium = full is not null ? Regex.Replace(full, @"^.*\s", "") : now.Ua.Chromium;
        var webview = now.Ua.Webview || now.Brands.Concat(h?.FullVersions ?? []).Any(b => b.Contains("webview", StringComparison.OrdinalIgnoreCase));
        return new PhoneIdentity(model, MakerOf(model), modelFrom, androidVersion, ApiLevelOf(androidVersion), androidFrom, chromium, webview);
    }
}
