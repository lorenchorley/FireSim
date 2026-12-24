// src/fuel/catalogue.ts: the fuel types and fuel classes.
namespace Fs.Solver.Fuel;

public enum TfiThreshold
{
    [Wire("minSfaz")] MinSfaz,
    [Wire("minLmz")] MinLmz,
}

public sealed class ResolvedFuelClass : FuelTypeInfo
{
    public required int ClassId { get; set; }
    public required string ClassName { get; set; }
    public double? Lut { get; set; }
    public required double CuringOffset { get; set; }
    public MoistureOffsetIfKbdiBelow? MoistureOffsetIfKbdiBelow { get; set; }
    public GrassState? GrassStateFixed { get; set; }
    public required double TotalFineLoad { get; set; }
}

public static class Catalogue
{
    public const int ClassInfer = 255;
    /// <summary>FUEL_TYPES, indexed by <see cref="FuelType"/>.</summary>
    public static IReadOnlyList<FuelTypeInfo> FuelTypes => throw new NotImplementedException();
    public static IReadOnlyList<FuelClassInfo> FuelClasses => throw new NotImplementedException();
    public static int FuelClassCount => throw new NotImplementedException();

    public static ResolvedFuelClass ResolveClass(int classId) => throw new NotImplementedException();
    public static int GenericClassOf(FuelType type) => throw new NotImplementedException();
    public static string FuelColour(FuelType type) => throw new NotImplementedException();
    public static double TfiMinYears(ResolvedFuelClass cls, TfiThreshold threshold, double avoidYears) => throw new NotImplementedException();
}
