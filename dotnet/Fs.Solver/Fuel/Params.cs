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

    /// <summary>Milliseconds in a Julian year.</summary>
    public static double YearMs => 365.25 * 86400 * 1000;
    public static double DayMs => 86400 * 1000;

    /// <summary>FUEL_PARAMS (shared: do not change it).</summary>
    public static FuelParams Default { get; } = new()
    {
        EndDateDefaultDays = 3,
        ActiveGraceDays = 1,
        RecordDedupeDays = 1,
        FireCountWindowYears = 30,
        TfiThreshold = TfiThreshold.MinSfaz,
        TfiAvoidYears = 50,
        TfiDefaultMinYears = 7,
        Patchiness = 0.6,
        PostFireWeightUnknownSeverity = 0.5,
        PostFireWeightHighSeverity = 1,
        PostFireWeightLowSeverity = 0,
        PostFireTsfMin = 1,
        PostFireTsfMax = 15,
        PostFireNsMult = 4,
        PostFireElMult = 2.5,
        PostFireKNsEl = 0.45,
        PostFireKSurfaceMult = 0.67,
        PostFireKBark = 0.02,
        PostFireWrfDelta = 1,
        PostFireWrfMin = 1.5,
        PostFireElHeightFactor = 0.25,
        EditBurnPatchiness = 1,
        HOEffTypeFactor = 0.8,
        WrfRidgeDelta = 0.5,
        WrfRidgeChmMaxM = 12,
        WrfLowCoverDelta = 1,
        WrfLowCoverThreshold = 0.3,
        WrfMin = 1.5,
        WrfMax = 6,
        CuringMonthly = [90, 95, 90, 80, 70, 55, 45, 45, 50, 60, 75, 85],
        CuringHighElevM = 1400,
        CuringHighElevDelta = 15,
        CuringDfSlope = 3,
        CuringDfRef = 5,
        CuringMin = 20,
        CuringMax = 100,
        UnderWoodlandChmMinM = 8,
        UnderWoodlandCoverMin = 0.1,
        CliffFlagFraction = 0.3,
        HeavyFuelFhsS = 3.5,
        HeavyFuelBarkHazard = 3,
        LaiCoverRatioMax = 1.5,
        FaBlendTpiEdgeM = 30,
        FaBlendAspectPeakDeg = 315,
        MoistureOffsetMin = -10,
        MoistureOffsetMax = 40,
        FreshwaterWetlandSplitM = 1200,
        InferCliffFraction = 0.5,
        InferCliffSlopeDeg = 55,
        InferCoverOpen = 0.15,
        InferCoverForest = 0.4,
        InferHeightShrubM = 3,
        InferHeightTreeM = 6,
        InferHeightWetForestM = 15,
        InferAlpineTreelineM = 1500,
        InferAlpineHeathM = 1850,
        InferWetGullyMaxSlopeDeg = 30,
    };

    /// <summary><c>resolveFuelParams(p)</c>: a copy of the defaults, then the override.</summary>
    public static FuelParams ResolveFuelParams(Action<FuelParams>? p = null)
    {
        FuelParams r = Default.Copy();
        // The TypeScript array is frozen: an override cannot write into the shared one.
        r.CuringMonthly = (double[])r.CuringMonthly.Clone();
        p?.Invoke(r);
        return r;
    }
}
