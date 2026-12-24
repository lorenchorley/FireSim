// src/sim/perfStats.ts: the performance monitor of the engine panel.
namespace Fs.Solver.Sim;

/// <summary>AIR_LIMIT.</summary>
public static class AirLimit
{
    public const int CflH = 0;
    public const int CflV = 1;
    public const int Cap = 2;
    public const int User = 3;
}

public sealed class PerfReportInput
{
    public required double NowMs { get; set; }
    public required double StepStartMs { get; set; }
    public required double SpinUpWallS { get; set; }
    public required double BurningCells { get; set; }
}

public sealed class PerfStats
{
    public const int MaxPerfEvents = 8;
    public static IReadOnlyList<PerfModuleId> PerfModuleIds => throw new NotImplementedException();
    /// <summary>PERF_LAP_MODULE: lap name to module index.</summary>
    public static IReadOnlyDictionary<string, int> PerfLapModule => throw new NotImplementedException();
    public static int LapModuleIndex(string name) => throw new NotImplementedException();

    public PerfStats(Func<double>? epochNow = null) => throw new NotImplementedException();

    public void StartTier() => throw new NotImplementedException();
    public void AddLap(string name, double ms) => throw new NotImplementedException();
    public void NoteAirStep(int limit, double windH, double windV, int projectionCycles) => throw new NotImplementedException();
    public void NoteFireSubSteps(int n) => throw new NotImplementedException();
    public void NoteRecomputed(double seconds) => throw new NotImplementedException();
    public void EndStep(double startMs, double endMs, double dtS, double simT) => throw new NotImplementedException();
    public void NoteRewind() => throw new NotImplementedException();
    public void NoteRestore() => throw new NotImplementedException();
    public void NoteTierSwitch() => throw new NotImplementedException();
    public void Event(PerfEventKind kind, double simS, string text) => throw new NotImplementedException();
    public PerfEvent[] DrainEvents() => throw new NotImplementedException();
    public double RetainedBytes() => throw new NotImplementedException();
    public EnginePerfInfo Report(PerfReportInput o) => throw new NotImplementedException();
}
