// src/sim/engineInfo.ts: the texts and figures of the engine panel.
// The class is EngineInfoText: Core has the EngineInfo type.
namespace Fs.Solver.Sim;

public sealed class AutoTuneDecision
{
    public required double StepMs { get; set; }
    [WireNull] public double? WarmupMeanMs { get; set; }
    public required double PredictedS { get; set; }
    public required double BudgetS { get; set; }
    public required QualityTier Chosen { get; set; }
}

/// <summary>The part of SIM_PARAMS that autoTuneDecision reads.</summary>
public sealed class AutoTuneParams
{
    public int AutoTuneWarmupSteps { get; set; } = SimParams.AutoTuneWarmupSteps;
    public double AutoTuneOverhead { get; set; } = SimParams.AutoTuneOverhead;
    public double AutoTuneStepS { get; set; } = SimParams.AutoTuneStepS;
    public double AutoTuneBudgetS { get; set; } = SimParams.AutoTuneBudgetS;
    public double AutoTuneBudgetRefS { get; set; } = SimParams.AutoTuneBudgetRefS;
    public double AutoTuneMinBudgetS { get; set; } = SimParams.AutoTuneMinBudgetS;
}

public static class EngineInfoText
{
    public const double FastTierStepS = 10;
    public const double MemoryRefreshWallMs = 30000;

    public static string SpreadModelName(FuelFamily family, HeathModel heathModel) => throw new NotImplementedException();
    public static SpreadModelUse[] SpreadModelUse(byte[] type, byte[]? fuelClass, HeathModel heathModel) => throw new NotImplementedException();
    public static double MedianStampS(WeatherSeries series) => throw new NotImplementedException();
    public static AutoTuneDecision AutoTuneDecision(double[] stepTimesMs, double durationS, AutoTuneParams? P = null) => throw new NotImplementedException();
    public static string FormatWallDuration(double s) => throw new NotImplementedException();
    public static string TierReasonText(QualityTier tier, TierCause cause, EngineAutoTune? autoTune, double? changedAt, double durationS) => throw new NotImplementedException();
    public static string AutoTuneEventText(AutoTuneDecision d) => throw new NotImplementedException();
    public static string FormatSimTime(double s) => throw new NotImplementedException();
    public static EngineMemoryInfo EngineMemory(SimMemoryReport report, double measuredAt) => throw new NotImplementedException();
}
