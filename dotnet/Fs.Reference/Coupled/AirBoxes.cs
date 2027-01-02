using Fs.Reference.Air;

namespace Fs.Reference.Coupled;

/// <summary>
/// The air of one run: an outer box, and an inner box with cells half as big around the site (DESIGN.md 2.9). The outer box goes first; the inner one follows in two
/// steps with its sides between the outer states, and gives its means back.
/// </summary>
public sealed class AirBoxes
{
    public readonly AirSolver Outer, Inner;
    readonly int i0, j0;
    readonly Level level;
    readonly double roughness;

    /// <summary>South-west corners in metres from the corner of the site.</summary>
    public readonly double OuterX, InnerX;

    /// <param name="filterLength">length of the turbulence closure (m), the same at every level</param>
    public AirBoxes(Case c, Level level, AirGround ground, double filterLength, int threads)
    {
        this.level = level; roughness = c.Roughness;
        double d = level.OuterCell;
        OuterX = -c.OuterMargin; InnerX = -c.InnerMargin;
        i0 = j0 = Whole((c.OuterMargin - c.InnerMargin) / d, "the margins");
        double top = c.AirTop - ground.Lowest, decay = 0.8 * top;
        var faces = AirGrid.StretchedLevels(level.Levels, top, level.Lowest);
        AirSolver Make(double cell, double margin)
        {
            int nx = Whole((c.Width + 2 * margin) / cell, "the width"), ny = Whole((c.Height + 2 * margin) / cell, "the height");
            if (nx % 2 != 0 || ny % 2 != 0) throw new ArgumentException("the boxes must have an even number of cells");
            var grid = new AirGrid(nx, ny, cell, cell, faces, AirGrid.CubicDecay(decay),
                (i, j) => ground.At((i + 0.5) * cell - margin, (j + 0.5) * cell - margin, cell) - ground.Lowest);
            // the top fifth damps vertical motion (Klemp, Dudhia and Hassiotis 2008)
            var air = new AirSolver(grid, new Shifted(c.Sounding, ground.Lowest), new AirOptions { FilterLength = filterLength, SmagorinskyConstant = c.SmagorinskyConstant, WallLength = c.WallLength, GroundDrag = c.GroundDrag, Roughness = c.Roughness, DampingFrom = decay, DampingRate = 0.05, MaxThreads = threads });
            air.Set(null, (x, y, z) => c.Wind(Math.Max(0, z - (ground.At(x - margin, y - margin, cell) - ground.Lowest))));
            return air;
        }
        Outer = Make(d, c.OuterMargin);
        Outer.HoldSides();
        Inner = Make(d / 2, c.InnerMargin);
        Inner.StartFrom(Outer, i0, j0);
    }

    static int Whole(double n, string what)
    {
        double r = Math.Round(n);
        return Math.Abs(n - r) < 1e-6 ? (int)r : throw new ArgumentException($"{what} must be a whole number of cells of every level");
    }

    /// <summary>The sounding with its zero at the lowest ground.</summary>
    sealed class Shifted(Sounding s, double by) : Sounding
    {
        public override double Pressure(double z) => s.Pressure(z + by);
        public override double Theta(double z) => s.Theta(z + by);
    }

    /// <summary>Equal parts of a step that advection and turbulence need. The rates are those of the step before, so the turbulence gets half of its limit.</summary>
    int Parts(AirSolver air) => (int)Math.Ceiling(level.Step * Math.Max(air.LargestAdvectiveRate() / 0.9, air.LargestDiffusiveRate / 0.5));

    /// <summary>One step of the level, cut into equal parts when the air needs it.</summary>
    public void Step()
    {
        int parts = Math.Max(1, Parts(Outer));
        int inside = Math.Max(2, Parts(Inner));
        var before = Inner.StripFrom(Outer, i0, j0);
        for (int n = 0; n < parts; n++) Outer.Step(level.Step / parts);
        var after = Inner.StripFrom(Outer, i0, j0);
        Inner.SetSides(before, after);
        for (int n = 0; n < inside; n++) Inner.Step(level.Step / inside);
        Inner.GiveBack(Outer, i0, j0);
        if (!double.IsFinite(Inner.MaxSpeed().W + Outer.MaxSpeed().W)) throw new InvalidOperationException($"the air run is no longer finite at {Outer.Time} s");
    }

    public void CopyFrom(AirBoxes other) { Outer.CopyFrom(other.Outer); Inner.CopyFrom(other.Inner); }
    public void Save(BinaryWriter to) { Outer.Save(to); Inner.Save(to); }
    public void Load(BinaryReader from) { Outer.Load(from); Inner.Load(from); }

    /// <summary>Wind of the inner box at a height above the ground, at the centres of its columns. Between two levels it follows the logarithm of the height, as the wind near the ground does;
    /// a straight line gave an error that depended on where the levels of a grid happen to lie (2.4 % on the first level).</summary>
    public void WindAt(double height, double[] u, double[] v)
    {
        var g = Inner.G;
        for (int j = 0; j < g.Ny; j++)
            for (int i = 0; i < g.Nx; i++)
            {
                double ground = g.FaceHeight(i, j, 0), z = ground + height; int k = 0;
                while (k < g.Nz - 2 && g.CentreHeight(i, j, k + 1) < z) k++;
                double a = g.CentreHeight(i, j, k) - ground, b = g.CentreHeight(i, j, k + 1) - ground, s = 0, below = 1;
                if (height >= a) s = Math.Min(1, Math.Log((height + roughness) / (a + roughness)) / Math.Log((b + roughness) / (a + roughness)));
                else below = Math.Log((height + roughness) / roughness) / Math.Log((a + roughness) / roughness);
                // the last column on the east and north uses its own west and south face only; it lies in the strip
                double U(int kk) => 0.5 * (Inner.U(i, j, kk) + Inner.U(Math.Min(i + 1, g.Nx - 1), j, kk));
                double Vy(int kk) => 0.5 * (Inner.Vy(i, j, kk) + Inner.Vy(i, Math.Min(j + 1, g.Ny - 1), kk));
                u[j * g.Nx + i] = below * ((1 - s) * U(k) + s * U(k + 1)); v[j * g.Nx + i] = below * ((1 - s) * Vy(k) + s * Vy(k + 1));
            }
    }

    /// <summary>
    /// Heat into both boxes. <paramref name="power"/> = W/m² of ground for each inner column; it falls off upward with the depth given, and none leaves through the top.
    /// </summary>
    public void Heat(double[]? power, double depth)
    {
        if (power == null) { Inner.HeatSource = Outer.HeatSource = null; return; }
        var g = Inner.G; int nx = g.Nx, ny = g.Ny;
        Put(Inner, power, depth);
        var coarse = new double[Outer.G.Nx * Outer.G.Ny];
        for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++) coarse[(j0 + j / 2) * Outer.G.Nx + i0 + i / 2] += 0.25 * power[j * nx + i];
        Put(Outer, coarse, depth);
    }

    /// <summary>Heat that enters a box now (W), summed over what was given to its cells.</summary>
    public static double HeatEntering(AirSolver air)
    {
        var g = air.G; double s = 0;
        if (air.HeatSource != null)
            for (int j = 0; j < g.Ny; j++) for (int k = 0; k < g.Nz; k++) for (int i = 0; i < g.Nx; i++)
                s += air.HeatSource[g.At(i, j, k)] * g.DZ[k] * g.Dx * g.Dy * Physics.Cp * air.Base.Exner(g.CentreHeight(i, j, k));
        return s;
    }

    static void Put(AirSolver air, double[] power, double depth)
    {
        var g = air.G; var to = air.HeatSource ??= new double[g.Size];
        Array.Clear(to);
        for (int j = 0; j < g.Ny; j++)
            for (int i = 0; i < g.Nx; i++)
            {
                double q = power[j * g.Nx + i];
                if (q == 0) continue;
                double ground = g.FaceHeight(i, j, 0), all = 1 - Math.Exp(-(g.FaceHeight(i, j, g.Nz) - ground) / depth);
                for (int k = 0; k < g.Nz; k++)
                {
                    double share = (Math.Exp(-(g.FaceHeight(i, j, k) - ground) / depth) - Math.Exp(-(g.FaceHeight(i, j, k + 1) - ground) / depth)) / all;
                    to[g.At(i, j, k)] = q * share / (g.DZ[k] * Physics.Cp * air.Base.Exner(g.CentreHeight(i, j, k)));
                }
            }
    }
}

/// <summary>
/// Ground under the air, one for all levels of detail: the site's ground every 10 m, smoothed until no slope is above 40 degrees (DESIGN.md 2.5), and flattened towards the
/// mean of its rim in the outer half of the margin, because the background wind that is held at the sides knows no hills.
/// </summary>
public sealed class AirGround
{
    const double Cell = 10, Steepest = 0.8391; // tan 40°
    readonly double[] h; readonly int nx, ny; readonly double margin;

    public double Lowest { get; }

    /// <summary>Largest change by the smoothing inside the site (m).</summary>
    public double Changed { get; }

    public AirGround(Case c)
    {
        // four cells more than the outer box: the halo and the interpolation
        margin = c.OuterMargin + 400;
        nx = (int)Math.Ceiling((c.Width + 2 * margin) / Cell) + 1; ny = (int)Math.Ceiling((c.Height + 2 * margin) / Cell) + 1;
        h = new double[nx * ny];
        double rim = 0; int count = 0;
        for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                h[j * nx + i] = c.Ground(i * Cell - margin, j * Cell - margin);
                if (Out(c, i, j) is > 0.5 and < 1) { rim += h[j * nx + i]; count++; }
            }
        rim /= Math.Max(1, count);
        for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                double s = Math.Clamp((Out(c, i, j) - 0.4) / 0.4, 0, 1), w = s * s * (3 - 2 * s);
                h[j * nx + i] += w * (rim - h[j * nx + i]);
            }
        var before = (double[])h.Clone(); var next = new double[h.Length];
        for (int pass = 0; pass < 10_000 && Steep(); pass++)
        {
            Array.Copy(h, next, h.Length);
            for (int j = 1; j < ny - 1; j++) for (int i = 1; i < nx - 1; i++) { int o = j * nx + i; next[o] = 0.5 * h[o] + 0.125 * (h[o - 1] + h[o + 1] + h[o - nx] + h[o + nx]); }
            Array.Copy(next, h, h.Length);
        }
        for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++) if (Out(c, i, j) <= 0) Changed = Math.Max(Changed, Math.Abs(h[j * nx + i] - before[j * nx + i]));
        Lowest = h.Min();
    }

    /// <summary>0 inside the site, 1 at the side of the outer box.</summary>
    double Out(Case c, int i, int j)
    {
        double x = i * Cell - margin, y = j * Cell - margin;
        return Math.Max(Math.Max(-x, x - c.Width), Math.Max(Math.Max(-y, y - c.Height), 0)) / c.OuterMargin;
    }

    bool Steep()
    {
        for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++)
        {
            int o = j * nx + i;
            if (i > 0 && Math.Abs(h[o] - h[o - 1]) > Steepest * Cell || j > 0 && Math.Abs(h[o] - h[o - nx]) > Steepest * Cell) return true;
        }
        return false;
    }

    /// <summary>Mean height over an air cell (a square of side <paramref name="cell"/> around the place).</summary>
    public double At(double x, double y, double cell)
    {
        int n = Math.Max(1, (int)Math.Round(cell / Cell)); double s = 0;
        for (int b = 0; b < n; b++) for (int a = 0; a < n; a++) s += Point(x + ((a + 0.5) / n - 0.5) * cell, y + ((b + 0.5) / n - 0.5) * cell);
        return s / (n * n);
    }

    double Point(double x, double y)
    {
        double a = Math.Clamp((x + margin) / Cell, 0, nx - 1.001), b = Math.Clamp((y + margin) / Cell, 0, ny - 1.001);
        int i = (int)a, j = (int)b; a -= i; b -= j; int o = j * nx + i;
        return (1 - b) * ((1 - a) * h[o] + a * h[o + 1]) + b * ((1 - a) * h[o + nx] + a * h[o + nx + 1]);
    }
}
