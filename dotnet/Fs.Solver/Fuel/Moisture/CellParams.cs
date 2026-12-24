// src/fuel/moisture/cellParams.ts: the fuel properties the moisture model reads.
namespace Fs.Solver.Fuel.Moisture;

/// <summary>The fields of <see cref="CellFuelParams"/> that the moisture model uses.</summary>
public sealed class MoistureCellParams
{
    public required FuelType Type { get; set; }
    public required FuelFamily Family { get; set; }
    public required MoistureFamily MoistureFamily { get; set; }
    public required double Cover { get; set; }
    public required double Lai { get; set; }
    public required double Wrf { get; set; }
    public required double CRef { get; set; }
    public required double MoistureOffset { get; set; }
    public bool? CoverFromChm { get; set; }
}

public delegate MoistureCellParams MoistureCellResolver(FuelMap fuel, int k);

public sealed class MoistureTypeDefaults
{
    public required FuelFamily Family { get; set; }
    public required MoistureFamily MoistureFamily { get; set; }
    public required double Cover { get; set; }
    public required double Lai { get; set; }
    public required double Wrf { get; set; }
    public required double CRef { get; set; }
}

public static class CellParams
{
    /// <summary>MOISTURE_TYPE_DEFAULTS, indexed by <see cref="FuelType"/>.</summary>
    public static IReadOnlyList<MoistureTypeDefaults> MoistureTypeDefaults { get; } =
    [
        Row(FuelFamily.None, MoistureFamily.None, 0, 0, 1, 0), // NonFuel
        Row(FuelFamily.None, MoistureFamily.None, 0, 0, 1, 0), // Water
        Row(FuelFamily.Grass, MoistureFamily.Grass, 0, 0, 1.2, 0), // Grassland
        Row(FuelFamily.Grass, MoistureFamily.Grass, 0.3, 1.0, 2.5, 0.3), // GrassyWoodland
        Row(FuelFamily.Vesta2, MoistureFamily.Forest, 0.6, 1.5, 3.5, 0.6), // DryForestShrubby
        Row(FuelFamily.Vesta2, MoistureFamily.Forest, 0.5, 1.2, 3.0, 0.5), // DryForestGrassy
        Row(FuelFamily.Vesta2, MoistureFamily.WetForest, 0.8, 2.5, 4.5, 0.8), // WetForest
        Row(FuelFamily.Vesta2, MoistureFamily.WetForest, 0.95, 4.0, 5.0, 0.95), // Rainforest
        Row(FuelFamily.Heath, MoistureFamily.Heath, 0.1, 0.5, 1.5, 0), // Heath
        Row(FuelFamily.Heath, MoistureFamily.Heath, 0, 0.3, 1.5, 0), // AlpineHeathGrass
        Row(FuelFamily.Vesta2, MoistureFamily.Forest, 0.5, 1.2, 2.5, 0.5), // SnowGumWoodland
        Row(FuelFamily.Pine, MoistureFamily.Pine, 0.8, 3.0, 4.0, 0.8), // PinePlantation
        Row(FuelFamily.Grass, MoistureFamily.Grass, 0.3, 1.0, 1.5, 0.3), // Urban
    ];

    static MoistureTypeDefaults Row(FuelFamily family, MoistureFamily moistureFamily, double cover, double lai, double wrf, double cRef) =>
        new() { Family = family, MoistureFamily = moistureFamily, Cover = cover, Lai = lai, Wrf = wrf, CRef = cRef };

    public static MoistureCellParams LocalMoistureCellParams(FuelMap fuel, int k)
    {
        var type = (FuelType)fuel.Type[k];
        MoistureTypeDefaults d = MoistureTypeDefaults[fuel.Type[k] < MoistureTypeDefaults.Count ? fuel.Type[k] : (int)FuelType.NonFuel];
        double cc = k < fuel.CanopyCover.Length ? fuel.CanopyCover[k] : double.NaN;
        double cover = double.IsFinite(cc) ? Math.Min(1, Math.Max(0, cc)) : d.Cover;
        double lai = d.Cover > 0 ? (d.Lai * cover) / d.Cover : d.Lai;
        double w = fuel.Wrf is { } wrfs && k < wrfs.Length ? wrfs[k] : double.NaN;
        double off = fuel.MoistureOffset is { } offs && k < offs.Length ? offs[k] : double.NaN;
        return new MoistureCellParams
        {
            Type = type,
            Family = d.Family,
            MoistureFamily = d.MoistureFamily,
            Cover = cover,
            Lai = lai,
            Wrf = w > 0 ? w : d.Wrf,
            CRef = d.CRef,
            MoistureOffset = double.IsFinite(off) ? off : 0,
        };
    }
}
