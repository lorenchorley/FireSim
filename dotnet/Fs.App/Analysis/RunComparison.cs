// The difference of two runs of the same place (CONTRACT.md section 6): "what if", and application against reference. New in .NET.
//
// - Length: both runs are read up to the end of the shorter one. What burns later counts as not burnt in both.
// - Cells: the map uses the smaller cells of the two. A run with larger cells is read there by a straight line between its
//   four nearest cells where all four burnt; at the edge the nearest cell decides. Whether ground burnt is always read from
//   the nearest cell. Areas are exact for any two grids: the overlap of every pair of cells is measured, not counted.
// - Ground that burnt in one run only has a verdict and no number: its time difference is NaN and is in no mean.
// - Every difference is run B minus run A.
namespace Fs.App.Analysis;

public enum CellVerdict : byte { Unburnt = 0, Both = 1, OnlyA = 2, OnlyB = 3, Outside = 4 }

/// <summary>One run, by its last stored picture.</summary>
/// <param name="Time">Simulated time of that picture (s since the start).</param>
/// <param name="Air">The air for the wind difference: that of the moment compared, see <see cref="RunDifference.Time"/>.</param>
public sealed record ComparedRun(string Name, FireField Fire, double Time, AtmosphereView? Air = null);

/// <summary>Where one run is more than Tolerance earlier or later than the other, as parts (0 to 1) of the ground burnt in both.</summary>
public sealed record ArrivalSummary(double MedianS, double MeanS, double LowS, double HighS, double EarlierShare, double LaterShare);

public sealed class WindDifference
{
    public required GridSpec Grid { get; init; }
    /// <summary>Speed of run B minus speed of run A, 10 m above the ground (m/s).</summary>
    public required float[] SpeedMs { get; init; }
    public required double MeanA { get; init; }
    public required double MeanB { get; init; }
    /// <summary>Mean length of the difference of the two wind arrows: also counts a change of direction (m/s).</summary>
    public required double MeanVector { get; init; }
    /// <summary>The same within <see cref="RunComparison.NearFireM"/> of ground that burnt in either run; NaN without such ground.</summary>
    public required double NearFireVector { get; init; }
}

public sealed class RunDifference
{
    public required string NameA { get; init; }
    public required string NameB { get; init; }
    /// <summary>Both runs are compared up to here (s since the start).</summary>
    public required double Time { get; init; }
    public required double EndA { get; init; }
    public required double EndB { get; init; }
    public required double CellA { get; init; }
    public required double CellB { get; init; }

    public required GridSpec Grid { get; init; }
    public required byte[] Verdict { get; init; }
    /// <summary>Arrival in run B minus arrival in run A (s); NaN unless both burnt the cell.</summary>
    public required float[] ArrivalS { get; init; }

    public required double AreaAHa { get; init; }
    public required double AreaBHa { get; init; }
    public required double BothHa { get; init; }
    public double OnlyAHa => AreaAHa - BothHa;
    public double OnlyBHa => AreaBHa - BothHa;
    /// <summary>Ground burnt in both, as a part of the ground burnt in at least one (0 to 1); NaN when nothing burnt.</summary>
    public double Shared => AreaAHa + AreaBHa - BothHa is > 0 and var all ? BothHa / all : double.NaN;

    /// <summary>null when no ground burnt in both.</summary>
    public required ArrivalSummary? Arrival { get; init; }
    public required WindDifference? Wind { get; init; }
    /// <summary>Why there is no wind difference; null when there is one.</summary>
    public required string? NoWindBecause { get; init; }
}

public static class RunComparison
{
    public const double NearFireM = 1000;
    /// <summary>Less than this counts as the same time (s).</summary>
    public const double ToleranceS = 60;
    /// <summary>The two winds must belong to the same moment within this (s): the age at which the screens call air old.</summary>
    public const double WindApartS = 90;

    /// <summary>null when the two runs can be compared, else the reason in words for the screen.</summary>
    public static string? WhyNot(ComparedRun a, ComparedRun b)
    {
        var (p, q) = (a.Fire.Grid.Origin, b.Fire.Grid.Origin);
        if (Math.Abs(p.Lat - q.Lat) > 1e-6 || Math.Abs(p.Lon - q.Lon) > 1e-6) return "The two runs are not of the same place.";
        return Common(a.Fire.Grid, b.Fire.Grid) is null ? "The two runs share no ground." : null;
    }

    public static RunDifference Compare(ComparedRun a, ComparedRun b)
    {
        if (WhyNot(a, b) is { } reason) throw new ArgumentException(reason);
        var time = Math.Min(a.Time, b.Time);
        var (ga, gb) = (a.Fire.Grid, b.Fire.Grid);
        var common = Common(ga, gb)!.Value;
        var g = ga.CellSize <= gb.CellSize ? ga : gb;
        var n = g.Nx * g.Ny;
        var verdict = new byte[n];
        var arrival = new float[n];
        var both = new List<double>();
        for (var k = 0; k < n; k++)
        {
            arrival[k] = float.NaN;
            var (x, y) = (g.X0 + k % g.Nx * g.CellSize, g.Y0 + k / g.Nx * g.CellSize);
            if (x < common.West || x > common.East || y < common.South || y > common.North)
            {
                verdict[k] = (byte)CellVerdict.Outside;
                continue;
            }

            var (ta, tb) = (Arrival(a.Fire, x, y, time), Arrival(b.Fire, x, y, time));
            verdict[k] = (byte)((ta, tb) switch { (null, null) => CellVerdict.Unburnt, (_, null) => CellVerdict.OnlyA, (null, _) => CellVerdict.OnlyB, _ => CellVerdict.Both });
            if (ta is null || tb is null) continue;
            arrival[k] = (float)(tb.Value - ta.Value);
            both.Add(tb.Value - ta.Value);
        }

        var (areaA, areaB, areaBoth) = Areas(a.Fire, b.Fire, time, common);
        var wind = Wind(a, b, verdict, g, out var noWind);
        return new RunDifference
        {
            NameA = a.Name, NameB = b.Name, Time = time, EndA = a.Time, EndB = b.Time, CellA = ga.CellSize, CellB = gb.CellSize,
            Grid = g, Verdict = verdict, ArrivalS = arrival, AreaAHa = areaA / 1e4, AreaBHa = areaB / 1e4, BothHa = areaBoth / 1e4,
            Arrival = Summary(both), Wind = wind, NoWindBecause = noWind,
        };
    }

    private readonly record struct Box(double West, double South, double East, double North);

    private static Box Extent(GridSpec g) =>
        new(g.X0 - g.CellSize / 2, g.Y0 - g.CellSize / 2, g.X0 + (g.Nx - 0.5) * g.CellSize, g.Y0 + (g.Ny - 0.5) * g.CellSize);

    private static Box? Common(GridSpec a, GridSpec b)
    {
        var (p, q) = (Extent(a), Extent(b));
        var c = new Box(Math.Max(p.West, q.West), Math.Max(p.South, q.South), Math.Min(p.East, q.East), Math.Min(p.North, q.North));
        return c.East > c.West && c.North > c.South ? c : null;
    }

    private static bool Burnt(FireField f, int k, double time) => k >= 0 && f.ArrivalTime[k] >= 0 && f.ArrivalTime[k] <= time;

    /// <summary>When the fire reached a place (s), or null when it had not by <paramref name="time"/>.</summary>
    internal static double? Arrival(FireField f, double x, double y, double time)
    {
        var g = f.Grid;
        var nearest = Grids.CellAt(g, x, y);
        if (!Burnt(f, nearest, time)) return null;
        var fx = Math.Clamp((x - g.X0) / g.CellSize, 0, g.Nx - 1);
        var fy = Math.Clamp((y - g.Y0) / g.CellSize, 0, g.Ny - 1);
        var i = Math.Min((int)fx, g.Nx - 2);
        var j = Math.Min((int)fy, g.Ny - 2);
        var k = j * g.Nx + i;
        if (!Burnt(f, k, time) || !Burnt(f, k + 1, time) || !Burnt(f, k + g.Nx, time) || !Burnt(f, k + g.Nx + 1, time)) return f.ArrivalTime[nearest];
        var (tx, ty) = (fx - i, fy - j);
        var t = f.ArrivalTime;
        return (1 - ty) * ((1 - tx) * t[k] + tx * t[k + 1]) + ty * ((1 - tx) * t[k + g.Nx] + tx * t[k + g.Nx + 1]);
    }

    /// <summary>Burnt ground of each run and of both (m2) in the common ground: both grids are cut into the rectangles that lie in one cell of each.</summary>
    private static (double A, double B, double Both) Areas(FireField a, FireField b, double time, Box box)
    {
        var xs = Cuts(a.Grid.X0, a.Grid.CellSize, a.Grid.Nx, b.Grid.X0, b.Grid.CellSize, b.Grid.Nx, box.West, box.East);
        var ys = Cuts(a.Grid.Y0, a.Grid.CellSize, a.Grid.Ny, b.Grid.Y0, b.Grid.CellSize, b.Grid.Ny, box.South, box.North);
        double areaA = 0, areaB = 0, both = 0;
        for (var j = 1; j < ys.Count; j++)
        {
            for (var i = 1; i < xs.Count; i++)
            {
                var (x, y) = ((xs[i] + xs[i - 1]) / 2, (ys[j] + ys[j - 1]) / 2);
                var size = (xs[i] - xs[i - 1]) * (ys[j] - ys[j - 1]);
                var inA = Burnt(a, Grids.CellAt(a.Grid, x, y), time);
                var inB = Burnt(b, Grids.CellAt(b.Grid, x, y), time);
                if (inA) areaA += size;
                if (inB) areaB += size;
                if (inA && inB) both += size;
            }
        }

        return (areaA, areaB, both);
    }

    private static List<double> Cuts(double a0, double cellA, int na, double b0, double cellB, int nb, double from, double to)
    {
        var all = new List<double> { from, to };
        for (var i = 0; i <= na; i++) all.Add(a0 + (i - 0.5) * cellA);
        for (var i = 0; i <= nb; i++) all.Add(b0 + (i - 0.5) * cellB);
        all.Sort();
        var cuts = new List<double>();
        foreach (var c in all)
        {
            if (c >= from && c <= to && (cuts.Count == 0 || c - cuts[^1] > 1e-6)) cuts.Add(c);
        }

        return cuts;
    }

    private static ArrivalSummary? Summary(List<double> d)
    {
        if (d.Count == 0) return null;
        d.Sort();
        double At(double share)
        {
            var p = share * (d.Count - 1);
            var i = (int)p;
            return i + 1 < d.Count ? d[i] + (d[i + 1] - d[i]) * (p - i) : d[i];
        }

        return new ArrivalSummary(At(0.5), d.Average(), At(0.1), At(0.9), d.Count(v => v < -ToleranceS) / (double)d.Count, d.Count(v => v > ToleranceS) / (double)d.Count);
    }

    private static WindDifference? Wind(ComparedRun a, ComparedRun b, byte[] verdict, GridSpec fire, out string? because)
    {
        because = null;
        if (a.Air is not { } p || b.Air is not { } q || p.SurfaceU.Length == 0 || q.SurfaceU.Length == 0)
        {
            because = "At least one of the runs holds no calculated wind.";
            return null;
        }

        if (Math.Abs((p.Time ?? a.Time) - (q.Time ?? b.Time)) > WindApartS)
        {
            because = "The two runs hold no wind of the same moment.";
            return null;
        }

        var g = p.Grid.CellSize >= q.Grid.CellSize ? p.Grid : q.Grid;
        var other = ReferenceEquals(g, p.Grid) ? q.Grid : p.Grid;
        var burnt = new List<(double X, double Y)>();
        for (var k = 0; k < verdict.Length; k++)
        {
            if (verdict[k] is (byte)CellVerdict.Both or (byte)CellVerdict.OnlyA or (byte)CellVerdict.OnlyB) burnt.Add((fire.X0 + k % fire.Nx * fire.CellSize, fire.Y0 + k / fire.Nx * fire.CellSize));
        }

        var speed = new float[g.Nx * g.Ny];
        double sumA = 0, sumB = 0, vector = 0, near = 0;
        int count = 0, countNear = 0;
        for (var k = 0; k < speed.Length; k++)
        {
            var (x, y) = (g.X0 + k % g.Nx * g.CellSize, g.Y0 + k / g.Nx * g.CellSize);
            speed[k] = float.NaN;
            if (x < other.X0 || y < other.Y0 || x > other.X0 + (other.Nx - 1) * other.CellSize || y > other.Y0 + (other.Ny - 1) * other.CellSize) continue;
            var (ua, va) = (Between(p.Grid, p.SurfaceU, x, y), Between(p.Grid, p.SurfaceV, x, y));
            var (ub, vb) = (Between(q.Grid, q.SurfaceU, x, y), Between(q.Grid, q.SurfaceV, x, y));
            var (sa, sb) = (Math.Sqrt(ua * ua + va * va), Math.Sqrt(ub * ub + vb * vb));
            var d = Math.Sqrt((ub - ua) * (ub - ua) + (vb - va) * (vb - va));
            speed[k] = (float)(sb - sa);
            sumA += sa;
            sumB += sb;
            vector += d;
            count++;
            if (!burnt.Exists(c => (c.X - x) * (c.X - x) + (c.Y - y) * (c.Y - y) <= NearFireM * NearFireM)) continue;
            near += d;
            countNear++;
        }

        if (count == 0)
        {
            because = "The winds of the two runs cover no common ground.";
            return null;
        }

        return new WindDifference { Grid = g, SpeedMs = speed, MeanA = sumA / count, MeanB = sumB / count, MeanVector = vector / count, NearFireVector = countNear == 0 ? double.NaN : near / countNear };
    }

    private static double Between(GridSpec g, float[] f, double x, double y)
    {
        var fx = Math.Clamp((x - g.X0) / g.CellSize, 0, g.Nx - 1);
        var fy = Math.Clamp((y - g.Y0) / g.CellSize, 0, g.Ny - 1);
        var i = Math.Min((int)fx, g.Nx - 2);
        var j = Math.Min((int)fy, g.Ny - 2);
        var (tx, ty) = (fx - i, fy - j);
        var k = j * g.Nx + i;
        return (1 - ty) * ((1 - tx) * f[k] + tx * f[k + 1]) + ty * ((1 - tx) * f[k + g.Nx] + tx * f[k + g.Nx + 1]);
    }
}
