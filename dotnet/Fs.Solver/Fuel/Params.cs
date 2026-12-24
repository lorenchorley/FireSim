// src/fuel/params.ts: FUEL_PARAMS. A Partial<FuelParams> is an Action on a copy.
namespace Fs.Solver.Fuel;

public sealed class FuelParams
{
    public required double EndDateDefaultDays { get; set; }
    public required double ActiveGraceDays { get; set; }
    public required double RecordDedupeDays { get; set; }
    public required double FireCountWindowYears { get; set; }
    public required TfiThreshold TfiThreshold { get; set; }
    public required double TfiAvoidYears { get; set; }
    public required double TfiDefaultMinYears { get; set; }
    public required double Patchiness { get; set; }
    public required double PostFireWeightUnknownSeverity { get; set; }
    public required double PostFireWeightHighSeverity { get; set; }
    public required double PostFireWeightLowSeverity { get; set; }
    public required double PostFireTsfMin { get; set; }
    public required double PostFireTsfMax { get; set; }
    public required double PostFireNsMult { get; set; }
    public required double PostFireElMult { get; set; }
    public required double PostFireKNsEl { get; set; }
    public required double PostFireKSurfaceMult { get; set; }
    public required double PostFireKBark { get; set; }
    public required double PostFireWrfDelta { get; set; }
    public required double PostFireWrfMin { get; set; }
    public required double PostFireElHeightFactor { get; set; }
    public required double EditBurnPatchiness { get; set; }
    public required double HOEffTypeFactor { get; set; }
    public required double WrfRidgeDelta { get; set; }
    public required double WrfRidgeChmMaxM { get; set; }
    public required double WrfLowCoverDelta { get; set; }
    public required double WrfLowCoverThreshold { get; set; }
    public required double WrfMin { get; set; }
    public required double WrfMax { get; set; }
    public required double[] CuringMonthly { get; set; }
    public required double CuringHighElevM { get; set; }
    public required double CuringHighElevDelta { get; set; }
    public required double CuringDfSlope { get; set; }
    public required double CuringDfRef { get; set; }
    public required double CuringMin { get; set; }
    public required double CuringMax { get; set; }
    public required double UnderWoodlandChmMinM { get; set; }
    public required double UnderWoodlandCoverMin { get; set; }
    public required double CliffFlagFraction { get; set; }
    public required double HeavyFuelFhsS { get; set; }
    public required double HeavyFuelBarkHazard { get; set; }
    public required double LaiCoverRatioMax { get; set; }
    public required double FaBlendTpiEdgeM { get; set; }
    public required double FaBlendAspectPeakDeg { get; set; }
    public required double MoistureOffsetMin { get; set; }
    public required double MoistureOffsetMax { get; set; }
    public required double FreshwaterWetlandSplitM { get; set; }
    public required double InferCliffFraction { get; set; }
    public required double InferCliffSlopeDeg { get; set; }
    public required double InferCoverOpen { get; set; }
    public required double InferCoverForest { get; set; }
    public required double InferHeightShrubM { get; set; }
    public required double InferHeightTreeM { get; set; }
    public required double InferHeightWetForestM { get; set; }
    public required double InferAlpineTreelineM { get; set; }
    public required double InferAlpineHeathM { get; set; }
    public required double InferWetGullyMaxSlopeDeg { get; set; }
    public FuelParams Copy() => (FuelParams)MemberwiseClone();

    public static double YearMs => throw new NotImplementedException();
    public static double DayMs => throw new NotImplementedException();
    /// <summary>FUEL_PARAMS (shared: do not change it).</summary>
    public static FuelParams Default => throw new NotImplementedException();
    /// <summary><c>resolveFuelParams(p)</c>: a copy of the defaults, then the override.</summary>
    public static FuelParams ResolveFuelParams(Action<FuelParams>? p = null) => throw new NotImplementedException();
}
