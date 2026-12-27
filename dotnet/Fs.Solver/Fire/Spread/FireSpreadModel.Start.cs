// The start of a fire by the width of what was lit and by the fuel (decision D44, BuildParams.ByWidthAndFuel). Not in the TypeScript.
// Specification: studies/simulation-validity/fire-start/SPEC-FOR-CSHARP.md. Each cell carries a growth number G; its share of full speed is 1 - exp(-G).
namespace Fs.Solver.Fire.Spread;

/// <summary>Growth numbers found at one time and not yet stored in the cells.</summary>
public sealed class GrowthPass
{
    public required double T { get; init; }
    public required int[] Cells { get; init; }
    public required double[] Values { get; init; }
}

public sealed partial class FireSpreadModel
{
    /// <summary>No growth number in this cell. A value of -(2 + W) = lit with the width W (m), its number not worked out yet.</summary>
    private const double NoGrowth = -1;

    private readonly bool _byWidth;
    private readonly double[] _grow;
    // The time (s) of each growth number.
    private readonly double[] _growT;

    // The numbers found at the time _growNewT. The cells get them only when the time has moved on: every cell of one time reads its
    // neighbours as they were before it, so the result does not depend on the order of the cells.
    private int[] _growNewCells = [];
    private double[] _growNewValues = [];
    private int _growNewCount;
    private double _growNewT;

    /// <summary>The greatest distance between two of the points.</summary>
    private static double GreatestWidth((double X, double Y)[] pts)
    {
        double w = 0;
        foreach (var p in pts)
        {
            foreach (var q in pts) w = Math.Max(w, FsMath.Hypot(p.X - q.X, p.Y - q.Y));
        }
        return w;
    }

    /// <summary>
    /// How far (m) a drawn area is made larger: its own radius, or the distance to the nearest cell that can burn when it holds none, up to
    /// <paramref name="most"/>.
    /// </summary>
    private double AreaMargin((double X, double Y)[] pts, double own, double most)
    {
        if (own >= most) return own;
        int i0 = _nx, i1 = -1, j0 = _ny, j1 = -1;
        foreach (var (x, y) in pts)
        {
            i0 = Math.Min(i0, FsConv.ToInt32(Math.Floor((x - most - _grid.X0) / _h)));
            i1 = Math.Max(i1, FsConv.ToInt32(Math.Ceiling((x + most - _grid.X0) / _h)));
            j0 = Math.Min(j0, FsConv.ToInt32(Math.Floor((y - most - _grid.Y0) / _h)));
            j1 = Math.Max(j1, FsConv.ToInt32(Math.Ceiling((y + most - _grid.Y0) / _h)));
        }
        double nearest = double.PositiveInfinity;
        for (int j = Math.Max(0, j0); j <= Math.Min(_ny - 1, j1); j++)
        {
            for (int i = Math.Max(0, i0); i <= Math.Min(_nx - 1, i1); i++)
            {
                if (_canBurn[j * _nx + i] == 0) continue;
                nearest = Math.Min(nearest, Geometry.SignedDistToPolygon(_grid.X0 + i * _h, _grid.Y0 + j * _h, pts));
                if (nearest <= own) return own;
            }
        }
        // A little more than the distance: cells at the same distance are then lit together, whatever the rounding.
        return nearest <= most ? nearest + 1e-6 * _h : own;
    }

    private void LitWith(int k, double time, double width)
    {
        _grow[k] = -2 - width;
        _growT[k] = time;
    }

    /// <summary>The growth number of cell k at time t and the share of full speed, into <paramref name="s"/>.</summary>
    private void GrowthOf(int k, double t, double uKmh, double moisture, Prep s)
    {
        BuildParams B = _p.Build;
        int fam = _fc.Family[k];
        double fine = FsConv.D(_fc.SurfaceLoad[k]) + FsConv.D(_fc.NearSurfaceLoad[k]);
        double rate = SpreadMath.GrowthRate(fam, uKmh, FsConv.D(_fc.Wrf[k]), moisture, fine, s.Eruptive, B);
        // No fire has been lit yet: describe a developed fire.
        s.Grow = double.IsNegativeInfinity(s.Origin) ? double.PositiveInfinity : GrowthAt(k, t, fam, uKmh, rate);
        s.Build = SpreadMath.ShareOf(s.Grow, B);
    }

    /// <summary>A burnt cell: its own number. Else the largest of the burnt 8-neighbours, else of the numbers carried ahead of the front.</summary>
    private double GrowthAt(int k, double t, int fam, double uKmh, double rate)
    {
        if (_growNewCount > 0 && t != _growNewT) CommitGrowth();
        int nx = _nx, ny = _ny;
        float[] tA = _field.ArrivalTime;
        double est = GrownSince(k, t, fam, uKmh, rate);
        if (FsConv.D(tA[k]) <= t && est >= 0) return est;
        double burnt = NoGrowth;
        int i = k % nx;
        int j = (k - i) / nx;
        for (int dj = -1; dj <= 1; dj++)
        {
            int jj = j + dj;
            if (jj < 0 || jj >= ny) continue;
            for (int di = -1; di <= 1; di++)
            {
                int ii = i + di;
                if ((di == 0 && dj == 0) || ii < 0 || ii >= nx) continue;
                int q = jj * nx + ii;
                double g = GrownSince(q, t, fam, uKmh, rate);
                if (FsConv.D(tA[q]) <= t)
                {
                    if (g > burnt) burnt = g;
                }
                else if (g > est) est = g;
            }
        }
        if (burnt >= 0) return burnt;
        if (est >= 0) return est;
        return _firstOrigin < double.PositiveInfinity ? rate * Math.Max(0, t - _firstOrigin) / 60 : double.PositiveInfinity;
    }

    /// <summary>The number of cell q at time t, grown with the rate of the cell that asks; <see cref="NoGrowth"/> when it has none.</summary>
    private double GrownSince(int q, double t, int fam, double uKmh, double rate)
    {
        double g = _grow[q];
        if (g == NoGrowth) return NoGrowth;
        double dt = t - _growT[q];
        return (g < NoGrowth ? SpreadMath.HeadStart(fam, -2 - g, uKmh, rate, _p.Build) : g) + (dt > 0 ? rate * dt / 60 : 0);
    }

    private void KeepGrowth(int k, double t, double g)
    {
        if (_growNewCount > 0 && t != _growNewT) CommitGrowth();
        if (_growNewCount == _growNewCells.Length)
        {
            int size = Math.Max(1024, 2 * _growNewCount);
            Array.Resize(ref _growNewCells, size);
            Array.Resize(ref _growNewValues, size);
        }
        _growNewT = t;
        _growNewCells[_growNewCount] = k;
        _growNewValues[_growNewCount++] = g;
    }

    private void CommitGrowth()
    {
        for (int a = 0; a < _growNewCount; a++)
        {
            int k = _growNewCells[a];
            _grow[k] = _growNewValues[a];
            _growT[k] = _growNewT;
        }
        _growNewCount = 0;
    }

    private GrowthPass OpenGrowth() => new()
    {
        T = _growNewT, Cells = _growNewCells.AsSpan(0, _growNewCount).ToArray(), Values = _growNewValues.AsSpan(0, _growNewCount).ToArray(),
    };

    private void RestoreGrowth(GrowthPass? s)
    {
        _growNewCount = 0;
        if (s is null) return;
        _growNewT = s.T;
        _growNewCells = [.. s.Cells];
        _growNewValues = [.. s.Values];
        _growNewCount = s.Cells.Length;
    }
}
