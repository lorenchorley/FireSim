// Finds the camera: from a start (EXIF, or the user's two points on the map) to the camera whose computed horizon and marked points fit the photo.
// A coarse search over direction and lens, then damped least squares over direction, tilt, roll, lens and place, each held near its start by how sure it is.
// With a map of near and far from the depth network, the candidates are also judged by how well the ground they would see has the same near and far.
namespace Fs.Cliffs;

/// <summary>The same point in the photo (pixels) and on the ground.</summary>
public readonly record struct MarkedPoint(double U, double V, double X, double Y);

/// <param name="PlaceErrorM">How far the true place may be from the start (one standard deviation).</param>
/// <param name="FocalKnown">The lens comes from the file and not from a guess.</param>
public sealed record PoseStart(Vec3 Eye, double YawDeg, double PitchDeg, double FocalPx, double PlaceErrorM, bool FocalKnown, double YawSearchDeg = 20);

/// <param name="Sure">False: do not use this camera without more marked points. <paramref name="Why"/> says what is wrong.</param>
/// <param name="Refused">Never draw anything with this camera, also when the user accepts a camera that is not sure.</param>
public sealed record PoseResult(Camera Camera, bool Sure, string Why, double SkylineRmsPx, double PointsRmsPx, double SkylineShare, double YawErrorDeg, bool Refused = false);

/// <summary>What the best camera fits like, and what else fits about as well. Pixels are those of a picture 1200 pixels wide.</summary>
public sealed record CameraFit(double YawDeg, double FieldDeg, double SkylinePx, double PointsPx, int Points = 0, double YawSpreadDeg = 0, double? RivalYawDeg = null);

public static class PoseSolver
{
    /// <summary>Ground nearer than this is not used: the 10 m terrain rounds off the edge that a lookout stands on.</summary>
    public const double NearM = 60;
    const double StepDeg = 0.2;
    /// <summary>
    /// The limits between a sure camera, one that is not sure (the user may go on) and a refused one. Set from three runs with one real
    /// photo: a right camera left 4.8 pixels between the two skylines, a wrong one 15.9. The third, 3.5 pixels, was wrong in its width:
    /// no limit on the fit finds that, only the comparison of widths.
    /// </summary>
    public const double SureSkylinePx = 7, RefusedSkylinePx = 12, SurePointsPx = 25, RefusedPointsPx = 40, SureSpreadDeg = 1, RefusedSpreadDeg = 3;
    /// <summary>The widths of view (degrees) that the search starts from when neither the file nor the user says the width.</summary>
    static readonly double[] StartFieldsDeg = [35, 50, 65, 85];
    /// <summary>Two widths are very different when the focal lengths differ by more than this factor.</summary>
    const double OtherWidth = 1.18;
    const string Help = "Build a larger area, so that the far hills of the photo are inside it; mark two or three points by hand; or give the width of view.";

    /// <summary>Sure, not sure, or refused, with the reason in words for the screen.</summary>
    public static (bool Sure, bool Refused, string Why) Judge(CameraFit f)
    {
        bool byPoints = f.Points >= 3;
        if (f.RivalYawDeg is { } other)
            return (false, true, $"Two directions fit almost equally well ({f.YawDeg:0} and {other:0} degrees). {Help}");
        if (byPoints ? !(f.PointsPx <= RefusedPointsPx) : !(f.SkylinePx <= RefusedSkylinePx))
            return (false, true, byPoints ? $"The marked points do not fit the terrain ({f.PointsPx:0} pixels apart). Check them. {Help}"
                : $"The horizon of the terrain does not fit the skyline of the photo ({f.SkylinePx:0} pixels apart). {Help}");
        if (f.Points > 0 && f.PointsPx > RefusedPointsPx) return (false, true, $"The marked points do not fit the terrain ({f.PointsPx:0} pixels apart). Check them. {Help}");
        if (f.YawSpreadDeg > RefusedSpreadDeg) return (false, true, $"The direction is uncertain by about {f.YawSpreadDeg:0} degrees. {Help}");
        if (f.YawSpreadDeg > SureSpreadDeg) return (false, false, $"The direction is uncertain by about {f.YawSpreadDeg:0.0} degrees. Mark more points.");
        if (!byPoints && f.SkylinePx > SureSkylinePx) return (false, false, $"The horizon of the terrain fits the skyline of the photo only roughly ({f.SkylinePx:0} pixels apart). Mark points.");
        if (f.Points > 0 && f.PointsPx > SurePointsPx) return (false, false, $"The marked points fit the terrain only roughly ({f.PointsPx:0} pixels apart). Check them.");
        return (true, false, "");
    }

    /// <summary>
    /// Of answers found from different starting widths, the one that fits best, and a very different width that fits about as well
    /// (null when there is none). Fits are misfits: smaller is better.
    /// </summary>
    public static (int Best, int? Rival) ChooseWidth(IReadOnlyList<(double FocalPx, double Misfit)> found)
    {
        int best = 0;
        for (int i = 1; i < found.Count; i++) if (found[i].Misfit < found[best].Misfit) best = i;
        double limit = found[best].Misfit * 1.6 + 1.5;
        int? rival = null;
        for (int i = 0; i < found.Count; i++)
        {
            double ratio = found[i].FocalPx / found[best].FocalPx;
            if ((ratio > OtherWidth || ratio < 1 / OtherWidth) && found[i].Misfit <= limit && (rival is null || found[i].Misfit < found[rival.Value].Misfit)) rival = i;
        }
        return (best, rival);
    }
    const int N = 7; // yaw, pitch, roll, ln(focal), x, y, z

    sealed class Problem(SiteTerrain terrain, Skyline sky, IReadOnlyList<MarkedPoint> points, PoseStart start, int width, int height, Nearness? near)
    {
        readonly double _unit = width / 1200.0;
        public readonly double[] Sigma = [Math.Max(4, start.YawSearchDeg / 2), 6, 1.5, start.FocalKnown ? 0.04 : 0.25, start.PlaceErrorM, start.PlaceErrorM, 5];
        public readonly double[] Origin = [start.YawDeg, start.PitchDeg, 0, Math.Log(start.FocalPx), start.Eye.X, start.Eye.Y, start.Eye.Z];
        public readonly int[] Columns = Enumerable.Range(0, 240).Select(i => (int)((i + 0.5) * width / 240)).Where(x => double.IsFinite(sky.Row[x])).ToArray();
        Vec3 _eye;
        readonly Dictionary<int, HorizonPoint> _known = [];

        public Camera Of(double[] p) => new(new(p[4], p[5], p[6]), p[0], p[1], p[2], Math.Exp(p[3]), width, height);

        HorizonPoint[] HorizonFor(Camera c)
        {
            if (c.Position != _eye) { _eye = c.Position; _known.Clear(); }
            double half = c.HorizontalFieldDeg / 2 + 12;
            int from = (int)Math.Floor((c.YawDeg - half) / StepDeg), to = (int)Math.Ceiling((c.YawDeg + half) / StepDeg);
            var h = new HorizonPoint[to - from + 1];
            for (int i = from; i <= to; i++)
            {
                if (!_known.TryGetValue(i, out var q)) _known[i] = q = terrain.Horizon(c.Position, i * StepDeg, NearM);
                h[i - from] = q;
            }
            return h;
        }

        /// <summary>Row of the computed horizon in each used column, with the part of the residual that the terrain's own error explains.</summary>
        public void Residuals(double[] p, List<double> r, List<bool>? isPoint = null)
        {
            r.Clear(); isPoint?.Clear();
            var c = Of(p);
            var h = HorizonFor(c);
            int k = 0;
            var line = Project(c, h);
            foreach (int x in Columns)
            {
                double u = x + 0.5;
                while (k < line.Count - 2 && line[k + 1].U < u) k++;
                double value = 6;
                if (line.Count > 1 && line[k].U <= u && line[k + 1].U >= u && line[k + 1].U > line[k].U)
                {
                    var (a, b) = (line[k], line[k + 1]);
                    double t = (u - a.U) / (b.U - a.U), v = a.V + (b.V - a.V) * t, d = Math.Min(a.Distance, b.Distance);
                    // 3 pixels, and 5 m of trees or terrain error where the horizon is
                    double sigma = Math.Sqrt(9 * _unit * _unit + Math.Pow(c.FocalPx * 5 / d, 2));
                    value = (sky.Row[x] - v) / sigma;
                    // Beyond the edge of the terrain there may be higher ground.
                    if ((a.Open || b.Open) && value < 0) value *= 0.2;
                }
                r.Add(Robust(value) * Math.Sqrt(60.0 / Math.Max(60, Columns.Length)));
                isPoint?.Add(false);
            }
            foreach (var m in points)
            {
                var (u, v, d) = c.Project(c.Sighted(new(m.X, m.Y, terrain.Height(m.X, m.Y))));
                double sigma = Math.Sqrt(16 * _unit * _unit + Math.Pow(c.FocalPx * 8 / Math.Max(d, 20), 2));
                // A person chose these points: a large error keeps pulling, more gently than its square.
                r.Add(d > 1 ? Firm((m.U - u) / sigma) : 9); r.Add(d > 1 ? Firm((m.V - v) / sigma) : 9);
                isPoint?.Add(true); isPoint?.Add(true);
            }
        }

        public double Cost(double[] p, List<double> r)
        {
            Residuals(p, r);
            double s = 0;
            foreach (double v in r) s += v * v;
            for (int i = 0; i < N; i++) s += Math.Pow((i == 0 ? Camera.AngleDiff(p[0], Origin[0]) : p[i] - Origin[i]) / Sigma[i], 2);
            return s;
        }

        static double Firm(double v) => Math.Sign(v) * Math.Sqrt(8 * (Math.Sqrt(1 + v * v / 4) - 1));

        /// <summary>0 when the ground seen by this camera is near and far where the network says so, up to 60 when it is not.</summary>
        public double DepthCost(double[] p)
        {
            if (near is null) return 0;
            const int Across = 72;
            var c = Of(p);
            int down = Math.Max(8, Across * height / width);
            var x = new List<double>(); var y = new List<double>();
            int blocked = 0;
            for (int j = 0; j < down; j++)
                for (int i = 0; i < Across; i++)
                {
                    double u = (i + 0.5) * width / Across, v = (j + 0.5) * height / down;
                    if (v < sky.Row[(int)u] + 4 * _unit) continue;
                    double d = terrain.Cast(c.Position, c.Ray(u, v), NearM);
                    if (double.IsInfinity(d)) { blocked++; continue; }
                    if (d < DepthFit.NearM) continue;
                    x.Add(near.Values[(int)(v * near.Height / height) * near.Width + (int)(u * near.Width / width)]); y.Add(d);
                }
            int n = x.Count;
            if (n < 100) return 60;
            double a = 0, b = 0, scale = 1;
            var e = new double[n];
            for (int turn = 0; turn < 10; turn++)
            {
                double s1 = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
                for (int k = 0; k < n; k++)
                {
                    double q = turn == 0 ? 1 : 1 / (1 + Math.Pow(e[k] / (2 * scale), 2)), ww = q * y[k] * y[k];
                    s1 += ww; sx += ww * x[k]; sy += ww / y[k]; sxx += ww * x[k] * x[k]; sxy += ww * x[k] / y[k];
                }
                double det = s1 * sxx - sx * sx;
                if (det <= 0) return 60;
                a = (s1 * sxy - sx * sy) / det; b = (sy - a * sx) / s1;
                for (int k = 0; k < n; k++) e[k] = Math.Abs((a * x[k] + b) * y[k] - 1);
                var o = (double[])e.Clone(); Array.Sort(o);
                scale = Math.Max(0.02, o[n / 2]);
            }
            if (a <= 0) return 60;
            double s = blocked;
            foreach (double v in e) s += Math.Min(1, v * v / 0.04);
            return 60 * s / (n + blocked);
        }

        /// <summary>Grows like the value itself when small and slowly when large (Cauchy), so a few wrong columns do not pull.</summary>
        static double Robust(double v) => Math.Sign(v) * Math.Sqrt(4 * Math.Log(1 + v * v / 4));
    }

    static HorizonPoint[] HorizonOf(SiteTerrain t, Vec3 eye, double fromDeg, double toDeg)
    {
        int n = (int)Math.Ceiling((toDeg - fromDeg) / StepDeg) + 1;
        var o = new HorizonPoint[n];
        for (int i = 0; i < n; i++) o[i] = t.Horizon(eye, fromDeg + (toDeg - fromDeg) * i / (n - 1), NearM);
        return o;
    }

    static List<(double U, double V, double Distance, bool Open)> Project(Camera c, HorizonPoint[] h)
    {
        var line = new List<(double U, double V, double Distance, bool Open)>(h.Length);
        foreach (var q in h)
        {
            if (q.Distance <= 0) continue;
            var (u, v, d) = c.Project(q.Point);
            if (d > 1 && (line.Count == 0 || u > line[^1].U)) line.Add((u, v, q.Distance, q.Open));
        }
        return line;
    }

    /// <summary>The computed horizon in the picture, for drawing: column and row.</summary>
    public static List<(double U, double V)> HorizonLine(SiteTerrain t, Camera c)
    {
        double half = c.HorizontalFieldDeg / 2 + 12;
        return Project(c, HorizonOf(t, c.Position, c.YawDeg - half, c.YawDeg + half)).ConvertAll(q => (q.U, q.V));
    }

    /// <summary>
    /// The camera of the photo. With a lens from the file or the user, one search. Without, one search from each of several widths of
    /// view: the best is kept, and the answer is refused when a very different width fits about as well.
    /// </summary>
    public static PoseResult Solve(SiteTerrain terrain, Skyline sky, IReadOnlyList<MarkedPoint> points, PoseStart start, int width, int height, Nearness? near = null, CancellationToken stop = default)
    {
        if (start.FocalKnown) return SolveFrom(terrain, sky, points, start, width, height, near, stop);
        var found = StartFieldsDeg.Select(f => SolveFrom(terrain, sky, points, start with { FocalPx = width / 2.0 / Math.Tan(f * Math.PI / 360) }, width, height, near, stop)).ToList();
        double unit = width / 1200.0;
        var (best, rival) = ChooseWidth(found.ConvertAll(r => (r.Camera.FocalPx,
            double.IsFinite(r.SkylineRmsPx) ? (r.SkylineRmsPx + (double.IsFinite(r.PointsRmsPx) ? r.PointsRmsPx / 3 : 0)) / unit : double.MaxValue)));
        var chosen = found[best];
        if (rival is not { } i || chosen.Refused) return chosen;
        var (a, b) = (chosen.Camera.HorizontalFieldDeg, found[i].Camera.HorizontalFieldDeg);
        return chosen with
        {
            Sure = false, Refused = true,
            Why = $"Two very different widths of view fit almost equally well ({Math.Min(a, b):0} and {Math.Max(a, b):0} degrees). Give the width of view, or mark two or three points by hand.",
        };
    }

    static PoseResult SolveFrom(SiteTerrain terrain, Skyline sky, IReadOnlyList<MarkedPoint> points, PoseStart start, int width, int height, Nearness? near, CancellationToken stop)
    {
        Problem New() => new(terrain, sky, points, start, width, height, near);
        var q = New();
        var r = new List<double>();
        double share = q.Columns.Length / 240.0;
        if (q.Columns.Length < 24 && points.Count < 3)
            return new(q.Of(q.Origin), false, "Too little skyline in the photo. Mark at least three points in the photo and on the map.", double.NaN, double.NaN, share, double.NaN, true);

        // Coarse search. The tilt that brings the horizon to the right height is found first for each direction and lens.
        var starts = new List<(double Cost, double[] P)>();
        double[] lenses = start.FocalKnown ? [0] : [-0.12, 0, 0.12];
        foreach (double lens in lenses)
            for (double dy = -start.YawSearchDeg; dy <= start.YawSearchDeg; dy += 1)
            {
                stop.ThrowIfCancellationRequested();
                (double Cost, double[] P) best = (double.MaxValue, q.Origin);
                for (double dp = -9; dp <= 9; dp += 1.5)
                {
                    var p = (double[])q.Origin.Clone();
                    p[0] += dy; p[1] += dp; p[3] += lens;
                    double c = q.Cost(p, r);
                    if (c < best.Cost) best = (c, p);
                }
                starts.Add(best);
            }
        starts.Sort((a, b) => a.Cost.CompareTo(b.Cost));
        var chosen = new List<double[]>();
        foreach (var s in starts)
        {
            if (chosen.Count == 8) break;
            if (chosen.TrueForAll(c => Math.Abs(c[0] - s.P[0]) > 1.5 || Math.Abs(c[3] - s.P[3]) > 0.1)) chosen.Add(s.P);
        }
        int threads = Math.Min(4, Environment.ProcessorCount);
        var ends = Run(chosen.ConvertAll(p => (p, false)));
        if (near is not null)
        {
            // The best few again from places around them: a step sideways at a cliff edge changes what is seen, but hardly the skyline.
            double reach = start.PlaceErrorM * 0.6;
            var around = new List<(double[], bool)>();
            foreach (var e in ends.Take(3))
                foreach (var (dx, dy) in ((double, double)[])[(1, 0), (-1, 0), (0, 1), (0, -1), (0.7, 0.7), (0.7, -0.7), (-0.7, 0.7), (-0.7, -0.7)])
                {
                    var p = (double[])e.P.Clone(); p[4] += dx * reach; p[5] += dy * reach;
                    around.Add((p, true));
                }
            ends.AddRange(Run(around)); ends.Sort((a, b) => a.Cost.CompareTo(b.Cost));
            var last = new List<(double[], bool)>();
            foreach (var (dx, dy) in ((double, double)[])[(1, 0), (-1, 0), (0, 1), (0, -1)])
            {
                var p = (double[])ends[0].P.Clone(); p[4] += dx * reach * 0.4; p[5] += dy * reach * 0.4;
                last.Add((p, true));
            }
            ends.AddRange(Run(last)); ends.Sort((a, b) => a.Cost.CompareTo(b.Cost));
        }
        var (cost, end, spread) = ends[0];

        List<(double Cost, double[] P, double YawError)> Run(List<(double[] P, bool Hold)> from)
        {
            var o = new (double, double[], double)[from.Count];
            Parallel.For(0, from.Count, new ParallelOptions { MaxDegreeOfParallelism = threads, CancellationToken = stop }, i =>
            {
                var own = New();
                var (c, p, y) = Descend(own, from[i].P, from[i].Hold, stop);
                o[i] = (c + own.DepthCost(p), p, y);
            });
            var l = o.ToList();
            l.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            return l;
        }

        var cam = q.Of(end) with { YawDeg = Camera.Angle360(end[0]) };
        (double skyRms, double pointRms) = Misfit(terrain, sky, points, cam, q.Columns);
        double unit = width / 1200.0;
        // Other answers that fit about as well: a large difference is a second place, a small one is part of the uncertainty.
        var close = ends.FindAll(e => e.Cost < cost + 4);
        spread = Math.Max(spread, close.Where(e => Math.Abs(Camera.AngleDiff(e.P[0], end[0])) <= 3).Max(e => Math.Abs(Camera.AngleDiff(e.P[0], end[0]))) / 2);
        var rival = ends.Find(e => Math.Abs(Camera.AngleDiff(e.P[0], end[0])) > 3 && e.Cost < cost + 4);
        var (sure, refused, why) = Judge(new(cam.YawDeg, cam.HorizontalFieldDeg, skyRms / unit, pointRms / unit, points.Count, spread,
            rival.P is null ? null : Camera.Angle360(rival.P[0])));
        return new(cam, sure, why, skyRms, pointRms, share, spread, refused);
    }

    /// <summary>Middle-half RMS of the skyline (a fifth of the columns, the worst, left out) and RMS of the points, in pixels.</summary>
    static (double Sky, double Points) Misfit(SiteTerrain t, Skyline sky, IReadOnlyList<MarkedPoint> points, Camera c, int[] columns)
    {
        var line = HorizonLine(t, c);
        var e = new List<double>();
        int k = 0;
        foreach (int x in columns)
        {
            double u = x + 0.5;
            while (k < line.Count - 2 && line[k + 1].U < u) k++;
            if (line.Count > 1 && line[k].U <= u && line[k + 1].U >= u) e.Add(Math.Pow(sky.Row[x] - (line[k].V + (line[k + 1].V - line[k].V) * (u - line[k].U) / (line[k + 1].U - line[k].U)), 2));
        }
        e.Sort();
        int keep = e.Count * 4 / 5;
        double s = 0;
        foreach (var m in points)
        {
            var (u, v, _) = c.Project(c.Sighted(new(m.X, m.Y, t.Height(m.X, m.Y))));
            s += (u - m.U) * (u - m.U) + (v - m.V) * (v - m.V);
        }
        return (keep > 0 ? Math.Sqrt(e.Take(keep).Sum() / keep) : double.NaN, points.Count > 0 ? Math.Sqrt(s / points.Count) : double.NaN);
    }

    static (double Cost, double[] P, double YawError) Descend(Problem q, double[] p0, bool holdPlace, CancellationToken stop)
    {
        double[] step = [0.02, 0.02, 0.02, 0.001, 1.0, 1.0, 0.3];
        var p = (double[])p0.Clone();
        List<double> r = [], r2 = [];
        double cost = q.Cost(p, r), damp = 1e-2;
        var a = new double[N, N];
        for (int turn = 0; turn < 40; turn++)
        {
            stop.ThrowIfCancellationRequested();
            q.Residuals(p, r);
            var j = new double[N][];
            for (int i = 0; i < N; i++)
            {
                var pp = (double[])p.Clone(); pp[i] += step[i];
                q.Residuals(pp, r2);
                j[i] = new double[r.Count];
                for (int k = 0; k < r.Count; k++) j[i][k] = (r2[k] - r[k]) / step[i];
            }
            var g = new double[N];
            for (int i = 0; i < N; i++)
            {
                for (int m = 0; m <= i; m++) { double s = 0; for (int k = 0; k < r.Count; k++) s += j[i][k] * j[m][k]; a[i, m] = a[m, i] = s; }
                a[i, i] += 1 / (q.Sigma[i] * q.Sigma[i]);
                if (holdPlace && (i == 4 || i == 5)) a[i, i] += 1e6;
                for (int k = 0; k < r.Count; k++) g[i] -= j[i][k] * r[k];
                g[i] -= (i == 0 ? Camera.AngleDiff(p[0], q.Origin[0]) : p[i] - q.Origin[i]) / (q.Sigma[i] * q.Sigma[i]);
            }
            bool better = false;
            for (int attempt = 0; attempt < 8 && !better; attempt++)
            {
                var d = SolveSymmetric(a, g, damp);
                var pn = new double[N];
                for (int i = 0; i < N; i++) pn[i] = p[i] + d[i];
                double cn = q.Cost(pn, r2);
                if (cn < cost)
                {
                    better = cost - cn > 1e-5 * cost;
                    p = pn; cost = cn; damp = Math.Max(1e-7, damp * 0.3);
                    if (!better) { attempt = 8; }
                }
                else damp *= 4;
            }
            if (!better) break;
        }
        var unit = new double[N]; unit[0] = 1;
        return (cost, p, Math.Sqrt(Math.Max(0, SolveSymmetric(a, unit, 0)[0])));
    }

    /// <summary>Solves (A + damp * diagonal of A) x = b by elimination with a changing pivot.</summary>
    internal static double[] SolveSymmetric(double[,] a, double[] b, double damp)
    {
        int n = b.Length;
        var m = new double[n, n + 1];
        for (int i = 0; i < n; i++) { for (int j = 0; j < n; j++) m[i, j] = a[i, j] * (i == j ? 1 + damp : 1); m[i, n] = b[i]; }
        for (int c = 0; c < n; c++)
        {
            int best = c;
            for (int i = c + 1; i < n; i++) if (Math.Abs(m[i, c]) > Math.Abs(m[best, c])) best = i;
            if (Math.Abs(m[best, c]) < 1e-14) return new double[n];
            if (best != c) for (int j = 0; j <= n; j++) (m[c, j], m[best, j]) = (m[best, j], m[c, j]);
            for (int i = 0; i < n; i++)
            {
                if (i == c) continue;
                double f = m[i, c] / m[c, c];
                for (int j = c; j <= n; j++) m[i, j] -= f * m[c, j];
            }
        }
        var x = new double[n];
        for (int i = 0; i < n; i++) x[i] = m[i, n] / m[i, i];
        return x;
    }
}
