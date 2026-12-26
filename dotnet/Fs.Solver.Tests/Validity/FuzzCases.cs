// The random stress cases of src/sim/validation/fuzzCases.ts, drawn in C# with the same numbers (FuzzTests compares them with those that
// dotnet/ts-export/fuzz writes), and the checker that holds every snapshot of a run against the invariants of passMarks.json ("fuzz").
using Fs.Kernel;
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Sim;
using Fs.Solver.Tests.Studies;

namespace Fs.Solver.Tests.Validity;

internal sealed record FuzzCase(int Seed, Synth Setup, string Label)
{
    static readonly FuelType[] Fuels =
    [
        FuelType.Grassland, FuelType.GrassyWoodland, FuelType.DryForestShrubby, FuelType.DryForestGrassy, FuelType.WetForest, FuelType.Heath, FuelType.PinePlantation,
    ];

    /// <summary>The case of a seed. Extremes are drawn on purpose. The standard tier has smaller ground: its air costs more.</summary>
    public static FuzzCase Draw(int seed, QualityTier tier)
    {
        var r = new Rng(seed * 7919.0 + 3);
        T Pick<T>(params T[] xs) => xs[r.Int(xs.Length)];
        double Whole(double a, double b) => FsConv.Round(r.Range(a, b));
        bool small = tier != QualityTier.Fast;
        double extent = small ? Pick(900, 1200, 1500) : Pick(600, 900, 1500, 2100, 3000);
        double cell = Pick(20, 30, 40);
        double duration = small ? 60 * (15 + r.Int(16)) : 60 * (20 + r.Int(41));
        double wind = r.Next() < 0.1 ? 0 : r.Next() < 0.1 ? 120 : Whole(0, 120);
        double rh = r.Next() < 0.1 ? 2 : r.Next() < 0.1 ? 100 : Whole(2, 100);
        double temperature = Whole(-5, 48), cloud = Whole(0, 100);
        double drought = r.Next() < 0.15 ? 0 : r.Next() < 0.15 ? 10 : Whole(0, 10);
        FuelType fuel = Pick(Fuels);
        bool embers = r.Next() < 0.5;
        double coupling = r.Next() < 0.2 ? 0 : 1;
        bool mountain = r.Next() < 0.8;
        double? moisture = r.Next() < 0.25 ? Pick(0, 1, 3, 6, 12, 25, 60, 100) : null;
        double from = Whole(0, 360);
        double plane = r.Range(0, 55);
        int hills = 1 + r.Int(6);
        double hill = r.Range(15, 420), narrowest = r.Range(60, 400);
        var ground = DrawnCase.Ground(seed, extent, plane, hills, hill, narrowest);

        double half = (extent / cell - 1) * cell * 0.5;
        double Edge() => (r.Next() < 0.5 ? -1 : 1) * Math.Floor(half * 0.97);
        (double, double) Spot()
        {
            double q = r.Next();
            if (q < 0.15) return (Edge(), Edge());
            if (q < 0.3) return r.Next() < 0.5 ? (Edge(), Whole(-half, half)) : (Whole(-half, half), Edge());
            return (Whole(-half * 0.9, half * 0.9), Whole(-half * 0.9, half * 0.9));
        }
        var ignitions = new Ignition[1 + r.Int(3)];
        for (int i = 0; i < ignitions.Length; i++)
        {
            double time = r.Next() < 0.6 ? 0 : 60 * r.Int((int)Math.Max(1, Math.Floor(duration / 120)));
            if (r.Next() < 0.65)
            {
                var at = Spot();
                ignitions[i] = new Ignition { Id = $"p{i}", Kind = IgnitionKind.Point, Points = [at], Time = time, Radius = Whole(15, 60), Origin = IgnitionOrigin.Observed };
            }
            else
            {
                var points = new List<(double, double)> { Spot(), Spot() };
                if (r.Next() < 0.5) points.Add(Spot());
                ignitions[i] = new Ignition { Id = $"l{i}", Kind = IgnitionKind.Line, Points = [.. points], Time = time, Origin = IgnitionOrigin.Observed };
            }
        }
        // Patches of another fuel, or of ground that cannot burn.
        var patches = new (double X, double Y, double Radius, FuelType Type)[r.Int(4)];
        for (int i = 0; i < patches.Length; i++) patches[i] = (r.Range(-half, half), r.Range(-half, half), r.Range(60, 500), r.Next() < 0.4 ? FuelType.NonFuel : Pick(Fuels));
        double simSeed = 1 + r.Int(1000);

        var setup = new Synth
        {
            Extent = extent, Cell = cell, Elevation = ground, Fuel = fuel, WindKmh = wind, WindFromDeg = from, TemperatureC = temperature, Rh = rh, CloudPct = cloud, DroughtFactor = drought,
            FuelAt = (x, y) =>
            {
                foreach (var p in patches)
                    if (FsMath.Hypot(x - p.X, y - p.Y) < p.Radius) return p.Type;
                return null;
            },
            Duration = duration, Ignitions = ignitions, MoisturePct = moisture, Tier = tier,
            Options = o => (o.Embers, o.Coupling, o.MountainPhenomena, o.Seed, o.MaxEmbers) = (embers, coupling, mountain, simSeed, 1500),
        };
        return new FuzzCase(seed, setup, $"seed {seed} {tier}: {extent} m, cells of {cell} m, {duration / 60} min, wind {wind} km/h from {from}, {temperature} C, RH {rh} %, cloud {cloud} %, DF {drought}, "
            + $"{fuel}, embers {embers}, coupling {coupling}, mountain {mountain}, moisture {moisture?.ToString() ?? "model"}, {string.Join(" + ", ignitions.Select(i => $"{i.Kind}@{i.Time}s"))}");
    }

    /// <summary>What broke in a run of the case, and the number of snapshots. A crash is a problem too.</summary>
    public (List<string> Problems, int Snapshots) Run()
    {
        ScenarioData scenario = Setup.Scenario();
        var stream = new FuzzStream(scenario);
        try
        {
            Simulation sim = (Setup with { OnSnapshot = stream.Push }).Start();
            sim.Advance(Setup.Duration);
        }
        catch (Exception e)
        {
            stream.Problems.Add($"crashed: {e.Message}");
        }
        List<string> problems = stream.Finish();
        if (stream.Snapshots == 0 && problems.Count == 0) problems.Add("no snapshot was produced");
        return (problems, stream.Snapshots);
    }
}

/// <summary>Holds the invariants against a stream of snapshots. The first three problems of each kind are kept.</summary>
internal sealed class FuzzStream(ScenarioData scenario)
{
    /// <summary>A speed is taken as left over when the fire has not grown in the time that this speed needs for so many cells. A choice of the TypeScript.</summary>
    const double StaleCells = 5;
    static readonly double Cap = SpreadParams.Default.LevelSet.RosMaxMs;

    public readonly List<string> Problems = [];
    public int Snapshots;
    readonly Dictionary<string, int> _counts = [];
    readonly double _cell = scenario.Terrain.Grid.CellSize;
    double _time = double.NegativeInfinity, _area;
    float[]? _arrival;
    byte[]? _state;
    List<(double Time, double Area, double Speed, double Until)> _shownAlone = [];

    void Bad(string kind, string detail)
    {
        int n = _counts[kind] = _counts.GetValueOrDefault(kind) + 1;
        if (n <= 3) Problems.Add($"{kind}: {detail}");
    }

    void NoNaN(string name, float[] a, double t)
    {
        int k = Array.FindIndex(a, float.IsNaN);
        if (k >= 0) Bad($"NaN in {name}", $"cell {k} at {t} s");
    }

    public void Push(SimSnapshot s)
    {
        Snapshots++;
        double t = s.Time;
        FireField f = s.Fire;
        SimStats st = s.Stats;
        int n = f.ArrivalTime.Length;
        if (!(t >= _time)) Bad("time went back", $"{_time} s then {t} s");
        _time = t;

        // The arrival time of an unburnt cell is infinite, and no direction is known where no fire has been: both are allowed.
        NoNaN("arrivalTime", f.ArrivalTime, t);
        NoNaN("ros", f.Ros, t);
        NoNaN("intensity", f.Intensity, t);
        NoNaN("flameHeight", f.FlameHeight, t);
        NoNaN("moisture", s.Moisture, t);
        int blind = Enumerable.Range(0, n).FirstOrDefault(k => float.IsFinite(f.ArrivalTime[k]) && float.IsNaN(f.SpreadDir[k]) && f.Driver[k] != (byte)SpreadDriver.None, -1);
        if (blind >= 0) Bad("NaN in spreadDir of a burnt cell", $"cell {blind} at {t} s");
        if (s.Embers.Data.Take(s.Embers.Count * 4).Any(float.IsNaN)) Bad("NaN in embers", $"at {t} s");

        // The mean moisture of the unburnt litter has no value when nothing is left to burn: allowed only then.
        bool leftToBurn = Enumerable.Range(0, n).Any(k => f.BurnState[k] != (byte)BurnState.NonFlammable && float.IsPositiveInfinity(f.ArrivalTime[k]));
        (string, double)[] figures =
        [
            ("time", st.Time), ("burntAreaHa", st.BurntAreaHa), ("perimeterKm", st.PerimeterKm), ("maxRos", st.MaxRos), ("maxIntensity", st.MaxIntensity), ("headDir", st.HeadDir),
            ("headRos", st.HeadRos), ("convectiveNumber", st.ConvectiveNumber), ("ffdi", st.Ffdi), ("deadFuelMoistureMean", leftToBurn ? st.DeadFuelMoistureMean : 0),
        ];
        foreach (var (name, v) in figures)
            if (!double.IsFinite(v)) Bad($"non-finite stat {name}", $"{v} at {t} s");

        double area = st.BurntAreaHa, whole = n * _cell * _cell / 1e4;
        if (!(area >= 0)) Bad("negative burnt area", $"{area} ha at {t} s");
        if (area > whole + 1e-6) Bad("burnt area above the domain", $"{area} ha of {whole} ha at {t} s");
        if (area < _area - 1e-9) Bad("burnt area decreased", $"{_area} to {area} ha at {t} s");
        _area = Math.Max(_area, area);

        if (st.HeadRos > Cap * (1 + 1e-6)) Bad("head rate of spread above the cap", $"{st.HeadRos} m/s at {t} s");
        if (st.MaxRos > Cap * (1 + 1e-6)) Bad("rate of spread above the cap", $"{st.MaxRos} m/s at {t} s");
        // The TypeScript only counts this one (finding F3). Here the figure was corrected, so it is a problem.
        _shownAlone = [.. _shownAlone.Where(x => !(area > x.Area))];
        foreach (var x in _shownAlone.Where(x => t >= x.Until)) Bad("a head rate is left after the stop", $"{x.Speed} m/s shown at {x.Time} s with no cell burning, and no growth up to {t} s");
        _shownAlone.RemoveAll(x => t >= x.Until);
        if (st.HeadRos > 0 && st.BurningCells == 0) _shownAlone.Add((t, area, st.HeadRos, t + StaleCells * _cell / st.HeadRos));

        if (_arrival is { } before)
        {
            int k = Enumerable.Range(0, n).FirstOrDefault(k => float.IsFinite(before[k]) && f.ArrivalTime[k] != before[k], -1);
            if (k >= 0) Bad("a burnt cell changed its arrival time (or un-burnt)", $"cell {k}: {before[k]} then {f.ArrivalTime[k]} at {t} s");
        }
        if (_state is { } state)
        {
            int k = Enumerable.Range(0, n).FirstOrDefault(k => state[k] is (byte)BurnState.Burning or (byte)BurnState.BurntOut && f.BurnState[k] < state[k], -1);
            if (k >= 0) Bad("a burnt cell went back to an earlier state", $"cell {k}: {(BurnState)state[k]} then {(BurnState)f.BurnState[k]} at {t} s");
        }
        _arrival = [.. f.ArrivalTime];
        _state = [.. f.BurnState];
    }

    /// <summary>After the run: without embers, no cell burns sooner than its distance from the nearest ignition over the top speed, to within two cells.</summary>
    public List<string> Finish()
    {
        if (_arrival is not { } arrival || scenario.Options.Embers) return Problems;
        GridSpec g = scenario.Terrain.Grid;
        for (int k = 0; k < arrival.Length; k++)
        {
            if (!float.IsFinite(arrival[k])) continue;
            double x = g.X0 + k % g.Nx * _cell, y = g.Y0 + k / g.Nx * _cell;
            double bound = scenario.Ignitions.Min(i => i.Time + Math.Max(0, Distance(i.Points, x, y) - (i.Radius ?? 0) - 2 * _cell) / Cap);
            if (arrival[k] < bound - 1e-3) Bad("runaway growth: a cell reached faster than the cap allows", $"cell {k} at {arrival[k]} s, not before {bound} s");
        }
        return Problems;
    }

    static double Distance((double X, double Y)[] line, double x, double y)
    {
        double best = Math.Sqrt(Square(x - line[0].X) + Square(y - line[0].Y));
        for (int i = 0; i + 1 < line.Length; i++)
        {
            double dx = line[i + 1].X - line[i].X, dy = line[i + 1].Y - line[i].Y, length = dx * dx + dy * dy;
            double t = length == 0 ? 0 : Math.Clamp(((x - line[i].X) * dx + (y - line[i].Y) * dy) / length, 0, 1);
            best = Math.Min(best, Math.Sqrt(Square(x - line[i].X - t * dx) + Square(y - line[i].Y - t * dy)));
        }
        return best;
    }

    static double Square(double v) => v * v;
}
