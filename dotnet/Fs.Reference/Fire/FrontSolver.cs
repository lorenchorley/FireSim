namespace Fs.Reference.Fire;

public sealed record FrontOptions
{
    /// <summary>Cells on each side of the front that are calculated.</summary>
    public int Band { get; init; } = 12;

    /// <summary>The distance function is made again when the front may have moved this many cells.</summary>
    public double RebuildAfter { get; init; } = 2;

    /// <summary>Largest measured error of one step near the front, as a part of a cell.</summary>
    public double StepTolerance { get; init; } = 1e-4;

    /// <summary>Limit of dt·(ax + ay)/h; the scheme allows 2.</summary>
    public double Courant { get; init; } = 1.5;

    /// <summary>
    /// The arrival is also recorded at the centres of blocks of this many cells (1 or an even number). For an even number these centres are corners between cells: the function is read there with the cubic
    /// through 16 cells. So lattices of different cells are compared at the same places, without reading between arrival times, which have a kink at the first burning area.
    /// </summary>
    public int Block { get; init; } = 1;

    public int MaxThreads { get; init; } = Environment.ProcessorCount;
}

/// <summary>
/// The fire front as the zero line of a function phi (burnt where phi is not above 0), DESIGN.md section 3: 5th order WENO derivatives (Jiang and Peng 2000),
/// local Lax-Friedrichs flux (Osher and Shu 1991), SSPRK(4,3) in time with the embedded pair of Conde, Fekete and Shadid 2018. Only a band along the front is calculated.
/// The rebuilding of the distance is in FrontSolver.Rebuild.cs. Work on cells is independent, so the result does not depend on the number of threads.
/// </summary>
public sealed partial class FrontSolver
{
    /// <summary>Cells around the lattice, filled by straight lines from inside.</summary>
    const int Rim = 3;
    const int Shell = 3;

    public readonly int Nx, Ny;
    public readonly double Cell, X0, Y0;
    public readonly FrontOptions Options;
    readonly int stride, rows;
    readonly double far;
    readonly double[] phi, stage, arrival, blocks, rate;
    readonly ParallelOptions par;

    int[] band = [];
    int count;
    double[] l1 = [], l2 = [], l3 = [], l4 = [];
    Speed[] speeds = [];
    bool speedsKnown;
    double moved;

    public double Time { get; private set; }
    public double Dt { get; private set; }
    public int Steps { get; private set; }
    public int Rejected { get; private set; }
    public int Rebuilds { get; private set; }

    /// <summary>The front came within the band of the edge of the lattice: from then on the result near the edge is not reliable.</summary>
    public bool ReachedEdge { get; private set; }

    /// <param name="x0">west edge, <paramref name="y0"/> = south edge; cell centres are half a cell inside</param>
    public FrontSolver(int nx, int ny, double cell, double x0 = 0, double y0 = 0, FrontOptions? options = null)
    {
        Nx = nx; Ny = ny; Cell = cell; X0 = x0; Y0 = y0; Options = options ?? new FrontOptions();
        stride = nx + 2 * Rim; rows = ny + 2 * Rim; far = (Options.Band + Shell + 1) * cell;
        phi = new double[stride * rows]; stage = new double[phi.Length]; arrival = new double[nx * ny];
        Array.Fill(phi, far); Array.Fill(stage, far); Array.Fill(arrival, double.PositiveInfinity);
        int b = Options.Block;
        if (b < 1 || b > 1 && (b % 2 != 0 || nx % b != 0 || ny % b != 0)) throw new ArgumentException("the block must be 1 or an even part of the lattice");
        blocks = b == 1 ? arrival : new double[nx / b * (ny / b)]; rate = b == 1 ? [] : new double[phi.Length];
        Array.Fill(blocks, double.PositiveInfinity);
        par = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Options.MaxThreads) };
    }

    /// <summary>Time the front reached the centre of a block; infinity where it has not.</summary>
    public double BlockArrival(int i, int j) => blocks[j * (Nx / Options.Block) + i];

    /// <summary>Value at the corner south-west of the cell o, from the cubic through the 16 cells around it.</summary>
    double Corner(double[] f, int o)
    {
        double s = 0;
        for (int q = -2; q < 2; q++)
        {
            int r = o + q * stride;
            s += (q is -1 or 0 ? 9 : -1) * (9 * (f[r - 1] + f[r]) - f[r - 2] - f[r + 1]);
        }
        return s / 256;
    }

    /// <summary>Block centres that the front crosses in this step: the parabola in time through both values and the slope at the start.</summary>
    void AcceptBlocks(double dt)
    {
        int b = Options.Block, nx = Nx / b;
        for (int n = 0; n < count; n++) rate[band[n]] = l1[n];
        Over(count, (from, to) =>
        {
            for (int n = from; n < to; n++)
            {
                int o = band[n], j = o / stride - Rim, i = o % stride - Rim;
                if (i < 0 || j < 0 || i >= Nx || j >= Ny || i % b != b / 2 || j % b != b / 2) continue;
                double p0 = Corner(phi, o), p1 = Corner(stage, o);
                if (!(p0 > 0 && p1 <= 0) || !double.IsPositiveInfinity(blocks[j / b * nx + i / b])) continue;
                double m0 = dt * Corner(rate, o), lo = 0, hi = 1;
                for (int it = 0; it < 50; it++) { double s = 0.5 * (lo + hi); if (p0 + s * (m0 + s * (p1 - p0 - m0)) > 0) lo = s; else hi = s; }
                blocks[j / b * nx + i / b] = Time + hi * dt;
            }
        });
    }

    /// <summary>
    /// Give a time to block centres that burnt without one: files written before rebuilds recorded their crossings have such places. The time is the cubic through the arrival at the
    /// 16 cells around. Returns how many got one, and the largest and the mean error of the same formula at the centres that do have a time.
    /// </summary>
    public (int Filled, double Largest, double Mean) FillMissedBlocks()
    {
        int b = Options.Block, nx = Nx / b, filled = 0, known = 0; double largest = 0, sum = 0;
        if (b == 1) return (0, 0, 0);
        for (int j = b / 2; j < Ny - 1; j += b)
            for (int i = b / 2; i < Nx - 1; i += b)
            {
                int k = j / b * nx + i / b; double t = 0; bool all = i > 1 && j > 1;
                for (int q = -2; q < 2 && all; q++)
                    for (int p = -2; p < 2; p++)
                    {
                        double a = arrival[(j + q) * Nx + i + p]; if (!(a > 0 && double.IsFinite(a))) { all = false; break; }
                        t += (q is -1 or 0 ? 9 : -1) * (p is -1 or 0 ? 9 : -1) * a / 256;
                    }
                if (!all) continue;
                if (double.IsPositiveInfinity(blocks[k])) { blocks[k] = t; filled++; }
                else { double e = Math.Abs(blocks[k] - t); largest = Math.Max(largest, e); sum += e; known++; }
            }
        return (filled, largest, known > 0 ? sum / known : 0);
    }

    int At(int i, int j) => (j + Rim) * stride + i + Rim;
    public double X(int i) => X0 + (i + 0.5) * Cell;
    public double Y(int j) => Y0 + (j + 0.5) * Cell;

    /// <summary>Time the front reached the centre of a cell; infinity where it has not.</summary>
    public double Arrival(int i, int j) => arrival[j * Nx + i];
    public double Phi(int i, int j) => phi[At(i, j)];

    /// <summary>
    /// Light a shape: a function that is negative inside, 0 on its edge and grows about as the distance near it. Burnt ground stays burnt.
    /// Cells inside get the present time as their arrival.
    /// </summary>
    public void Ignite(Func<double, double, double> shape)
    {
        for (int j = -Rim; j < Ny + Rim; j++)
            for (int i = -Rim; i < Nx + Rim; i++)
            {
                int o = At(i, j);
                phi[o] = Math.Min(phi[o], shape(X(i), Y(j)));
                if (phi[o] <= 0 && i >= 0 && j >= 0 && i < Nx && j < Ny) arrival[j * Nx + i] = Math.Min(arrival[j * Nx + i], Time);
            }
        int b = Options.Block;
        for (int j = b / 2; j < Ny && b > 1; j += b)
            for (int i = b / 2; i < Nx; i += b)
                if (shape(X0 + i * Cell, Y0 + j * Cell) <= 0) blocks[j / b * (Nx / b) + i / b] = Math.Min(blocks[j / b * (Nx / b) + i / b], Time);
        Rebuild();
        Dt = 0;
    }

    // ---- derivatives ----

    static double Weno(double v1, double v2, double v3, double v4, double v5)
    {
        double a = v1 - 2 * v2 + v3, b = v1 - 4 * v2 + 3 * v3, s1 = 13.0 / 12 * a * a + 0.25 * b * b;
        a = v2 - 2 * v3 + v4; b = v2 - v4; double s2 = 13.0 / 12 * a * a + 0.25 * b * b;
        a = v3 - 2 * v4 + v5; b = 3 * v3 - 4 * v4 + v5; double s3 = 13.0 / 12 * a * a + 0.25 * b * b;
        double e = 1e-6 * Math.Max(v1 * v1, Math.Max(v2 * v2, Math.Max(v3 * v3, Math.Max(v4 * v4, v5 * v5)))) + 1e-99;
        double w1 = 0.1 / ((s1 + e) * (s1 + e)), w2 = 0.6 / ((s2 + e) * (s2 + e)), w3 = 0.3 / ((s3 + e) * (s3 + e));
        return (w1 * (2 * v1 - 7 * v2 + 11 * v3) + w2 * (-v2 + 5 * v3 + 2 * v4) + w3 * (2 * v3 + 5 * v4 - v5)) / (6 * (w1 + w2 + w3));
    }

    /// <summary>phi_t = -S(x, t, grad phi) at one cell.</summary>
    double Rate(double[] f, int o, in Speed s)
    {
        double inv = 1 / Cell;
        double ax = Math.Abs(s.Cx) + Math.Sqrt(s.Mxx), ay = Math.Abs(s.Cy) + Math.Sqrt(s.Myy);
        if (ax == 0 && ay == 0) return 0;
        double d0 = (f[o - 2] - f[o - 3]) * inv, d1 = (f[o - 1] - f[o - 2]) * inv, d2 = (f[o] - f[o - 1]) * inv, d3 = (f[o + 1] - f[o]) * inv, d4 = (f[o + 2] - f[o + 1]) * inv, d5 = (f[o + 3] - f[o + 2]) * inv;
        double xm = Weno(d0, d1, d2, d3, d4), xp = Weno(d5, d4, d3, d2, d1);
        int t = stride;
        d0 = (f[o - 2 * t] - f[o - 3 * t]) * inv; d1 = (f[o - t] - f[o - 2 * t]) * inv; d2 = (f[o] - f[o - t]) * inv; d3 = (f[o + t] - f[o]) * inv; d4 = (f[o + 2 * t] - f[o + t]) * inv; d5 = (f[o + 3 * t] - f[o + 2 * t]) * inv;
        double ym = Weno(d0, d1, d2, d3, d4), yp = Weno(d5, d4, d3, d2, d1);
        return -s.Along(0.5 * (xm + xp), 0.5 * (ym + yp)) + 0.5 * ax * (xp - xm) + 0.5 * ay * (yp - ym);
    }

    void Over(int n, Action<int, int> body)
    {
        int parts = Math.Min(4 * par.MaxDegreeOfParallelism, n / 256);
        if (par.MaxDegreeOfParallelism == 1 || parts <= 1) { body(0, n); return; }
        Parallel.For(0, parts, par, p => body((int)((long)n * p / parts), (int)((long)n * (p + 1) / parts)));
    }

    Speed Ask(ISpeedField field, int o, double time)
    {
        int j = o / stride - Rim, i = o % stride - Rim;
        // the rim takes the speeds of the cell next to it
        double gx = phi[o + 1] - phi[o - 1], gy = phi[o + stride] - phi[o - stride], g = Math.Sqrt(gx * gx + gy * gy);
        if (g > 0) { gx /= g; gy /= g; }
        return field.At(X(Math.Clamp(i, 0, Nx - 1)), Y(Math.Clamp(j, 0, Ny - 1)), time, gx, gy);
    }

    void Speeds(ISpeedField field, double time)
    {
        if (speedsKnown && field.Steady) return;
        Over(count, (a, b) => { for (int n = a; n < b; n++) speeds[n] = Ask(field, band[n], time); });
        speedsKnown = true;
    }

    void Rates(double[] f, double[] to) => Over(count, (a, b) => { for (int n = a; n < b; n++) to[n] = Rate(f, band[n], speeds[n]); });

    /// <summary>The rim continues the lattice by straight lines.</summary>
    void Edges(double[] f)
    {
        for (int j = Rim; j < rows - Rim; j++)
            for (int m = 1; m <= Rim; m++)
            {
                int w = j * stride + Rim, e = w + Nx - 1;
                f[w - m] = f[w] + m * (f[w] - f[w + 1]); f[e + m] = f[e] + m * (f[e] - f[e - 1]);
            }
        for (int m = 1; m <= Rim; m++)
            for (int i = 0; i < stride; i++)
            {
                int s = Rim * stride + i, n = s + (Ny - 1) * stride;
                f[s - m * stride] = f[s] + m * (f[s] - f[s + stride]); f[n + m * stride] = f[n] + m * (f[n] - f[n - stride]);
            }
    }

    // ---- the step ----

    /// <summary>Advance to a time. A jump of the speeds in time must be such an end, not lie inside.</summary>
    public void AdvanceTo(double end, ISpeedField field, CancellationToken stop = default)
    {
        speedsKnown = false;
        while (Time < end - 1e-9 * Math.Max(1, Math.Abs(end)) && count > 0)
        {
            stop.ThrowIfCancellationRequested();
            if (moved >= Options.RebuildAfter * Cell) Rebuild();
            Speeds(field, Time);
            double most = 0, head = 0;
            for (int n = 0; n < count; n++)
            {
                var s = speeds[n];
                most = Math.Max(most, Math.Abs(s.Cx) + Math.Sqrt(s.Mxx) + Math.Abs(s.Cy) + Math.Sqrt(s.Myy));
                head = Math.Max(head, Math.Sqrt(s.Cx * s.Cx + s.Cy * s.Cy) + Math.Sqrt(0.5 * (s.Mxx + s.Myy) + Math.Sqrt(0.25 * (s.Mxx - s.Myy) * (s.Mxx - s.Myy) + s.Mxy * s.Mxy)));
            }
            double limit = most > 0 ? Options.Courant * Cell / most : double.PositiveInfinity, left = end - Time;
            double want = Math.Min(Dt > 0 ? Dt : 0.25 * limit, limit);
            double dt = left <= want ? left : left < 2 * want ? 0.5 * left : want;
            if (double.IsInfinity(dt)) { Time = end; return; }
            double error = Try(field, dt), tolerance = Options.StepTolerance * Cell;
            double factor = error > 0 ? Math.Clamp(0.9 * Math.Pow(tolerance / error, 1.0 / 3), 0.3, 2) : 2;
            // where two fronts meet the error does not shrink with the step: a tenth of the limit is always accepted
            if (error > tolerance && dt > 0.1 * limit) { Rejected++; Dt = Math.Max(dt * factor, 0.1 * limit); speedsKnown &= field.Steady; continue; }
            Accept(field, dt);
            Dt = Math.Max(dt * factor, 0.1 * limit);
            moved += head * dt;
        }
    }

    /// <summary>One SSPRK(4,3) step from phi; the result is left in stage. Returns the largest error of the embedded pair near the front (m).</summary>
    double Try(ISpeedField field, double dt)
    {
        Rates(phi, l1);
        Combine(n => phi[band[n]] + 0.5 * dt * l1[n]);
        Speeds(field, Time + 0.5 * dt); Rates(stage, l2);
        Combine(n => stage[band[n]] + 0.5 * dt * l2[n]);
        Speeds(field, Time + dt); Rates(stage, l3);
        Combine(n => 2.0 / 3 * phi[band[n]] + 1.0 / 3 * (stage[band[n]] + 0.5 * dt * l3[n]));
        Speeds(field, Time + 0.5 * dt); Rates(stage, l4);
        Combine(n => stage[band[n]] + 0.5 * dt * l4[n]);
        double error = 0, near = 2 * Cell;
        for (int n = 0; n < count; n++)
            if (Math.Abs(phi[band[n]]) < near) error = Math.Max(error, dt * Math.Abs(0.25 * l4[n] - (l1[n] + l2[n] + l3[n]) / 12));
        return error;
    }

    void Combine(Func<int, double> value)
    {
        Over(count, (a, b) => { for (int n = a; n < b; n++) stage[band[n]] = value(n); });
        Edges(stage);
    }

    void Accept(ISpeedField field, double dt)
    {
        if (Options.Block > 1) AcceptBlocks(dt);
        // arrival: cubic in time through the values and slopes at both ends of the step
        Over(count, (a, b) =>
        {
            for (int n = a; n < b; n++)
            {
                int o = band[n];
                double p0 = phi[o], p1 = stage[o];
                if (!(p0 > 0 && p1 <= 0)) continue;
                int j = o / stride - Rim, i = o % stride - Rim;
                if (i < 0 || j < 0 || i >= Nx || j >= Ny) continue;
                double m0 = dt * l1[n], m1 = dt * Rate(stage, o, Ask(field, o, Time + dt)), lo = 0, hi = 1;
                for (int it = 0; it < 50; it++)
                {
                    double s = 0.5 * (lo + hi), q = 1 - s;
                    double v = p0 * q * q * (1 + 2 * s) + p1 * s * s * (3 - 2 * s) + m0 * s * q * q - m1 * s * s * q;
                    if (v > 0) lo = s; else hi = s;
                }
                arrival[j * Nx + i] = Time + hi * dt;
            }
        });
        Over(count, (a, b) => { for (int n = a; n < b; n++) phi[band[n]] = stage[band[n]]; });
        Edges(phi);
        Time += dt; Steps++;
    }

    /// <summary>Everything that the rest of the run depends on.</summary>
    public void Save(BinaryWriter to)
    {
        to.Write(Nx); to.Write(Ny); to.Write(Cell); to.Write(Time); to.Write(Dt); to.Write(moved); to.Write(Steps); to.Write(Rejected); to.Write(Rebuilds); to.Write(ReachedEdge);
        Binary.Write(to, phi); Binary.Write(to, arrival); Binary.Write(to, blocks); to.Write(count);
        for (int n = 0; n < count; n++) to.Write(band[n]);
    }

    public void Load(BinaryReader from)
    {
        if (from.ReadInt32() != Nx || from.ReadInt32() != Ny || from.ReadDouble() != Cell) throw new InvalidDataException("the restart file has another fire lattice");
        Time = from.ReadDouble(); Dt = from.ReadDouble(); moved = from.ReadDouble(); Steps = from.ReadInt32(); Rejected = from.ReadInt32(); Rebuilds = from.ReadInt32(); ReachedEdge = from.ReadBoolean();
        Binary.Read(from, phi); Binary.Read(from, arrival); Binary.Read(from, blocks); Array.Copy(phi, stage, phi.Length);
        count = from.ReadInt32(); band = new int[count]; speeds = new Speed[count];
        l1 = new double[count]; l2 = new double[count]; l3 = new double[count]; l4 = new double[count];
        for (int n = 0; n < count; n++) band[n] = from.ReadInt32();
        speedsKnown = false;
    }

    /// <summary>Burnt area (m²): each square between four centres is cut along straight lines between the points where phi is 0 on its sides.</summary>
    public double Area()
    {
        double total = 0;
        var px = new double[8]; var py = new double[8];
        for (int j = 0; j < Ny - 1; j++)
        {
            double row = 0;
            for (int i = 0; i < Nx - 1; i++)
            {
                int o = At(i, j);
                double a = phi[o], b = phi[o + 1], c = phi[o + 1 + stride], d = phi[o + stride];
                bool ia = a <= 0, ib = b <= 0, ic = c <= 0, id = d <= 0;
                if (ia && ib && ic && id) { row += 1; continue; }
                if (!(ia || ib || ic || id)) continue;
                int n = 0;
                void Point(double x, double y) { px[n] = x; py[n++] = y; }
                if (ia) Point(0, 0);
                if (ia != ib) Point(Cross(phi[o - 1], a, b, phi[o + 2]), 0);
                if (ib) Point(1, 0);
                if (ib != ic) Point(1, Cross(phi[o + 1 - stride], b, c, phi[o + 1 + 2 * stride]));
                if (ic) Point(1, 1);
                if (ic != id) Point(Cross(phi[o - 1 + stride], d, c, phi[o + 2 + stride]), 1);
                if (id) Point(0, 1);
                if (id != ia) Point(0, Cross(phi[o - stride], a, d, phi[o + 2 * stride]));
                double s = 0;
                for (int m = 0; m < n; m++) { int q = (m + 1) % n; s += px[m] * py[q] - px[q] * py[m]; }
                row += 0.5 * s;
            }
            total += row;
        }
        return total * Cell * Cell;
    }

    /// <summary>Place between b (0) and c (1) where the cubic through a, b, c, d is 0.</summary>
    static double Cross(double a, double b, double c, double d)
    {
        double lo = 0, hi = 1; bool inside = b <= 0;
        for (int it = 0; it < 40; it++)
        {
            double s = 0.5 * (lo + hi);
            double v = -s * (s - 1) * (s - 2) / 6 * a + (s + 1) * (s - 1) * (s - 2) / 2 * b - (s + 1) * s * (s - 2) / 2 * c + (s + 1) * s * (s - 1) / 6 * d;
            if (v <= 0 == inside) lo = s; else hi = s;
        }
        return 0.5 * (lo + hi);
    }
}
