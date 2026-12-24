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
    public static IReadOnlyList<MoistureTypeDefaults> MoistureTypeDefaults => throw new NotImplementedException();
    public static MoistureCellParams LocalMoistureCellParams(FuelMap fuel, int k) => throw new NotImplementedException();
}
