// Is the grid the cause of the difference between directions? A point fire on flat ground, in a constant wind at several angles to the grid, against the exact
// front of the same rates: in a uniform field the front is the ignition disc enlarged by the sum of the small ellipses of every step (Huygens), so its distance
// in the direction psi from the wind is r0 + sum of dt * R(psi). The coefficients of R are read from the run itself.
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Tests.FireSpread;

namespace Fs.Solver.Tests.Studies;

using Scenario = Fs.Solver.Tests.FireSpread.Scenario;
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
[DoNotParallelize]
public sealed class GridStudy
{
    private const int Angles = 720;

    /// <summary>The model as in the TypeScript; with junctions only where two fronts close on each other; with the two corrections of the front.</summary>
    internal static readonly Dictionary<string, Action<SpreadParams>> Schemes = new()
    {
        ["today"] = _ => { },
        ["closing"] = p => p.Junction.OnlyClosing = true,
        ["front"] = GrassFireStudy.Front,
    };

    private static readonly string[] SlowStarts = ["none", "today", "rule"];

    /// <summary>What a run gives, in percent of the exact front, and how far the rates differ between the cells of one step; the largest speed-up for two fronts that meet (one fire has none: 1).</summary>
    internal sealed record Row(double Minutes, double ExactHa, double ExactHead, double CellsPct, double AreaPct, double HeadPct, double WidthPct, double BackM, double MisplacedPct, double Uneven, double Junction);

    /// <summary>Burns one fire and compares it with the exact front at each time (s).</summary>
    internal static List<Row> Burn(double cell, double angle, Action<SpreadParams>? change, double[] times, (double X, double Y) shift, FuelType fuel = FuelType.DryForestShrubby, double windKmh = 25, double extent = 3600, double start = 1200, double dtA = 12, (IgnitionKind Kind, (double X, double Y)[] Points)? drawn = null)
    {
        Terrain terrain = SpreadKit.SyntheticTerrain(extent, cell, (_, _) => 500);
        // The wind blows towards the azimuth 90 - angle: along the rows for the angle 0.
        double ux = Math.Cos(angle * SpreadKit.Deg), uy = Math.Sin(angle * SpreadKit.Deg);
        double from = (90 - angle + 180) % 360;
        Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, fuel), new Air(WindKmh: windKmh, WindFromDeg: from), change);
        double x0 = -start * ux + shift.X * cell, y0 = -start * uy + shift.Y * cell;
        var h = new double[Angles];
        if (drawn is { } d)
        {
            // The exact front then starts from what was drawn (wind along the rows only), and not from what the model lights.
            s.Model.Ignite(new Ignition { Id = "d", Kind = d.Kind, Points = [.. d.Points.Select(p => (p.X + x0, p.Y + y0))], Time = 0, Origin = IgnitionOrigin.Observed });
            for (int q = 0; q < Angles; q++) h[q] = d.Points.Max(p => p.X * Math.Cos(2 * Math.PI * q / Angles) + p.Y * Math.Sin(2 * Math.PI * q / Angles));
        }
        else
        {
            s.Point(x0, y0);
            Array.Fill(h, 0.75 * cell);
        }
        double uneven = 0, junction = 1, before = 0;
        void Step(double t)
        {
            LevelSetCore ls = s.Model.LevelSet;
            double a = 0, b = 0, c = 0, lo = double.PositiveInfinity, hi = 0;
            int n = 0;
            for (int q = 0; q < ls.BandCount; q++)
            {
                int k = ls.Band[q];
                // The cells that move the front in this step.
                if (!(ls.Phi[k] > 0) || ls.Phi[k] > cell || ls.PrepStamp[k] != ls.Stamp || !(ls.SA2[k] > 0)) continue;
                double head = ls.SC[k] + Math.Sqrt(ls.SA2[k]);
                a += Math.Sqrt(ls.SA2[k]);
                b += Math.Sqrt(ls.SB2[k]);
                c += ls.SC[k];
                lo = Math.Min(lo, head);
                hi = Math.Max(hi, head);
                junction = Math.Max(junction, ls.SJun[k]);
                n++;
            }
            Assert.IsGreaterThan(0, n, $"no moving cell at {t} s");
            a /= n;
            b /= n;
            c /= n;
            uneven = Math.Max(uneven, hi / lo - 1);
            for (int q = 0; q < Angles; q++)
            {
                double p = 2 * Math.PI * q / Angles, cos = Math.Cos(p), sin = Math.Sin(p);
                h[q] += (t - before) * (c * cos + Math.Sqrt(a * a * cos * cos + b * b * sin * sin));
            }
            before = t;
        }
        var rows = new List<Row>();
        double at = 0;
        foreach (double time in times)
        {
            SpreadKit.Run(s, time - at, dtA, onStep: Step);
            at = time;
            rows.Add(Compare(s, h, time, x0, y0, ux, uy, uneven, junction));
        }
        return rows;
    }

    private static Row Compare(Scenario s, double[] h, double time, double x0, double y0, double ux, double uy, double uneven, double junction)
    {
        GridSpec g = s.G;
        double[] phi = s.Model.LevelSet.Phi;
        // Area inside a convex curve from its distances h: half the integral of h (h + h'').
        double exact = 0, dp = 2 * Math.PI / Angles;
        for (int q = 0; q < Angles; q++) exact += 0.5 * h[q] * (h[q] + (h[(q + 1) % Angles] - 2 * h[q] + h[(q + Angles - 1) % Angles]) / (dp * dp)) * dp;
        double half = h.Max() + 2 * g.CellSize;
        int cells = 0, wrong = 0;
        var points = new List<(double U, double V)>();
        for (int k = 0; k < phi.Length; k++)
        {
            int i = k % g.Nx, j = k / g.Nx;
            double dx = g.X0 + i * g.CellSize - x0, dy = g.Y0 + j * g.CellSize - y0, u = dx * ux + dy * uy, v = dy * ux - dx * uy;
            bool burnt = !(phi[k] > 0);
            if (burnt) cells++;
            if (Math.Abs(u) <= half && Math.Abs(v) <= half)
            {
                bool inside = true;
                for (int q = 0; q < Angles && inside; q++) inside = u * Cos[q] + v * Sin[q] <= h[q];
                if (inside != burnt) wrong++;
            }
            else if (burnt) wrong++;
            Cross(i + 1 < g.Nx, k + 1, g.CellSize, 0);
            Cross(j + 1 < g.Ny, k + g.Nx, 0, g.CellSize);

            void Cross(bool there, int n, double sx, double sy)
            {
                if (!there || phi[n] > 0 == phi[k] > 0) return;
                double f = phi[k] / (phi[k] - phi[n]), px = dx + f * sx, py = dy + f * sy;
                points.Add((px * ux + py * uy, py * ux - px * uy));
            }
        }
        double mu = points.Average(p => p.U);
        var ring = points.OrderBy(p => Math.Atan2(p.V, p.U - mu)).ToArray();
        double area = 0;
        for (int q = 0; q < ring.Length; q++)
        {
            var (a, b) = (ring[q], ring[(q + 1) % ring.Length]);
            area += 0.5 * (a.U * b.V - b.U * a.V);
        }
        double width = ring.Max(p => p.V) - ring.Min(p => p.V);
        return new Row(time / 60, exact / 1e4, h[0], 100 * (cells * g.CellSize * g.CellSize / exact - 1), 100 * (area / exact - 1), 100 * (ring.Max(p => p.U) / h[0] - 1),
            100 * (width / (h[Angles / 4] + h[3 * Angles / 4]) - 1), -ring.Min(p => p.U) - h[Angles / 2], 100 * wrong * g.CellSize * g.CellSize / exact, uneven, junction);
    }

    private static readonly double[] Cos = [.. Enumerable.Range(0, Angles).Select(q => Math.Cos(2 * Math.PI * q / Angles))];
    private static readonly double[] Sin = [.. Enumerable.Range(0, Angles).Select(q => Math.Sin(2 * Math.PI * q / Angles))];

    private const string Header = "minutes,exact_ha,exact_head_m,cells_pct,area_pct,head_pct,width_pct,back_m,misplaced_pct,rates_uneven,junction_max";

    private static string Text(Row r) => string.Join(',', StudyOut.N(r.Minutes, "0"), StudyOut.N(r.ExactHa, "0.00"), StudyOut.N(r.ExactHead, "0"), StudyOut.N(r.CellsPct, "0.00"), StudyOut.N(r.AreaPct, "0.00"), StudyOut.N(r.HeadPct, "0.00"),
        StudyOut.N(r.WidthPct, "0.00"), StudyOut.N(r.BackM, "0.0"), StudyOut.N(r.MisplacedPct, "0.00"), StudyOut.N(r.Uneven, "0.0000"), StudyOut.N(r.Junction, "0.00"));

    private static Action<SpreadParams> With(string rule, Action<SpreadParams>? more) => p =>
    {
        GrassFireStudy.Rules[rule]?.Invoke(p);
        more?.Invoke(p);
    };

    /// <summary>
    /// What:  area, head, width and misplaced ground of a point fire against the exact front, for the wind at 0, 15, 30 and 45 degrees to the grid, the three
    ///        slow starts, and cells of 30, 15, 10 and 7.5 m, with the first and the second order.
    /// Why:   the test of the diagonal fails, and nobody has shown whether the grid or the slow start is the cause.
    /// ELI18: We know the exact shape of this fire. We measure how far the app is from it, and if smaller squares make the error smaller.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    [DataRow(30.0, "today")]
    [DataRow(15.0, "today")]
    [DataRow(10.0, "today")]
    [DataRow(7.5, "today")]
    [DataRow(30.0, "closing")]
    [DataRow(15.0, "closing")]
    [DataRow(10.0, "closing")]
    [DataRow(7.5, "closing")]
    [DataRow(30.0, "front")]
    [DataRow(15.0, "front")]
    [DataRow(10.0, "front")]
    [DataRow(7.5, "front")]
    public void Front_PointFireAtAnAngle_WritesTheErrorAgainstTheExactFront(double cell, string scheme)
    {
        // Arrange
        StudyOut.Folder();
        StudyOut.Only($"{StudyOut.N(cell)} {scheme}");
        double[] angles = [0, 15, 30, 45];
        var jobs = SlowStarts.SelectMany(r => angles.Select(a => (Rule: r, Angle: a))).ToArray();
        var found = new List<Row>[jobs.Length];

        // Act
        Parallel.For(0, jobs.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, q =>
            found[q] = Burn(cell, jobs[q].Angle, With(jobs[q].Rule, Schemes[scheme]), [1800, 5400, 10800], (0, 0)));

        // Assert
        StudyOut.Write($"grid-{StudyOut.N(cell)}-{scheme.Replace(' ', '-')}.csv", [$"scheme,cell_m,rule,angle,{Header}", .. jobs.SelectMany((j, q) => found[q].Select(r => $"{scheme},{StudyOut.N(cell)},{j.Rule},{j.Angle},{Text(r)}"))]);
        Assert.IsTrue(found.All(f => f.Count == 3));
    }

    /// <summary>
    /// What:  the same error for long narrow fires: wind of 40 km/h along the grid and at 40 degrees to it, in forest and in grass.
    /// Why:   the corrections were shown at 25 km/h only. A narrow fire has its tip in few cells, and there a correction could slow the head.
    /// ELI18: Strong wind makes a thin fire. We measure if the corrected fire is as long and as wide as the exact fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    [DataRow(30.0)]
    [DataRow(15.0)]
    [DataRow(10.0)]
    public void Front_StrongWind_WritesTheErrorAgainstTheExactFront(double cell)
    {
        // Arrange
        StudyOut.Folder();
        StudyOut.Only($"strong {StudyOut.N(cell)}");
        var jobs = (from fuel in new[] { FuelType.DryForestShrubby, FuelType.Grassland } from scheme in Schemes.Keys from rule in new[] { "none", "today", "rule" } from angle in new double[] { 0, 40 } select (fuel, scheme, rule, angle)).ToArray();
        var found = new string[jobs.Length];

        // Act
        Parallel.For(0, jobs.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, q =>
        {
            var (fuel, scheme, rule, angle) = jobs[q];
            double[] times = fuel == FuelType.Grassland ? [600, 1200, 1800] : [1200, 3600, 5400];
            found[q] = string.Join('\n', Burn(cell, angle, With(rule, Schemes[scheme]), times, (0, 0), fuel, 40, 11000, 3500).Select(r => $"{fuel},{scheme},{StudyOut.N(cell)},{rule},{angle},{Text(r)}"));
        });

        // Assert
        StudyOut.Write($"strong-{StudyOut.N(cell)}.csv", [$"fuel,scheme,cell_m,rule,angle,{Header}", .. found]);
        Assert.IsTrue(found.All(f => f.Length > 0));
    }

    /// <summary>
    /// What:  the ratio of the test (cells burnt along the diagonal over cells burnt along the axis, 90 minutes, 30 m) with the ignition moved inside its cell.
    /// Why:   5.6 % with the new rule and 3.3 % with the old one may be only the place of the ignition in its cell.
    /// ELI18: We move the first point by a few metres. We see how much the result of the test changes for no real reason.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    public void Ratio_IgnitionMovedInsideItsCell_WritesTheSpread()
    {
        // Arrange
        StudyOut.Folder();
        List<string> lines = ["scheme,rule,shift_x,shift_y,axis_cells_pct,diagonal_cells_pct,ratio_cells,ratio_area,ratio_head,axis_head_pct,diagonal_head_pct"];
        var jobs = (from scheme in Schemes.Keys from rule in SlowStarts from i in Enumerable.Range(0, 5) from j in Enumerable.Range(0, 5) select (scheme, rule, X: i / 5.0, Y: j / 5.0)).ToArray();
        var found = new string[jobs.Length];

        // Act
        Parallel.For(0, jobs.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, q =>
        {
            var (scheme, rule, x, y) = jobs[q];
            Row a = Burn(30, 0, With(rule, Schemes[scheme]), [5400], (x, y))[0], d = Burn(30, 45, With(rule, Schemes[scheme]), [5400], (x, y))[0];
            found[q] = string.Join(',', scheme, rule, StudyOut.N(x), StudyOut.N(y), StudyOut.N(a.CellsPct, "0.00"), StudyOut.N(d.CellsPct, "0.00"), StudyOut.N((100 + d.CellsPct) / (100 + a.CellsPct), "0.0000"),
                StudyOut.N((100 + d.AreaPct) / (100 + a.AreaPct), "0.0000"), StudyOut.N((100 + d.HeadPct) / (100 + a.HeadPct), "0.0000"), StudyOut.N(a.HeadPct, "0.00"), StudyOut.N(d.HeadPct, "0.00"));
        });

        // Assert
        StudyOut.Write("grid-shift.csv", [.. lines, .. found]);
        Assert.HasCount(Schemes.Count * 75, found);
    }

    /// <summary>
    /// What:  the same error with one setting of the front solver changed at a time.
    /// Why:   without it the part of the solver that makes the error stays unknown.
    /// ELI18: We change one thing in the calculation at a time. We see which one makes the error.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    public void Front_OneSettingChanged_WritesTheError()
    {
        // Arrange
        StudyOut.Folder();
        static Action<LevelSetSpreadParams> Set(bool second, bool extension, double extra = 2, int every = 10, double nu = 0.2) => p =>
        {
            p.SecondOrder = second;
            p.BurntExtension = extension;
            p.BurntExtensionMaxExtraCells = extra;
            p.ReinitEvery = every;
            p.Nu = nu;
        };
        (string Name, Action<LevelSetSpreadParams>? Set)[] settings =
        [
            ("as in the TypeScript", null), ("closing", Set(false, true)), ("0 extra cells", Set(false, true, extra: 0)), ("no extension", Set(false, false)), ("front", Set(true, false)),
            ("front, every step", Set(true, false, every: 1)), ("front, every 3 steps", Set(true, false, every: 3)), ("front, every 30 steps", Set(true, false, every: 30)), ("front, no smoothing", Set(true, false, nu: 0)),
        ];
        var jobs = (from s in settings from cell in new double[] { 30, 15 } from a in new double[] { 0, 45 } select (s, cell, a)).ToArray();
        var found = new string[jobs.Length];

        // Act
        Parallel.For(0, jobs.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, q =>
        {
            var (s, cell, a) = jobs[q];
            try { found[q] = $"\"{s.Name}\",{cell},{a},{Text(Burn(cell, a, With("none", p => { p.Junction.OnlyClosing = s.Set is not null; s.Set?.Invoke(p.LevelSet); }), [10800], (0, 0))[0])}"; }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or IndexOutOfRangeException) { found[q] = $"\"{s.Name}\",{cell},{a},{e.GetType().Name}"; }
        });

        // Assert
        StudyOut.Write("grid-settings.csv", [$"setting,cell_m,angle,{Header}", .. found]);
        Assert.HasCount(settings.Length * 4, found);
    }
}
