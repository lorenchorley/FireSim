namespace Fs.Reference.Air;

/// <summary>Values for the strip along the four sides of a box at one time: J·rho times u, v, w, and the departures of mass and heat, for each strip column.</summary>
public sealed class EdgeValues(int columns, int faces)
{
    public double Time;
    public readonly double[][] Fields = [new double[columns * faces], new double[columns * faces], new double[columns * faces], new double[columns * faces], new double[columns * faces]];
}

/// <summary>
/// Open sides (DESIGN.md 2.7): the three outermost cells follow given values, linear in time, also inside the small steps; the next eight are drawn to them
/// (Davies 1976). The given values are a steady background or a coarser box around this one (DESIGN.md 2.9), whose cells are twice as big and whose levels are the same.
/// </summary>
public sealed partial class AirSolver
{
    const int Zone = 3, Relax = 8;

    /// <summary>First cell, counted from the side, that is calculated without help from the strip.</summary>
    public const int Strip = Zone + Relax;

    EdgeValues? edgeA, edgeB;
    int[] stripI = [], stripJ = [], stripRow = [];
    double[] pull = [];
    double stepStart;

    public bool Open => edgeA != null;

    void MakeStrip()
    {
        var g = G; var a = new List<int>(); var b = new List<int>(); var c = new List<double>();
        stripRow = new int[g.Ny + 1];
        for (int j = 0; j < g.Ny; j++)
        {
            stripRow[j] = a.Count;
            for (int i = 0; i < g.Nx; i++)
            {
                int d = Math.Min(Math.Min(i, g.Nx - 1 - i), twoD ? int.MaxValue : Math.Min(j, g.Ny - 1 - j));
                if (d >= Strip) continue;
                double s = d < Zone ? 0 : (double)(Strip - d) / Relax;
                a.Add(i); b.Add(j); c.Add(0.05 * SoundSpeed / g.Dx * s * s);
            }
        }
        stripRow[g.Ny] = a.Count;
        stripI = [.. a]; stripJ = [.. b]; pull = [.. c];
    }

    static readonly double SoundSpeed = Math.Sqrt(Physics.Gamma * Physics.Rd * 300);

    /// <summary>Open the sides and hold them at the present state for ever.</summary>
    public void HoldSides()
    {
        if (stripRow.Length == 0) MakeStrip();
        var now = ReadStrip();
        SetSides(now, now);
    }

    /// <summary>Open the sides: the strip goes from one state to the other between their times.</summary>
    public void SetSides(EdgeValues from, EdgeValues to)
    {
        if (stripRow.Length == 0) MakeStrip();
        bool first = !Open;
        edgeA = from; edgeB = to;
        if (first) Diagnose();
    }

    EdgeValues ReadStrip()
    {
        var e = new EdgeValues(stripI.Length, G.Nz + 1) { Time = Time };
        double[][] now = [mu, mv, mw, md, mt];
        for (int f = 0; f < 5; f++)
            for (int c = 0; c < stripI.Length; c++)
                for (int k = 0; k <= G.Nz; k++) e.Fields[f][c * (G.Nz + 1) + k] = now[f][G.At(stripI[c], stripJ[c], k)];
        return e;
    }

    double EdgePart(double time) => edgeB!.Time > edgeA!.Time ? Math.Clamp((time - edgeA.Time) / (edgeB.Time - edgeA.Time), 0, 1) : 0;

    bool ZoneU(int i, int j) => i < Zone || i >= G.Nx - Zone + 1 || !twoD && (j < Zone || j >= G.Ny - Zone);
    bool ZoneV(int i, int j) => i < Zone || i >= G.Nx - Zone || !twoD && (j < Zone || j >= G.Ny - Zone + 1);
    bool ZoneCell(int i, int j) => i < Zone || i >= G.Nx - Zone || !twoD && (j < Zone || j >= G.Ny - Zone);

    /// <summary>Small steps: horizontal momentum of the outermost cells at a time.</summary>
    void HoldMomentum(double time)
    {
        if (edgeA == null) return;
        double f = EdgePart(time); int nk = G.Nz + 1;
        Rows((j0, j1) =>
        {
            for (int c = stripRow[j0]; c < stripRow[j1]; c++)
            {
                int i = stripI[c], j = stripJ[c]; bool a = ZoneU(i, j), b = ZoneV(i, j);
                for (int k = 0; k < G.Nz; k++)
                {
                    int o = G.At(i, j, k), q = c * nk + k;
                    if (a) u2[o] = (1 - f) * edgeA.Fields[0][q] + f * edgeB!.Fields[0][q] - mu[o];
                    if (b) v2[o] = (1 - f) * edgeA.Fields[1][q] + f * edgeB!.Fields[1][q] - mv[o];
                }
            }
        });
    }

    /// <summary>Small steps: w, mass and heat of the outermost cells of one row at a time.</summary>
    void HoldCells(int j, double time)
    {
        if (edgeA == null) return;
        double f = EdgePart(time); int nk = G.Nz + 1;
        for (int c = stripRow[j]; c < stripRow[j + 1]; c++)
        {
            int i = stripI[c];
            if (!ZoneCell(i, j)) continue;
            for (int k = 0; k < G.Nz; k++)
            {
                int o = G.At(i, j, k), q = c * nk + k;
                w2[o] = (1 - f) * edgeA.Fields[2][q] + f * edgeB!.Fields[2][q] - mw[o];
                d2[o] = (1 - f) * edgeA.Fields[3][q] + f * edgeB.Fields[3][q] - md[o];
                t2[o] = (1 - f) * edgeA.Fields[4][q] + f * edgeB.Fields[4][q] - mt[o];
                p2[o] = cc[o] * t2[o]; e2[o] = 0;
            }
        }
    }

    /// <summary>Slow tendencies: the inner cells of the strip are drawn to the given values.</summary>
    void Pull(double time)
    {
        if (edgeA == null) return;
        double f = EdgePart(time); int nk = G.Nz + 1;
        double[][] now = [mu, mv, mw, md, mt], to = [ru, rv, rw, rd, rt];
        Rows((j0, j1) =>
        {
            for (int c = stripRow[j0]; c < stripRow[j1]; c++)
            {
                if (pull[c] == 0) continue;
                for (int n = 0; n < 5; n++)
                    for (int k = n == 2 ? 1 : 0; k < G.Nz; k++)
                    {
                        int o = G.At(stripI[c], stripJ[c], k), q = c * nk + k;
                        to[n][o] += pull[c] * ((1 - f) * edgeA.Fields[n][q] + f * edgeB!.Fields[n][q] - now[n][o]);
                    }
            }
        });
    }

    // ---- a box inside another ----

    /// <summary>
    /// Value of the outer box at a place inside it, for field f of (u, v, w, mass, heat) at level k; (x, y) in cells of the outer box from its corner.
    /// Straight lines between four points; what is interpolated is the value for each true volume, so different ground does not matter to first order.
    /// </summary>
    double Between(int f, double x, double y, int k)
    {
        var g = G; double[] a = f switch { 0 => mu, 1 => mv, 2 => mw, 3 => md, _ => mt };
        double sx = f == 0 ? x : x - 0.5, sy = twoD ? 0 : f == 1 ? y : y - 0.5;
        int i = (int)Math.Floor(sx), j = (int)Math.Floor(sy); double p = sx - i, q = sy - j;
        double At(int ii, int jj)
        {
            double db1 = f == 2 ? g.DBW[k] : g.DB[k], h = g.H[g.Map(ii, jj)];
            if (f == 0) h = 0.5 * (h + g.H[g.Map(ii - 1, jj)]);
            if (f == 1) h = 0.5 * (h + g.H[g.Map(ii, jj - 1)]);
            return a[g.At(ii, jj, k)] / (1 + h * db1);
        }
        double r = (1 - p) * At(i, j) + p * At(i + 1, j);
        return twoD ? r : (1 - q) * r + q * ((1 - p) * At(i, j + 1) + p * At(i + 1, j + 1));
    }

    double VolumeAt(int f, int i, int j, int k)
    {
        var g = G; double h = g.H[g.Map(i, j)];
        if (f == 0) h = 0.5 * (h + g.H[g.Map(i - 1, j)]);
        if (f == 1) h = 0.5 * (h + g.H[g.Map(i, j - 1)]);
        return 1 + h * (f == 2 ? g.DBW[k] : g.DB[k]);
    }

    /// <summary>The strip of this box as the outer box has it now. (i0, j0) = the cell of the outer box at this box's corner.</summary>
    public EdgeValues StripFrom(AirSolver outer, int i0, int j0)
    {
        if (stripRow.Length == 0) MakeStrip();
        var e = new EdgeValues(stripI.Length, G.Nz + 1) { Time = outer.Time };
        double r = G.Dx / outer.G.Dx;
        Parallel.For(0, stripI.Length, par, c =>
        {
            for (int f = 0; f < 5; f++) for (int k = f == 2 ? 1 : 0; k < G.Nz; k++) e.Fields[f][c * (G.Nz + 1) + k] = Inside(outer, f, i0, j0, r, stripI[c], stripJ[c], k);
        });
        return e;
    }

    double Inside(AirSolver outer, int f, int i0, int j0, double r, int i, int j, int k) =>
        VolumeAt(f, i, j, k) * outer.Between(f, i0 + r * (f == 0 ? i : i + 0.5), twoD ? 0.5 : j0 + r * (f == 1 ? j : j + 0.5), k);

    /// <summary>Start this box from the outer box.</summary>
    public void StartFrom(AirSolver outer, int i0, int j0)
    {
        double[][] now = [mu, mv, mw, md, mt]; double r = G.Dx / outer.G.Dx;
        Rows((a, b) =>
        {
            for (int j = a; j < b; j++) for (int f = 0; f < 5; f++) for (int k = f == 2 ? 1 : 0; k < G.Nz; k++) for (int i = 0; i < G.Nx; i++)
                now[f][G.At(i, j, k)] = Inside(outer, f, i0, j0, r, i, j, k);
        });
        Time = outer.Time; Steps = 0;
        foreach (var a in now) Halo(a);
        Diagnose();
        var e = StripFrom(outer, i0, j0); SetSides(e, e);
    }

    /// <summary>Give the means over this box's cells back to the outer box, away from the strip. Cells are half as big as the outer ones.</summary>
    public void GiveBack(AirSolver outer, int i0, int j0)
    {
        const int margin = Strip / 2 + 1;
        var g = G; var og = outer.G; int rows = twoD ? 1 : g.Ny / 2 - 2 * margin, along = twoD ? 1 : 2;
        double[][] from = [mu, mv, mw, md, mt], to = [outer.mu, outer.mv, outer.mw, outer.md, outer.mt];
        Parallel.For(0, rows, par, n =>
        {
            int jj = twoD ? 0 : margin + n;
            for (int f = 0; f < 5; f++)
                for (int k = f == 2 ? 1 : 0; k < g.Nz; k++)
                    for (int ii = margin; ii < g.Nx / 2 - margin; ii++)
                    {
                        double s = 0; int count = 0;
                        for (int q = 0; q < (f == 1 ? 1 : along); q++) for (int p = 0; p < (f == 0 ? 1 : 2); p++) { int i = 2 * ii + p, j = along * jj + q; s += from[f][g.At(i, j, k)] / VolumeAt(f, i, j, k); count++; }
                        to[f][og.At(i0 + ii, j0 + jj, k)] = s / count * outer.VolumeAt(f, i0 + ii, j0 + jj, k);
                    }
        });
        foreach (var a in to) outer.Halo(a);
        outer.Diagnose();
    }
}
