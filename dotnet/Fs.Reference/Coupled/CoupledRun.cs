using Fs.Reference.Fire;

namespace Fs.Reference.Coupled;

/// <param name="Most">largest change of the 10 m wind by the fire, anywhere in the inner box (m/s)</param>
/// <param name="Upwind">wind the fire makes at 10 m, towards the fire, 400 m from its middle: against the wind, to the side (mean of both), down the wind</param>
/// <param name="Without">10 m wind without the fire at the middle (m/s)</param>
public sealed record AreaAt(double Time, double Hectares, double HeatMegawatt, double StrongestUpdraught, double Most, double Upwind, double Side, double Downwind, double Without);

/// <summary>Result of one level: arrival time for each cell of the coarsest fire lattice (s after the ignition, NaN = not reached), row by row from the south-west.</summary>
public sealed record LevelResult(Level Level, int Nx, int Ny, double Cell, double[] Arrival, IReadOnlyList<AreaAt> History, double[] MeanU, double[] MeanV, double GroundChanged, bool ReachedEdge, long OuterSteps, int FrontSteps, double Seconds);

/// <summary>
/// Fire and air together at one level of detail (DESIGN.md section 4). The front stands half a step ahead of the air: it crosses each step with the wind of the middle, and
/// the air crosses each step with the heat of the middle, so the coupling is second order in the step without doing anything twice. The air is run twice side by side, with
/// and without the fire, so that the wind the fire makes is known.
/// </summary>
public sealed class CoupledRun
{
    const string Magic = "FsReference restart 6", Before = "FsReference restart 5";

    readonly Case c;
    readonly Level level;
    readonly AirGround ground;
    readonly AirBoxes with, without;
    readonly FrontSolver front;
    readonly Fuel?[] fuel;
    readonly (double X, double Y)[] slope;
    /// <summary>Heat given to the air so far, and heat that the reached cells give in all (J).</summary>
    public double HeatGiven { get; private set; }
    public double HeatOfReachedCells => energy.Sum() * front.Cell * front.Cell;

    /// <summary>Part of that which the cells still hold (J).</summary>
    public double HeatToCome { get { double s = 0; for (int n = 0; n < energy.Length; n++) s += energy[n] * (1 - given[n]); return s * front.Cell * front.Cell; } }

    /// <summary>For each fire cell: heat it gives in all (J/m²), and the part of it that the air has received.</summary>
    readonly double[] energy, given;
    readonly double[] power, u, v, ub, vb, sumU, sumV, madeU, madeV;
    readonly List<AreaAt> history = [];
    readonly double toTen;
    readonly int resultCell, threads;
    double seconds;
    bool spun;

    /// <summary>Time of the air after the ignition (s).</summary>
    public double Time { get; private set; }

    /// <summary>Time of the air without the fire: it starts with the time in which the wind settles (s).</summary>
    public double AirTime => without.Outer.Time;
    public FrontSolver Front => front;
    public AirBoxes Air => with;
    public AirBoxes AirWithoutFire => without;

    /// <param name="coarsest">the first level of the series: its fire cells carry the result</param>
    public CoupledRun(Case c, Level level, Level coarsest, int threads = 0)
    {
        this.c = c; this.level = level; this.threads = threads = threads > 0 ? threads : Environment.ProcessorCount;
        ground = new AirGround(c);
        with = new AirBoxes(c, level, ground, coarsest.InnerCell, threads);
        without = new AirBoxes(c, level, ground, coarsest.InnerCell, threads);
        resultCell = (int)Math.Round(coarsest.FireCell / level.FireCell);
        int nx = (int)Math.Round(c.Width / level.FireCell), ny = (int)Math.Round(c.Height / level.FireCell);
        front = new FrontSolver(nx, ny, level.FireCell, 0, 0, new FrontOptions { MaxThreads = threads, Block = resultCell });
        fuel = new Fuel?[nx * ny]; slope = new (double, double)[nx * ny]; energy = new double[nx * ny]; given = new double[nx * ny];
        for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++) { fuel[j * nx + i] = c.Fuel(front.X(i), front.Y(j)); slope[j * nx + i] = c.Slope(front.X(i), front.Y(j)); }
        var g = with.Inner.G; int n = g.Nx * g.Ny;
        power = new double[n]; u = new double[n]; v = new double[n]; ub = new double[n]; vb = new double[n]; sumU = new double[n]; sumV = new double[n]; madeU = new double[n]; madeV = new double[n];
        toTen = Math.Log(10 / c.Roughness) / Math.Log(c.WindHeight / c.Roughness);
    }

    /// <summary>Go on to the end. <paramref name="checkpoint"/> is called from time to time and may save the run.</summary>
    public LevelResult Finish(IProgress<double>? progress = null, Action? checkpoint = null, CancellationToken stop = default)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew(); double before = seconds, last = 0;
        double all = c.SpinUp + c.Duration;
        void Look(double done)
        {
            stop.ThrowIfCancellationRequested();
            seconds = before + clock.Elapsed.TotalSeconds;
            progress?.Report(done / all);
            if (clock.Elapsed.TotalSeconds - last > 60) { checkpoint?.Invoke(); last = clock.Elapsed.TotalSeconds; }
        }
        if (!spun)
        {
            int n = (int)Math.Round(c.SpinUp / level.Step);
            for (int s = (int)Math.Round(without.Outer.Time / level.Step); s < n; s++) { without.Step(); Look(without.Outer.Time); }
            with.CopyFrom(without);
            front.Ignite(c.Ignition);
            Winds();
            front.AdvanceTo(level.Step / 2, new Speeds(this));
            spun = true;
        }
        int steps = (int)Math.Round(c.Duration / level.Step);
        for (int s = (int)Math.Round(Time / level.Step); s < steps; s++) { Step(s, steps); Look(c.SpinUp + Time); }
        seconds = before + clock.Elapsed.TotalSeconds;
        return Result();
    }

    // a stop is looked at between steps only: a step that is cut in the middle cannot be continued with the same bits
    void Step(int s, int steps)
    {
        double total = HeatOfFire((s + 1) * level.Step);
        HeatGiven += total * level.Step;
        with.Heat(power, c.HeatDepth);
        with.Step(); without.Step();
        Time = (s + 1) * level.Step;
        Winds();
        for (int n = 0; n < u.Length; n++) { sumU[n] += u[n] * level.Step; sumV[n] += v[n] * level.Step; }
        if (Time > c.WindFrom + 1e-9 && Time <= c.WindTo + 1e-9) for (int n = 0; n < u.Length; n++) { madeU[n] += (u[n] - ub[n]) * level.Step; madeV[n] += (v[n] - vb[n]) * level.Step; }
        front.AdvanceTo(s + 1 == steps ? Time : Time + level.Step / 2, new Speeds(this));
        double perMinute = 60 / level.Step;
        if ((s + 1) % Math.Max(1, (int)Math.Round(perMinute)) == 0 || s + 1 == steps)
            history.Add(new(front.Time, front.Area() / 10_000, total / 1e6, with.Inner.MaxSpeed().W, MadeMost(), Made(-400, 0), 0.5 * (Made(0, 400) + Made(0, -400)), Made(400, 0), Without()));
    }

    /// <summary>
    /// Mean power over the step that ends at a time, for each inner column (W/m²). Returns the sum (W). Every cell gives exactly what it releases until then, less what it gave
    /// before. A cell that is reached in the second half of the step is not known yet; its first heat follows with the next step.
    /// </summary>
    double HeatOfFire(double end)
    {
        var g = with.Inner.G; double cell = level.InnerCell, share = front.Cell * front.Cell / (cell * cell), total = 0;
        Array.Clear(power);
        var field = new Speeds(this);
        for (int j = 0; j < front.Ny; j++)
        {
            int jj = (int)((front.Y(j) + c.InnerMargin) / cell);
            for (int i = 0; i < front.Nx; i++)
            {
                double at = front.Arrival(i, j); int n = j * front.Nx + i;
                if (!(at <= end) || fuel[n] is not { } f) continue;
                if (energy[n] == 0) energy[n] = c.WarmShare * FireModel.HeatOf(f, field.Head(i, j));
                double released = 1 - Math.Exp(-(end - at) / FireModel.HeatTime(f));
                double q = energy[n] * (released - given[n]) / level.Step * share;
                given[n] = released;
                power[jj * g.Nx + (int)((front.X(i) + c.InnerMargin) / cell)] += q; total += q * cell * cell;
            }
        }
        return total;
    }

    void Winds()
    {
        with.WindAt(c.WindHeight, u, v); without.WindAt(c.WindHeight, ub, vb);
        for (int n = 0; n < u.Length; n++) { u[n] *= toTen; v[n] *= toTen; ub[n] *= toTen; vb[n] *= toTen; }
    }

    /// <summary>Speeds of the front with the wind of the present time, between the centres of the inner columns by straight lines.</summary>
    sealed class Speeds(CoupledRun run) : ISpeedField
    {
        public bool Steady => run.c.Rule != WindRule.AsApplication;

        public double Between(double[] a, double x, double y)
        {
            var g = run.with.Inner.G; double cell = run.level.InnerCell;
            double p = (x + run.c.InnerMargin) / cell - 0.5, q = (y + run.c.InnerMargin) / cell - 0.5; int i = (int)Math.Floor(p), j = (int)Math.Floor(q), o = j * g.Nx + i;
            p -= i; q -= j;
            return (1 - q) * ((1 - p) * a[o] + p * a[o + 1]) + q * ((1 - p) * a[o + g.Nx] + p * a[o + g.Nx + 1]);
        }

        Speed With(int n, double u, double v) => run.fuel[n] is { } f ? FireModel.SpeedOf(f, u, v, run.slope[n].X, run.slope[n].Y, run.c.RatesOnGround) : Speed.None;

        public Speed At(double x, double y, double time, double nx, double ny)
        {
            int n = (int)(y / run.front.Cell) * run.front.Nx + (int)(x / run.front.Cell);
            if (run.fuel[n] == null) return Speed.None;
            if (run.c.Rule == WindRule.WithoutFire) return With(n, Between(run.ub, x, y), Between(run.vb, x, y));
            double u = Between(run.u, x, y), v = Between(run.v, x, y);
            var s = With(n, u, v);
            if (run.c.Rule == WindRule.All || nx == 0 && ny == 0) return s;
            if (s.Along(nx, ny) < 0.8 * Largest(s)) return s;
            double made = (u - Between(run.ub, x, y)) * nx + (v - Between(run.vb, x, y)) * ny;
            return With(n, u - made * nx, v - made * ny);
        }

        /// <summary>Head speed at a cell with all of the wind.</summary>
        public double Head(int i, int j) => Largest(With(j * run.front.Nx + i, Between(run.u, run.front.X(i), run.front.Y(j)), Between(run.v, run.front.X(i), run.front.Y(j))));

        // the head points along c, or along the longer axis when the centre does not move
        static double Largest(Speed s)
        {
            double c = Math.Sqrt(s.Cx * s.Cx + s.Cy * s.Cy);
            return c > 0 ? s.Along(s.Cx / c, s.Cy / c) : Math.Sqrt(Math.Max(s.Mxx, s.Myy));
        }
    }

    /// <summary>10 m wind that the fire made, on the inner columns, mean between <see cref="Case.WindFrom"/> and <see cref="Case.WindTo"/> (m/s).</summary>
    public (double[] U, double[] V) MeanMade()
    {
        double time = Math.Min(Time, c.WindTo) - c.WindFrom;
        return time > 0 ? ([.. madeU.Select(a => a / time)], [.. madeV.Select(a => a / time)]) : throw new InvalidOperationException("the run has not reached the time from which the wind is averaged");
    }

    double MadeMost() { double m = 0; for (int n = 0; n < u.Length; n++) m = Math.Max(m, Math.Sqrt((u[n] - ub[n]) * (u[n] - ub[n]) + (v[n] - vb[n]) * (v[n] - vb[n]))); return m; }

    /// <summary>Wind the fire makes at a place (from the middle of the first burning area), towards that middle.</summary>
    double Made(double dx, double dy)
    {
        var s = new Speeds(this); double x = c.Centre.X + dx, y = c.Centre.Y + dy, r = Math.Sqrt(dx * dx + dy * dy);
        return -((s.Between(u, x, y) - s.Between(ub, x, y)) * dx + (s.Between(v, x, y) - s.Between(vb, x, y)) * dy) / r;
    }

    double Without() { var s = new Speeds(this); double a = s.Between(ub, c.Centre.X, c.Centre.Y), b = s.Between(vb, c.Centre.X, c.Centre.Y); return Math.Sqrt(a * a + b * b); }

    /// <summary>
    /// The run at its end, and its front alone for some more time in the last wind, until the cells beside the front of a time have burnt too. It is for reading the size at that time only:
    /// arrival times after the end of the run are not a result. The head may leave the site meanwhile: the front only brings news outwards, so the cells beside a slow back do not feel it.
    /// The run must not be saved afterwards.
    /// </summary>
    public ArrivalMap MapAt(double time, double radius)
    {
        while (true)
        {
            var map = Read(radius);
            if (map.Whole(time)) return map;
            if (front.Time > Time + 3600) throw new InvalidOperationException($"the cells beside the front of {time} s are not reached at {map.Gap(time)} (degrees, m) after {front.Time:F0} s");
            FrontAlone(60);
        }
    }

    /// <summary>The arrival times as they are now.</summary>
    public ArrivalMap Read(double radius)
    {
        var r = Result();
        return new(r.Arrival, r.Nx, r.Ny, r.Cell, r.Cell / 2 - c.Centre.X, r.Cell / 2 - c.Centre.Y, radius);
    }

    /// <summary>The front goes on in the last wind, the air stands. The run must not be saved afterwards.</summary>
    public void FrontAlone(double seconds) => front.AdvanceTo(front.Time + seconds, new Speeds(this));

    LevelResult Result()
    {
        int m = resultCell, nx = front.Nx / m, ny = front.Ny / m; var a = new double[nx * ny];
        for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                double s = front.BlockArrival(i, j);
                a[j * nx + i] = double.IsFinite(s) ? s : double.NaN;
            }
        var mu = new double[u.Length]; var mv = new double[u.Length];
        for (int n = 0; n < u.Length; n++) { mu[n] = sumU[n] / Time; mv[n] = sumV[n] / Time; }
        return new(level, nx, ny, front.Cell * m, a, [.. history], mu, mv, ground.Changed, front.ReachedEdge, with.Outer.Steps, front.Steps, seconds);
    }

    // ---- restart ----

    string Key => $"{c.Name}|{level}|{c.Width}|{c.Height}|{c.InnerMargin}|{c.OuterMargin}|{c.AirTop}|{c.SpinUp}|{c.Duration}|{c.Roughness}|{c.WindHeight}|{c.HeatDepth}|{c.WarmShare}|{c.Rule}|{c.RatesOnGround}|{resultCell}"
        + (c.SmagorinskyConstant == 0.18 && c.WallLength && c.GroundDrag ? "" : $"|{c.SmagorinskyConstant}|{c.WallLength}|{c.GroundDrag}");

    /// <summary>Save everything needed to go on with the same bits. Written beside the target first, then renamed.</summary>
    public void Save(string path)
    {
        string part = path + ".part";
        using (var to = new BinaryWriter(File.Create(part)))
        {
            to.Write(Magic); to.Write(Key); to.Write(Time); to.Write(seconds); to.Write(spun); to.Write(HeatGiven);
            without.Save(to); with.Save(to); front.Save(to);
            Binary.Write(to, energy); Binary.Write(to, given); Binary.Write(to, sumU); Binary.Write(to, sumV); Binary.Write(to, madeU); Binary.Write(to, madeV);
            to.Write(history.Count);
            foreach (var h in history) { to.Write(h.Time); to.Write(h.Hectares); to.Write(h.HeatMegawatt); to.Write(h.StrongestUpdraught); to.Write(h.Most); to.Write(h.Upwind); to.Write(h.Side); to.Write(h.Downwind); to.Write(h.Without); }
        }
        File.Move(part, path, true);
    }

    /// <summary>Block centres without a time in the file that was read, and the error of the times they got (s), see <see cref="FrontSolver.FillMissedBlocks"/>.</summary>
    public (int Filled, double Largest, double Mean) Repaired { get; private set; }

    public void Load(string path)
    {
        using var from = new BinaryReader(File.OpenRead(path));
        string magic = from.ReadString();
        if (magic != Magic && magic != Before) throw new InvalidDataException("not a restart file of this version");
        if (from.ReadString() != Key) throw new InvalidDataException("the restart file belongs to another case or level");
        Time = from.ReadDouble(); seconds = from.ReadDouble(); spun = from.ReadBoolean(); HeatGiven = from.ReadDouble();
        without.Load(from); with.Load(from); front.Load(from); Repaired = front.FillMissedBlocks();
        Binary.Read(from, energy); Binary.Read(from, given); Binary.Read(from, sumU); Binary.Read(from, sumV);
        // the version before had no averaged wind; its cases did not ask for one
        if (magic == Magic) { Binary.Read(from, madeU); Binary.Read(from, madeV); }
        history.Clear();
        for (int n = from.ReadInt32(); n > 0; n--) history.Add(new(from.ReadDouble(), from.ReadDouble(), from.ReadDouble(), from.ReadDouble(), from.ReadDouble(), from.ReadDouble(), from.ReadDouble(), from.ReadDouble(), from.ReadDouble()));
        if (spun) Winds();
    }
}
