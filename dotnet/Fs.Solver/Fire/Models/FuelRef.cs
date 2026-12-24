// src/fire/models/fuelRef.ts: the reference fuel rows the models use, by type and class.
namespace Fs.Solver.Fire.Models;

public sealed class ModelFuelRow
{
    public required FuelFamily Family { get; set; }
    public required MoistureFamily MoistureFamily { get; set; }
    public required double S { get; set; }
    public required double Ns { get; set; }
    public required double El { get; set; }
    public required double Bark { get; set; }
    public required double Canopy { get; set; }
    public required double FhsS { get; set; }
    public required double FhsNs { get; set; }
    public required double FhsEl { get; set; }
    public required double HNs { get; set; }
    public required double HEl { get; set; }
    public required double HO { get; set; }
    public required double Cover { get; set; }
    public required double Lai { get; set; }
    public required double Wrf { get; set; }
    public required double GrassWaf { get; set; }
    public GrassState? GrassState { get; set; }
    public required bool WetSubmodel { get; set; }
    public required bool Spotting { get; set; }
    public required BarkClass BarkClass { get; set; }
    public required double TauF { get; set; }
    public required double Receptivity { get; set; }
    public required double CRef { get; set; }
}

public sealed class ModelClassOverrides
{
    public FuelFamily? Family { get; set; }
    public MoistureFamily? MoistureFamily { get; set; }
    public GrassState? GrassState { get; set; }
    public double? CuringOffset { get; set; }
    public double? Wrf { get; set; }
    public bool? Spotting { get; set; }
}

public static class FuelRef
{
    public static void RegisterFuelCatalogue(IReadOnlyDictionary<FuelType, FuelTypeInfo>? types, IReadOnlyList<FuelClassInfo>? classes = null) => throw new NotImplementedException();
    public static ModelFuelRow FuelRow(FuelType type) => throw new NotImplementedException();
    public static ModelClassOverrides? ClassOverrides(int? fuelClass) => throw new NotImplementedException();
    public static FuelFamily FamilyOf(FuelType type, int? fuelClass = null) => throw new NotImplementedException();
    public static MoistureFamily MoistureFamilyOf(FuelType type, int? fuelClass = null) => throw new NotImplementedException();
    public static double GrassWafFor(FuelType type, double cover) => throw new NotImplementedException();
    public static CellFuelParams CellParamsFromRow(FuelType type, ModelFuelRow row, bool grassReference = false) => throw new NotImplementedException();
    public static CellFuelParams GenericCellParams(FuelType type) => throw new NotImplementedException();
}
