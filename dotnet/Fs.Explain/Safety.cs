// src/explain/safety.ts: the safety overlays (spec §10.5): the dead-man zone sweep, the refuge rule and walking speeds.
using System.Diagnostics;
using Fs.Solver.Fire.Models;

namespace Fs.Explain;

public sealed class RefugeCheck
{
    /// <summary>Required clear distance (m) = 4 × FH.</summary>
    public required double RequiredM { get; set; }
    /// <summary>True when the IRPG "may more than double" condition applies (approach slope &gt; 11° or U10 &gt; 16 km/h).</summary>
    public required bool Doubled { get; set; }
    public required bool Ok { get; set; }
    public required string Note { get; set; }
}

/// <summary>The wind change a sweep is made for.</summary>
public readonly record struct DmzChange(double Time, double ToDir, double PostSpeed);

/// <summary>Head / back / flank speeds (m/s) and the head azimuth at a fire cell under a hypothetical wind.</summary>
public sealed class DmzSpeeds
{
    public double RH;
    public double RB;
    public double RF;
    /// <summary>Head azimuth (deg, towards).</summary>
    public double E;
}

public delegate void DmzRosFn(int k, double u10Ms, double windToDeg, DmzSpeeds @out);

public sealed class DmzResult
{
    /// <summary>Fire-grid raster 0–1 (1 at the perimeter, → 0 at 5 min, 0 outside), for SimSnapshot.layers.dmz.</summary>
    public required float[] Layer { get; set; }
    public required int Cells { get; set; }
    public required double AreaHa { get; set; }
    public required double X { get; set; }
    public required double Y { get; set; }
    /// <summary>Wall-clock ms of the sweep.</summary>
    public required double Ms { get; set; }
}

public static class Safety
{
    /// <summary>Tobler (1993) hiking speed (km/h) on a slope θ (deg, + uphill): v = 6·exp(−3.5·|tan θ + 0.05|) [V].</summary>
    public static double ToblerKmh(double slopeDeg) =>
        Params.Safety.ToblerBase * FsMath.Exp(-Params.Safety.ToblerK * Math.Abs(FsMath.Tan(slopeDeg / Units.Rad) + Params.Safety.ToblerOffset));

    /// <summary>Firefighter walking speed (km/h): Tobler × 0.6 off-track × 0.8 load (doc 10 §9.3).</summary>
    public static double WalkingSpeedKmh(double slopeDeg, bool offTrack = true, bool loaded = true) =>
        ToblerKmh(slopeDeg) * (offTrack ? Params.Safety.OffTrack : 1) * (loaded ? Params.Safety.Load : 1);

    /// <summary>Refuge rule display (spec §10.5): clear distance ≥ 4 × FH [V LACES], doubling note per IRPG 2025 p. 5.</summary>
    public static RefugeCheck RefugeCheck(double clearM, double flameHeightM, double approachSlopeDeg, double u10Kmh)
    {
        double req = Params.Safety.RefugeMultiple * Math.Max(0, flameHeightM);
        bool doubled = approachSlopeDeg > Params.Safety.DoublingSlopeDeg || u10Kmh > Params.Safety.DoublingWindKmh;
        bool ok = clearM >= req * (doubled ? 2 : 1);
        string basis = $"A refuge needs clear ground of at least 4 × the flame height: about {Js.Str(FsConv.Round(req))} m here.";
        string dbl = doubled ? " On this slope or in this wind it may need more than double that." : "";
        string verdict = ok ? " This clearing is larger than that, so it is less exposed." : " This clearing is too small.";
        return new RefugeCheck { RequiredM = req, Doubled = doubled, Ok = ok, Note = basis + dbl + verdict };
    }
}

/// <summary>Binary min-heap of (key, node) with lazy deletion.</summary>
sealed class MinHeap
{
    double[] keys;
    int[] vals;
    public int Size;
    /// <summary>The key of the node of the last <see cref="Pop"/>.</summary>
    public double LastKey;

    public MinHeap(int cap)
    {
        keys = new double[cap];
        vals = new int[cap];
    }

    public void Push(double key, int val)
    {
        if (Size == keys.Length)
        {
            Array.Resize(ref keys, Size * 2);
            Array.Resize(ref vals, Size * 2);
        }
        int i = Size++;
        while (i > 0)
        {
            int p = (i - 1) >> 1;
            if (keys[p] <= key) break;
            keys[i] = keys[p];
            vals[i] = vals[p];
            i = p;
        }
        keys[i] = key;
        vals[i] = val;
    }

    public int Pop()
    {
        int top = vals[0];
        LastKey = keys[0];
        int n = --Size;
        if (n > 0)
        {
            double key = keys[n];
            int val = vals[n];
            int i = 0;
            for (; ; )
            {
                int c = 2 * i + 1;
                if (c >= n) break;
                if (c + 1 < n && keys[c + 1] < keys[c]) c++;
                if (keys[c] >= key) break;
                keys[i] = keys[c];
                vals[i] = vals[c];
                i = c;
            }
            keys[i] = key;
            vals[i] = val;
        }
        return top;
    }
}

/// <summary>
/// The dead-man zone (DMZ): a Dijkstra sweep on a 60 m grid from the current perimeter with the §7.4 three-speed convex
/// ellipse under the post-change wind. The built-in speeds are a McArthur Mk5 estimate without fire–atmosphere feedback,
/// so the zone is a lower bound.
/// </summary>
public sealed class DmzComputer
{
    public readonly GridSpec Grid;
    public readonly int F;
    public readonly int Cnx;
    public readonly int Cny;
    public readonly float[] Layer;
    public readonly Terrain Terrain;
    public readonly FuelMap Fuel;
    readonly double[] time;
    readonly int[] rep;
    readonly float[] aC;
    readonly float[] cC;
    readonly float[] bC;
    readonly float[] eX;
    readonly float[] eY;
    readonly int[] stamp;
    int run;
    readonly MinHeap heap;
    readonly DmzSpeeds sp = new();
    readonly EllipseCoeffs ell = Shape.CreateEllipseCoeffs();

    public DmzComputer(Terrain terrain, FuelMap fuel)
    {
        Terrain = terrain;
        Fuel = fuel;
        GridSpec g = Grid = terrain.Grid;
        F = FsConv.ToInt32(Math.Max(1, FsConv.Round(Params.Dmz.GridM / g.CellSize)));
        Cnx = (g.Nx + F - 1) / F;
        Cny = (g.Ny + F - 1) / F;
        int n = Cnx * Cny;
        Layer = new float[g.Nx * g.Ny];
        time = new double[n];
        rep = new int[n];
        aC = new float[n];
        cC = new float[n];
        bC = new float[n];
        eX = new float[n];
        eY = new float[n];
        stamp = new int[n];
        heap = new MinHeap(4096);
        for (int cj = 0; cj < Cny; cj++)
        {
            for (int ci = 0; ci < Cnx; ci++)
            {
                int i = Math.Min(g.Nx - 1, ci * F + (F >> 1));
                int j = Math.Min(g.Ny - 1, cj * F + (F >> 1));
                rep[cj * Cnx + ci] = j * g.Nx + i;
            }
        }
    }

    static double Sf(double theta) => theta >= 0 ? Math.Min(16, FsMath.Pow(2, theta / 10)) : Text.Kataburn(theta);

    /// <summary>Built-in Mk5-based head/back/flank speeds for the post-change weather.</summary>
    public DmzRosFn DefaultRos(SimStateView s, DmzChange change)
    {
        WeatherHour w = Forecast.WeatherAtMs(s.Series, change.Time) ?? s.Weather;
        double ffdi = Mcarthur.Ffdi(w.Temperature, w.RelativeHumidity, change.PostSpeed * 3.6, s.DroughtFactor);
        Terrain t = Terrain;
        FuelMap fuel = Fuel;
        return (k, u10, windTo, @out) =>
        {
            double load = (double)fuel.SurfaceLoad[k] + fuel.NearSurfaceLoad[k] + fuel.ElevatedLoad[k];
            double r = Mcarthur.Mk5(ffdi, Math.Max(load, 2)).RosMh / 3600;
            Shape.EllipseCoefficients(Shape.LengthToBreadth(Deps.FamilyAt(fuel, k), u10 * 3.6), ell);
            double e = windTo;
            double Th(double az) => FsMath.Atan(t.Dzdx[k] * FsMath.Sin(az / Units.Rad) + t.Dzdy[k] * FsMath.Cos(az / Units.Rad)) * Units.Rad;
            double te = Th(e);
            @out.E = e;
            @out.RH = r * Sf(te);
            @out.RB = Math.Min(@out.RH, ell.Cb * r * Sf(-te));
            @out.RF = ell.H * r * 0.5 * (Sf(Th(e + 90)) + Sf(Th(e - 90)));
        };
    }

    /// <summary>§7.4 support-function speed R(ψ) of node q along the unit step (ux, uy); 0 for non-fuel / unprepared nodes.</summary>
    double StepSpeed(int q, double ux, double uy)
    {
        double a = aC[q];
        if (!(a > 0)) return 0;
        double cp = ux * eX[q] + uy * eY[q];
        double bF = bC[q];
        return cC[q] * cp + Math.Sqrt(a * a * cp * cp + bF * bF * (1 - cp * cp));
    }

    /// <summary>
    /// Cells the fire could reach within 5 minutes after a wind change to ToDir at PostSpeed (m/s), from the current
    /// perimeter (spec §10.5). Writes <see cref="Layer"/> and returns summary numbers.
    /// </summary>
    public DmzResult Compute(SimStateView s, int[] front, int nFront, DmzChange change, DmzRosFn? ros = null)
    {
        long t0 = Stopwatch.GetTimestamp();
        GridSpec g = Grid;
        double limit = Params.Dmz.Minutes * 60;
        double windTo = Units.WrapDeg(change.ToDir + 180);
        DmzRosFn rosFn = ros ?? DefaultRos(s, change);
        byte[] bs = s.Fire.BurnState;
        int thisRun = ++run;
        Array.Clear(Layer);
        heap.Size = 0;
        int Node(int k)
        {
            int j = k / g.Nx;
            return j / F * Cnx + (k - j * g.Nx) / F;
        }
        bool Prep(int n)
        {
            if (stamp[n] == thisRun) return aC[n] >= 0;
            stamp[n] = thisRun;
            time[n] = double.PositiveInfinity;
            int k = rep[n];
            if (Deps.IsNonFuel(Fuel.Type[k]))
            {
                aC[n] = -1;
                return false;
            }
            rosFn(k, change.PostSpeed, windTo, sp);
            aC[n] = (float)((sp.RH + sp.RB) / 2);
            cC[n] = (float)((sp.RH - sp.RB) / 2);
            bC[n] = (float)sp.RF;
            eX[n] = (float)FsMath.Sin(sp.E / Units.Rad);
            eY[n] = (float)FsMath.Cos(sp.E / Units.Rad);
            return true;
        }
        for (int a = 0; a < nFront; a++)
        {
            int n = Node(front[a]);
            if (!Prep(n))
            {
                // A seed on non-fuel still spreads into its neighbours: give it the neighbours' speeds lazily.
                aC[n] = 0;
            }
            if (time[n] > 0)
            {
                time[n] = 0;
                heap.Push(0, n);
            }
        }
        double h = g.CellSize * F;
        while (heap.Size > 0)
        {
            int n = heap.Pop();
            double tn = heap.LastKey;
            if (tn > time[n] || tn > limit)
            {
                if (tn > limit) break;
                continue;
            }
            int ci = n % Cnx;
            int cj = n / Cnx;
            for (int dj = -1; dj <= 1; dj++)
            {
                for (int di = -1; di <= 1; di++)
                {
                    if (di == 0 && dj == 0) continue;
                    int ii = ci + di;
                    int jj = cj + dj;
                    if (ii < 0 || jj < 0 || ii >= Cnx || jj >= Cny) continue;
                    int m = jj * Cnx + ii;
                    if (!Prep(m)) continue;
                    double len = FsMath.Hypot(di, dj);
                    double ux = di / len;
                    double uy = dj / len;
                    // Convex offset-ellipse speed of §7.4 along the step (mean of both nodes' ellipses; a non-fuel seed
                    // contributes the neighbour's speed only). Used as the ray speed: ≥ the exact wavelet ray speed
                    // off-axis, so the zone errs on the large side.
                    double rn = StepSpeed(n, ux, uy);
                    double rm = StepSpeed(m, ux, uy);
                    double r = rn > 0 ? 0.5 * (rn + rm) : rm;
                    if (!(r > 1e-6)) continue;
                    double tm = tn + len * h / r;
                    if (tm < time[m] && tm <= limit)
                    {
                        time[m] = tm;
                        heap.Push(tm, m);
                    }
                }
            }
        }
        // Rasterise onto the fire grid (unburnt burnable cells only).
        int cells = 0;
        double sx = 0;
        double sy = 0;
        for (int k = 0; k < g.Nx * g.Ny; k++)
        {
            if (bs[k] != (byte)BurnState.Unburnt) continue;
            int n = Node(k);
            if (stamp[n] != thisRun) continue;
            double tm = time[n];
            if (!(tm <= limit)) continue;
            Layer[k] = (float)Math.Max(0.02, 1 - tm / limit);
            cells++;
            int j = k / g.Nx;
            sx += g.X0 + (k - j * g.Nx) * g.CellSize;
            sy += g.Y0 + j * g.CellSize;
        }
        return new DmzResult
        {
            Layer = Layer,
            Cells = cells,
            AreaHa = cells * g.CellSize * g.CellSize / 1e4,
            X = cells != 0 ? sx / cells : double.NaN,
            Y = cells != 0 ? sy / cells : double.NaN,
            Ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds,
        };
    }
}
