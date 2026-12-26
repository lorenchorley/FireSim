// Drives the 3-D air as the simulation drove it in a recorded standard-tier run (simulation.ts: buildAtmosphere, spinUp, stepOnce).
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fs.Kernel.Air;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Terrain;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.Atmosphere3D;

internal sealed class AirRun
{
    private readonly string root;
    private readonly ScenarioData scenario;
    private readonly WeatherHour[] hours;
    private int stampIdx;

    public Atmosphere.Atmosphere Atm { get; }
    public GridSpec FireGrid => scenario.Terrain.Grid;
    public JsonElement Steps { get; }
    public JsonElement Calls { get; }

    /// <summary>Null when the recording is not on this machine.</summary>
    public static AirRun? Open(int threads)
    {
        if (Samples.Fix is not { } fix) return null;
        string root = Path.Combine(fix, "p-katoomba3-standard");
        return Directory.Exists(root) ? new AirRun(root, threads) : null;
    }

    private AirRun(string root, int threads)
    {
        this.root = root;
        scenario = ((ToWorker.Init)Codec.DecodeMessage(Samples.Bytes(Path.Combine(root, "init.bin")))).Scenario;
        Steps = Json("steps.json").GetProperty("steps");
        Calls = Json(Path.Combine("calls", "A16.json")).GetProperty("probes");

        // What fuelMap.ts ensureFuelArrays adds to the fields the air reads.
        FuelMap fuel = scenario.Fuel;
        if (fuel.CanopyHeightEff is null)
        {
            var h = new float[fuel.Type.Length];
            Array.Fill(h, float.NaN);
            fuel.CanopyHeightEff = h;
        }

        var features = Fire.TerrainFeaturesExt.ComputeTerrainFeatures(scenario.Terrain, Analysis.TerrainDerived(scenario.Terrain), scenario.TerrainHiRes);
        Atm = new Atmosphere.Atmosphere(scenario.Terrain, scenario.TerrainHiRes, fuel, features, QualityTier.Standard, scenario.Extent, scenario.Weather,
            new Rng(scenario.Options.Seed + 3), new AtmosphereOptions { Coupling = scenario.Options.Coupling, ScenarioStartMs = scenario.StartTime })
        {
            Exec = threads == 1 ? AirExec.Vec : AirExec.ParVec(threads),
        };

        hours = scenario.Weather.Hours;
        int idx = 0;
        while (idx + 1 < hours.Length && hours[idx + 1].Time <= scenario.StartTime) idx++;
        stampIdx = Math.Max(0, Math.Min(idx, hours.Length - 2));
        Atm.SetAmbient(hours[stampIdx], hours[Math.Min(stampIdx + 1, hours.Length - 1)]);
        Atm.SetTime(scenario.StartTime);
        Atm.SetNightState(Heating("spin").Night);
    }

    private JsonElement Json(string name)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "probes", name)));
        return doc.RootElement.Clone();
    }

    public object Frame(string name) => Recorded.Frame(Path.Combine(root, "probes", "raw", name));

    /// <summary>The recorded arguments of <c>setSurfaceHeating</c>. The night state is the same in every record of this run.</summary>
    private (InsolationResult Sun, WeatherHour Weather, double Kbdi, StableNightState Night) Heating(string window)
    {
        var args = Recorded.List(Frame($"A14_AtmosBase.setSurfaceHeating-{window}-0.bin"), "before", "args");
        return (Codec.Bind<InsolationResult>(args[0]!), Codec.Bind<WeatherHour>(args[1]!), Recorded.Num(args[2]), Codec.Bind<StableNightState>(args[3]!));
    }

    private void Heat(string window)
    {
        var h = Heating(window);
        Atm.SetNightState(h.Night);
        Atm.SetSurfaceHeating(h.Sun, h.Weather, h.Kbdi, h.Night);
    }

    /// <summary>The spin-up; <paramref name="after"/> sees each step's number.</summary>
    public int SpinUp(Action<int>? after = null)
    {
        Heat("spin");
        double done = 0;
        int k = 0;
        while (done < AtmosParams.SpinUpS - 1e-9)
        {
            double dt = Math.Min(Math.Min(Atm.MaxStableDt(), SimParams.DtMaxS), AtmosParams.SpinUpS - done);
            Atm.Step(dt);
            done += dt;
            after?.Invoke(k++);
        }
        return k;
    }

    /// <summary>The stamps and the clock at <paramref name="t"/> seconds from the start.</summary>
    public void Clock(double t)
    {
        double tMs = scenario.StartTime + t * 1000;
        while (stampIdx < hours.Length - 2 && tMs >= hours[stampIdx + 1].Time)
        {
            stampIdx++;
            Atm.SetAmbient(hours[stampIdx], hours[stampIdx + 1]);
        }
        Atm.SetTime(tMs);
    }

    /// <summary>Main step <paramref name="k"/>: stamps, clock, heating at the start, the fire heat of the step before, the air step.</summary>
    public void MainStep(int k, string window = "w0", int i = -1)
    {
        JsonElement s = Steps[k];
        double t = s.GetProperty("t").GetDouble();
        Clock(t);
        if (k == 0) Heat("w0");
        if (i < 0) i = k;
        var args = Recorded.List(Frame($"A16_Atmosphere.addFireHeat-{window}-{i}.bin"), "before", "args");
        if (scenario.Options.Coupling > 0) Atm.AddFireHeat(scenario.Terrain.Grid, (float[])args[1]!, (float[])args[2]!);
        Atm.Step(s.GetProperty("dt").GetDouble());
    }

    /// <summary>
    /// Puts the air in the state recorded before a late step: the sun of the last solar update (t = 600 s), then the recorded arrays.
    /// The hashes of that sun are checked first, so that a difference after this is the air's.
    /// </summary>
    public void Resume()
    {
        SpinUp();
        Heat("w0");
        double tSun = scenario.StartTime + 600_000;
        WeatherHour w = Scenario.Weather.WeatherAt(scenario.Weather, tSun);
        double? ghi = Scenario.Weather.GhiAt(scenario.Weather, tSun);
        InsolationResult sun = Solar.Insolation(scenario.Terrain, tSun,
            new InsolationOptions { Ghi = ghi is { } value && double.IsFinite(value) ? value : null, CloudCover = w.CloudCover });
        JsonElement recorded = Json(Path.Combine("calls", "A14.json")).GetProperty("probes").GetProperty("A14/AtmosBase.setSurfaceHeating").GetProperty("w600")[0].GetProperty("a")[0];
        if (Hash(MemoryMarshal.AsBytes<float>(sun.Total)) != recorded.GetProperty("total").GetProperty("h").GetString())
            throw new InvalidOperationException("The sun at t = 600 s is not the recorded one.");
        var h = Heating("spin");
        Atm.SetSurfaceHeating(sun, w, h.Kbdi, h.Night);

        object? state = Recorded.At(Frame("A16_Atmosphere.step-w900-0.bin"), "before", "state");
        var c = (AtmosCheckpoint)Atm.Checkpoint();
        Atm.Restore(new AtmosCheckpoint
        {
            Base = c.Base,
            U = (float[])Recorded.At(state, "u")!, V = (float[])Recorded.At(state, "v")!, W = (float[])Recorded.At(state, "w")!,
            Th = (float[])Recorded.At(state, "th")!, Sm = (float[])Recorded.At(state, "sm")!, Phi = (double[])Recorded.At(state, "phi")!,
            Initialised = true, SpinTime = c.SpinTime, MaxU = c.MaxU, MaxW = c.MaxW, SmokeActive = true,
            QfS = c.QfS, QfC = c.QfC, HC = c.HC, FireCols = c.FireCols,
        });
    }

    public object? Call(string method, params object?[] args) =>
        typeof(Atmosphere.Atmosphere).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Atm, args);

    internal static string Hash(ReadOnlySpan<byte> bytes)
    {
        uint h = 0x811c9dc5;
        foreach (byte b in bytes) h = (h ^ b) * 0x01000193;
        return h.ToString("x8");
    }

    /// <summary>Which arrays of the state do not have the recorded FNV-1a hash.</summary>
    public string Mismatches(JsonElement expected)
    {
        AtmosphereState s = Atm.State;
        var bad = new List<string>();
        foreach (JsonProperty p in expected.EnumerateObject())
        {
            ReadOnlySpan<byte> bytes = p.Name switch
            {
                "u" => MemoryMarshal.AsBytes<float>(s.U),
                "v" => MemoryMarshal.AsBytes<float>(s.V),
                "w" => MemoryMarshal.AsBytes<float>(s.W),
                "th" => MemoryMarshal.AsBytes<float>(s.Theta),
                "sm" => MemoryMarshal.AsBytes<float>(s.Smoke),
                "phi" => default,
                _ => throw new InvalidOperationException("Unknown state array " + p.Name),
            };
            if (p.Name == "phi") continue;
            if (Hash(bytes) != p.Value.GetProperty("h").GetString()) bad.Add(p.Name);
        }
        return string.Join(",", bad);
    }
}
