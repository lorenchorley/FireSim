// src/sim/perfStats.ts: the timing statistics of the engine panel. Nothing here is read by the physics.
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

    static readonly PerfModuleId[] ModuleIds =
    [
        PerfModuleId.Air, PerfModuleId.Fire, PerfModuleId.Coupling, PerfModuleId.Embers, PerfModuleId.Moisture,
        PerfModuleId.Detectors, PerfModuleId.Picture, PerfModuleId.Checkpoints, PerfModuleId.Other,
    ];

    const int M = 9;
    const int Other = M - 1;

    static readonly Dictionary<string, int> LapModules = new(StringComparer.Ordinal)
    {
        ["atmosphere"] = 0,
        ["firePrepare"] = 1,
        ["fireStep"] = 1,
        ["fireMasks"] = 1,
        ["fireMinute"] = 1,
        ["surfaceWind"] = 2,
        ["fireHeat"] = 2,
        ["embers"] = 3,
        ["solarMoisture"] = 4,
        ["diagnostics"] = 5,
        ["explain"] = 5,
        ["snapshot"] = 6,
        ["checkpoint"] = 7,
        ["records"] = Other,
        ["stamps"] = Other,
        ["weatherNight"] = Other,
    };

    public static IReadOnlyList<PerfModuleId> PerfModuleIds => ModuleIds;

    /// <summary>PERF_LAP_MODULE: lap name to module index.</summary>
    public static IReadOnlyDictionary<string, int> PerfLapModule => LapModules;

    public static int LapModuleIndex(string name) => LapModules.TryGetValue(name, out int i) ? i : Other;

    const int Bins = 64; // 1-second bins: the 60 s window, the current second and some slack
    const int Ch = 2 + M; // channels per bin: busy ms, simulated s, then one per module (ms)
    const int Ring = 128;
    const int History = 20;
    const double WindowBusyMs = 10_000;
    const double SampleBusyMs = 30_000;
    const double MinBusyMs = 100;
    const double LongStepMs = 250;
    const double SlowStepMs = 100;
    const int BurstSteps = 5;
    const double BurstGapMs = 10_000;
    const int MaxEventText = 120;
    const int EventBudget = 750;
    const int EventOverhead = 80;

    // since the tier started
    int steps;
    double simS;
    double busyMs;
    double firstStartMs = double.NaN;
    double nowS = double.NaN;
    double minS = double.PositiveInfinity;
    double maxS;
    int over100;
    int over250;
    readonly double[] modMs = new double[M];
    readonly double[] lap = new double[M];
    readonly float[] ring = new float[Ring];
    readonly float[] sorted = new float[Ring];
    int ringN;
    int ringHead;
    readonly double[] bins = new double[Bins * Ch];
    readonly double[] binId = new double[Bins];
    readonly double[] w10 = new double[Ch];
    readonly double[] w60 = new double[Ch];
    double tumbleBusy;
    double tumbleSim;
    double best10 = double.NaN;
    double worst10 = double.NaN;
    double sampleBusy;
    double sampleSim;
    readonly double[] history = new double[History];
    int historyN;
    int airSteps;
    readonly double[] limits = new double[4];
    double maxWindH = double.NaN;
    double maxWindV = double.NaN;
    double cycles;
    double subSteps;
    int burstN;
    double burstMax;
    double burstLastMs = double.NegativeInfinity;
    bool burstTold;

    // the run
    int rewinds;
    double recomputedS;
    int tierSwitches;
    int restores;
    int seq;
    readonly List<PerfEvent> events = new();

    readonly Func<double> epochNow;

    /// <summary><paramref name="epochNow"/> stamps events with the wall clock (ms since the epoch).</summary>
    public PerfStats(Func<double>? epochNow = null)
    {
        this.epochNow = epochNow ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        Array.Fill(binId, -1);
    }

    /// <summary>The atmosphere was (re)built: everything "since the tier started" begins again.</summary>
    public void StartTier()
    {
        steps = 0;
        simS = 0;
        busyMs = 0;
        firstStartMs = double.NaN;
        nowS = double.NaN;
        minS = double.PositiveInfinity;
        maxS = 0;
        over100 = 0;
        over250 = 0;
        Array.Clear(modMs);
        Array.Clear(lap);
        ringN = 0;
        ringHead = 0;
        Array.Clear(bins);
        Array.Fill(binId, -1);
        tumbleBusy = 0;
        tumbleSim = 0;
        best10 = double.NaN;
        worst10 = double.NaN;
        sampleBusy = 0;
        sampleSim = 0;
        historyN = 0;
        airSteps = 0;
        Array.Clear(limits);
        maxWindH = double.NaN;
        maxWindV = double.NaN;
        cycles = 0;
        subSteps = 0;
        burstN = 0;
        burstTold = false;
    }

    /// <summary>One lap of the step in progress.</summary>
    public void AddLap(string name, double ms) => lap[LapModuleIndex(name)] += ms;

    /// <summary>An air step of a 3-D tier was taken: what limited its length, the wind maxima and the projection cycles.</summary>
    public void NoteAirStep(int limit, double windH, double windV, int projectionCycles)
    {
        airSteps++;
        if (limit >= 0 && limit < 4) limits[limit]++;
        if (!(windH <= maxWindH)) maxWindH = windH;
        if (!(windV <= maxWindV)) maxWindV = windV;
        cycles += projectionCycles;
    }

    public void NoteFireSubSteps(int n) => subSteps += n;

    public void NoteRecomputed(double seconds) => recomputedS += seconds;

    /// <summary>A whole coupled step is done.</summary>
    public void EndStep(double startMs, double endMs, double dtS, double simT)
    {
        double wall = endMs > startMs ? endMs - startMs : 0;
        if (steps == 0 || !double.IsFinite(firstStartMs)) firstStartMs = startMs;
        steps++;
        simS += dtS;
        busyMs += wall;
        nowS = dtS;
        if (dtS < minS) minS = dtS;
        if (dtS > maxS) maxS = dtS;
        ring[ringHead] = (float)wall;
        ringHead = (ringHead + 1) % Ring;
        if (ringN < Ring) ringN++;
        if (wall > SlowStepMs) over100++;
        if (wall > LongStepMs)
        {
            over250++;
            NoteLongStep(wall, endMs, simT);
        }
        // The part of the whole step no lap covers is 'other'.
        double laps = 0;
        for (int m = 0; m < M; m++) laps += lap[m];
        if (wall > laps) lap[Other] += wall - laps;
        double id = Math.Floor(endMs / 1000);
        int slot = Slot(id);
        int o = slot * Ch;
        if (binId[slot] != id)
        {
            Array.Clear(bins, o, Ch);
            binId[slot] = id;
        }
        bins[o] += wall;
        bins[o + 1] += dtS;
        for (int m = 0; m < M; m++)
        {
            double v = lap[m];
            modMs[m] += v;
            bins[o + 2 + m] += v;
            lap[m] = 0;
        }
        // Tumbling windows of busy time: the best and worst 10 s, and the 20-sample history (one per 30 s).
        tumbleBusy += wall;
        tumbleSim += dtS;
        if (tumbleBusy >= WindowBusyMs)
        {
            double s = tumbleSim / (tumbleBusy / 1000);
            if (!(s <= best10)) best10 = s;
            if (!(s >= worst10)) worst10 = s;
            tumbleBusy = 0;
            tumbleSim = 0;
        }
        sampleBusy += wall;
        sampleSim += dtS;
        if (sampleBusy >= SampleBusyMs)
        {
            double s = sampleSim / (sampleBusy / 1000);
            if (historyN == History)
            {
                Array.Copy(history, 1, history, 0, History - 1);
                history[History - 1] = s;
            }
            else history[historyN++] = s;
            sampleBusy = 0;
            sampleSim = 0;
        }
    }

    static int Slot(double id) => FsConv.ToInt32((id % Bins + Bins) % Bins);

    void NoteLongStep(double wall, double endMs, double simT)
    {
        if (burstN == 0 || endMs - burstLastMs > BurstGapMs)
        {
            burstN = 0;
            burstMax = 0;
            burstTold = false;
        }
        burstN++;
        burstLastMs = endMs;
        if (wall > burstMax) burstMax = wall;
        if (!burstTold && burstN >= BurstSteps)
        {
            burstTold = true;
            Event(PerfEventKind.LongSteps, simT, $"{JsText.Number(burstN)} steps close together each took over {JsText.Number(LongStepMs)} ms; the slowest took {JsText.Number(FsConv.Round(burstMax))} ms.");
        }
    }

    public void NoteRewind() => rewinds++;

    public void NoteRestore() => restores++;

    public void NoteTierSwitch() => tierSwitches++;

    /// <summary>Queue an event for the next snapshot; the oldest go when more than eight wait.</summary>
    public void Event(PerfEventKind kind, double simS, string text)
    {
        events.Add(new PerfEvent
        {
            Seq = ++seq,
            Kind = kind,
            SimS = double.IsFinite(simS) ? FsConv.Round(simS) : 0,
            WallMs = FsConv.Round(epochNow()),
            Text = text.Length > MaxEventText ? text[..(MaxEventText - 1)] + "\u2026" : text,
        });
        if (events.Count > MaxPerfEvents) events.RemoveAt(0);
    }

    /// <summary>Take the oldest queued events that fit the size budget of one snapshot (always at least one if any waits).</summary>
    public PerfEvent[] DrainEvents()
    {
        int used = 0;
        int n = 0;
        while (n < events.Count)
        {
            int cost = events[n].Text.Length + EventOverhead;
            if (n > 0 && used + cost > EventBudget) break;
            used += cost;
            n++;
        }
        PerfEvent[] taken = events.GetRange(0, n).ToArray();
        events.RemoveRange(0, n);
        return taken;
    }

    /// <summary>Bytes the statistics hold.</summary>
    public double RetainedBytes()
    {
        int buffers = modMs.Length * 8 + lap.Length * 8 + ring.Length * 4 + sorted.Length * 4 + bins.Length * 8 + binId.Length * 8
            + w10.Length * 8 + w60.Length * 8 + history.Length * 8 + limits.Length * 8;
        int queued = MaxPerfEvents * (MaxEventText * 2 + 120);
        return buffers + queued + 64 * 8;
    }

    void Windows(double cur)
    {
        Array.Clear(w10);
        Array.Clear(w60);
        for (double id = cur - 59; id <= cur; id++)
        {
            int slot = Slot(id);
            if (binId[slot] != id) continue;
            int o = slot * Ch;
            bool recent = id > cur - 10;
            for (int c = 0; c < Ch; c++)
            {
                double v = bins[o + c];
                w60[c] += v;
                if (recent) w10[c] += v;
            }
        }
    }

    double? Duty(double busy, double nowMs, double fromMs, double stepStartMs)
    {
        if (!double.IsFinite(firstStartMs)) return null;
        double start = Math.Max(firstStartMs, fromMs);
        double wall = nowMs - start;
        if (!(wall >= MinBusyMs)) return null;
        double running = double.IsFinite(stepStartMs) && nowMs > stepStartMs ? nowMs - Math.Max(stepStartMs, start) : 0;
        return Rnd(Math.Min(1, Math.Max(0, (busy + running) / wall)), 3);
    }

    static double? Rnd(double v, int d)
    {
        if (!double.IsFinite(v)) return null;
        double k = d == 0 ? 1 : d == 1 ? 10 : d == 2 ? 100 : 1000;
        double r = FsConv.Round(v * k) / k;
        return r == 0 ? 0 : r;
    }

    /// <summary>The block for <c>EngineInfo.perf</c>. Takes the queued events.</summary>
    public EnginePerfInfo Report(PerfReportInput o)
    {
        double cur = Math.Floor(o.NowMs / 1000);
        Windows(cur);
        static double? SpeedOf(double[] w) => w[0] >= MinBusyMs ? Rnd(w[1] / (w[0] / 1000), 1) : null;
        // Step wall times of the last 128 steps: median, 95th percentile and maximum.
        double? medianMs = null, p95Ms = null, maxMs = null;
        int n = ringN;
        if (n > 0)
        {
            Span<float> s = sorted.AsSpan(0, n);
            ring.AsSpan(0, n).CopyTo(s);
            s.Sort();
            medianMs = Rnd(n % 2 != 0 ? s[n >> 1] : ((double)s[(n >> 1) - 1] + s[n >> 1]) / 2, 2);
            p95Ms = Rnd(s[Math.Min(n - 1, FsConv.ToInt32(Math.Ceiling(0.95 * n)) - 1)], 2);
            maxMs = Rnd(s[n - 1], 2);
        }
        double modTotal = 0, mod10 = 0;
        for (int m = 0; m < M; m++)
        {
            modTotal += modMs[m];
            mod10 += w10[2 + m];
        }
        var modules = new PerfModuleShare[M];
        for (int m = 0; m < M; m++)
        {
            modules[m] = new PerfModuleShare
            {
                Id = ModuleIds[m],
                Ms = steps > 0 ? Rnd(modMs[m] / steps, 2) : null,
                Share = modTotal > 0 ? Rnd(modMs[m] / modTotal, 3) : null,
                Share10 = mod10 > 0 ? Rnd(w10[2 + m] / mod10, 3) : null,
            };
        }
        double a = airSteps;
        bool air = a > 0;
        var hist = new double?[historyN];
        for (int i = 0; i < historyN; i++) hist[i] = Rnd(history[i], 1);
        var speed = new PerfSpeed
        {
            S10 = SpeedOf(w10),
            S60 = SpeedOf(w60),
            Mean = busyMs >= MinBusyMs ? Rnd(simS / (busyMs / 1000), 1) : null,
            Best10 = Rnd(best10, 1),
            Worst10 = Rnd(worst10, 1),
        };
        var step = new PerfStep
        {
            NowS = Rnd(nowS, 2),
            MinS = steps > 0 ? Rnd(minS, 2) : null,
            MeanS = steps > 0 ? Rnd(simS / steps, 2) : null,
            MaxS = steps > 0 ? Rnd(maxS, 2) : null,
            MedianMs = medianMs,
            P95Ms = p95Ms,
            MaxMs = maxMs,
            Over100 = over100,
            Over250 = over250,
        };
        var duty = new PerfDuty
        {
            S10 = Duty(w10[0], o.NowMs, (cur - 9) * 1000, o.StepStartMs),
            S60 = Duty(w60[0], o.NowMs, (cur - 59) * 1000, o.StepStartMs),
        };
        var quality = new PerfStepQuality
        {
            LimitedBy = air ? new PerfLimitedBy { CflH = Rnd(limits[0] / a, 3)!.Value, CflV = Rnd(limits[1] / a, 3)!.Value, Cap = Rnd(limits[2] / a, 3)!.Value, User = Rnd(limits[3] / a, 3)!.Value } : null,
            MaxWindH = air ? Rnd(maxWindH, 1) : null,
            MaxWindV = air ? Rnd(maxWindV, 1) : null,
            ProjectionCorrections = air ? Rnd(cycles / a, 2) : null,
            SpinUpWallS = Rnd(o.SpinUpWallS, 2),
            FireSubSteps = steps > 0 ? Rnd(subSteps / steps, 2) : null,
            BurningCells = Rnd(o.BurningCells, 0),
        };
        return new EnginePerfInfo
        {
            Speed = speed,
            History = hist,
            Step = step,
            Duty = duty,
            Modules = modules,
            Quality = quality,
            // The ember model keeps no running total of landings, so there is no honest pair to report.
            Embers = null,
            Reruns = new PerfReruns { Rewinds = rewinds, RecomputedS = FsConv.Round(recomputedS), TierSwitches = tierSwitches, Restores = restores },
            Events = DrainEvents(),
        };
    }
}
