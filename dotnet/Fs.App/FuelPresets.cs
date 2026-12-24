// The fuel-brush presets: plain fuel observations as FuelEdit changes. From src/ui/fuelPresets.ts.
namespace Fs.App;

/// <summary>The fields of a FuelEdit that a preset changes.</summary>
public sealed record FuelChanges
{
    public double? SurfaceHazardDelta { get; init; }
    public double? NearSurfaceHazardDelta { get; init; }
    public double? ElevatedHazardDelta { get; init; }
    public double? BarkHazardDelta { get; init; }
    public double? ElevatedHeight { get; init; }
    public FuelType? SetType { get; init; }
    public double? SetTimeSinceFire { get; init; }
    public double? MoistureDelta { get; init; }
}

public sealed record FuelPreset(string Id, string Label, string Description, string Colour, FuelChanges Changes);

public static class FuelPresets
{
    public static readonly IReadOnlyList<FuelPreset> FUEL_PRESETS =
    [
        new("litter", "More leaf litter", "Deep bark and leaf litter on the ground (+1 surface hazard).", "#b7791f", new() { SurfaceHazardDelta = 1 }),
        new("shrubs", "Denser understorey", "Thick shrubs and saplings that carry flame up into the trees.", "#2f9e44",
            new() { ElevatedHazardDelta = 1.5, NearSurfaceHazardDelta = 0.5, ElevatedHeight = 2.5 }),
        new("stringybark", "Stringybark", "Fibrous bark — the main source of long-range embers (+2 bark hazard).", "#c2410c", new() { BarkHazardDelta = 2 }),
        new("less", "Less fuel (burnt / HR)", "Recently burnt or hazard-reduced ground: little litter, few shrubs.", "#868e96",
            new() { SetTimeSinceFire = 1, SurfaceHazardDelta = -2, NearSurfaceHazardDelta = -1.5, ElevatedHazardDelta = -2 }),
        new("nofuel", "Road / track / rock", "No fuel: fire trail, road, rock shelf or cleared break.", "#495057", new() { SetType = FuelType.NonFuel }),
        new("wetter", "Wetter (gully / seepage)", "Damp ground the model missed: +8 points of litter moisture.", "#1c7ed6", new() { MoistureDelta = 8 }),
    ];

    public static FuelPreset PresetById(string id) => FUEL_PRESETS.FirstOrDefault(p => p.Id == id) ?? FUEL_PRESETS[0];

    /// <summary>The fuel edit for a brush tap (circle) or a painted stroke (union of discs as one polygon).</summary>
    public static FuelEdit FuelEditFor(string presetId, IReadOnlyList<(double X, double Y)> stroke, double radius, string id)
    {
        var c = PresetById(presetId).Changes;
        BrushShape shape = stroke.Count <= 1
            ? new BrushShape.Circle { X = stroke[0].X, Y = stroke[0].Y, Radius = radius }
            : new BrushShape.Polygon { Points = [.. BrushGeometry.StrokeToPolygon(stroke, radius)] };
        return new FuelEdit
        {
            Id = id, Shape = shape, SurfaceHazardDelta = c.SurfaceHazardDelta, NearSurfaceHazardDelta = c.NearSurfaceHazardDelta,
            ElevatedHazardDelta = c.ElevatedHazardDelta, BarkHazardDelta = c.BarkHazardDelta, ElevatedHeight = c.ElevatedHeight,
            SetType = c.SetType, SetTimeSinceFire = c.SetTimeSinceFire, MoistureDelta = c.MoistureDelta,
        };
    }
}
