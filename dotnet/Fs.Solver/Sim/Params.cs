// src/sim/params.ts: SIM_PARAMS.
namespace Fs.Solver.Sim;

public enum EmberLoftMode
{
    [Wire("auto")] Auto,
    [Wire("briggs")] Briggs,
}

public static class SimParams
{
    public const double SolarIntervalS = 600;
    public const double MinuteS = 60;
    public const double CheckpointIntervalS = 1800;
    public const int CheckpointRing = 8;
    public const double CheckpointMaxBytes = 80e6;
    public const double SectorDeg = 22.5;
    public const double FastWindIntervalS = 60;
    public const double DtMaxS = 12;
    public const double SpinUpS = 900;
    public const int AutoTuneSteps = 30;
    public const int AutoTuneWarmupSteps = 10;
    public const double AutoTuneOverhead = 1.4;
    public const double AutoTuneStepS = 10;
    public const double AutoTuneBudgetS = 600;
    public const double AutoTuneBudgetRefS = 6 * 3600;
    public const double AutoTuneMinBudgetS = 60;
    public const int FrontRosBlock = 8;
    public const double HeadWindowS = 900;
    public const double MoistureMeanRadiusM = 2000;
    public const int NcHalfWidth = 2;
    public const EmberLoftMode EmberLoft = EmberLoftMode.Briggs;
    public const double HeadDirection = 0.8;
    public const double PyroCorrectionMinDirection = 0;
    public const double ResolvedHeadMinDirection = 0.8;
    public const int AtmosViewMaxCells = 150000;
    public const double KeyframeIntervalS = 300;
    public const double SnapshotMinWallMs = 40;
    public const double ChunkMs = 40;
    public const double StatusIntervalMs = 250;

    public static int MaxEmbersByTier(QualityTier tier) => tier == QualityTier.Fast ? 2000 : 4000;
    public static int DesktopDetailMaxEmbers(DesktopDetailLevel level) => 8000;
}
