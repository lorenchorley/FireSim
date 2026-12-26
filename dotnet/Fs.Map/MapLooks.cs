// The graphical looks that the owner chose (docs/plans/dotnet/GRAPHICS.md), one switch each. A look changes the drawing only, never the fire.
// The same list as bridge/looks/looks.ts: MapLooksTests compares the two.
using System.Text.Json;

namespace Fs.Map;

/// <summary>One look: its number in GRAPHICS.md, its name, and whether the application can draw it now.</summary>
public sealed record MapLook(string Id, string Name, bool Built);

public static class MapLooks
{
    /// <summary>The key of the preference: a JSON list of ids, for example ["g4","g9"].</summary>
    public const string PreferenceKey = "looks";

    public static readonly IReadOnlyList<MapLook> All =
    [
        new("g4", "Flames with volume", true),
        new("g5", "Light from the fire", false),
        new("g6", "Hot air", false),
        new("g9", "Smoke with volume", true),
        new("g10", "Inside the smoke", false),
        new("g12", "Glowing embers", false),
        new("g13", "Ember storm", false),
        new("g15", "Trees that burn", false),
        new("g16", "Burnt ground", false),
        new("g17", "Real ground and rock", false),
        new("g19", "Real sky and storm cloud", false),
        new("g20", "Film camera", false),
    ];

    /// <summary>The known, built looks of a saved list, each once, in the order of <see cref="All"/>. Anything else is left out.</summary>
    public static string[] Clean(IEnumerable<string?>? ids)
    {
        var wanted = (ids ?? []).ToHashSet();
        return [.. All.Where(l => l.Built && wanted.Contains(l.Id)).Select(l => l.Id)];
    }

    /// <summary>The list with one look switched on or off.</summary>
    public static string[] With(IEnumerable<string?>? ids, string id, bool on) => Clean((ids ?? []).Where(i => i != id).Concat(on ? [id] : []));
}

/// <summary>What the looks do now. The times are on the graphics card (ms), null when the browser cannot measure them.</summary>
public sealed record LookStats(
    string? Unavailable, string[] On, string[] Drawn, double? Fps, double? SceneMs, double? MarchMs, double? ComposeMs, int Detail, int Drops, bool TooSlow, JsonElement? Volume = null);

/// <summary>The measured cost of one frame (ms) with these looks on; no look: today's drawing.</summary>
public sealed record LookCost(string[] Looks, double FrameMs, double P95Ms, double? GpuMs, double? SceneMs = null, double? MarchMs = null, double? ComposeMs = null, double? CpuMs = null);
