// H13: ash that is made with the burnt fuel, carried by the simulated wind, and laid down. It reads the fire and the air and
// changes neither. Parcels (a mass of flakes of one size) stand for the flakes; each cell keeps one float, g/m².
using Fs.Solver.Embers;

namespace Fs.Solver.Derived;

/// <summary>What a step gives to the ash.</summary>
public readonly struct AshInput
{
    /// <summary>Mean heat release of the step per cell (kW/m²).</summary>
    public required float[] Heat { get; init; }
    /// <summary>The cells of <see cref="Heat"/> that are not zero.</summary>
    public required HotCells Hot { get; init; }
    /// <summary>Fire line intensity per cell (kW/m).</summary>
    public required float[] Intensity { get; init; }
    /// <summary>Wind (u, v, w) at local x, y and height above the ground.</summary>
    public required WindFn Wind { get; init; }
    public required double AirTempC { get; init; }
}

public sealed class AshFall
{
    /// <summary>The state of the ash for a checkpoint.</summary>
    public sealed class State
    {
        public required float[] Ground;
        public required double[] Parcels;
        public required uint Rng;
        public required double Held, Lofted, Left;
    }

    // One parcel: x, y, z (m above sea level), mass (kg), settling speed (m/s), x and y of the source, seconds not yet moved.
    const int Px = 0, Py = 1, Pz = 2, Pm = 3, Pv = 4, Sx = 5, Sy = 6, Pt = 7, Stride = 8;

    readonly GridSpec _g;
    readonly float[] _elevation;
    readonly double[] _p = new double[AshParams.MaxParcels * Stride];
    readonly double[] _settling = new double[AshParams.SizeClasses];
    readonly float[] _w = new float[3];
    readonly double[] _wx;
    readonly double[] _wy;
    readonly Rng _rng;
    int _count;

    /// <summary>Ash on the ground (g/m²), one float per cell.</summary>
    public float[] Ground { get; }
    /// <summary>Mass balance (kg): sent up since the start, gone over the edge of the map, waiting for a free parcel.</summary>
    public double Lofted { get; private set; }
    public double Left { get; private set; }
    public double Held { get; private set; }
    public int Parcels => _count;

    public AshFall(GridSpec grid, float[] elevation, double seed)
    {
        _g = grid;
        _elevation = elevation;
        _rng = new Rng(seed);
        Ground = new float[grid.Nx * grid.Ny];
        _wx = new double[grid.Nx];
        _wy = new double[grid.Ny];
        double step = FsMath.Log(AshParams.DiameterMax / AshParams.DiameterMin) / AshParams.SizeClasses;
        for (int c = 0; c < AshParams.SizeClasses; c++) _settling[c] = SettlingSpeed(AshParams.DiameterMin * FsMath.Exp((c + 0.5) * step));
    }

    /// <summary>Settling speed (m/s) of a round flake of this diameter (m): the drag law of Schiller and Naumann 1933.</summary>
    public static double SettlingSpeed(double diameter)
    {
        double stokes = (AshParams.FlakeDensity - AshParams.AirDensity) * Physics.G * diameter * diameter / (18 * AshParams.AirViscosity);
        double v = stokes;
        for (int i = 0; i < 60; i++)
        {
            double re = AshParams.AirDensity * v * diameter / AshParams.AirViscosity;
            // The mean of two rounds: the plain rule swings around the answer.
            v = 0.5 * (v + stokes / (1 + 0.15 * FsMath.Pow(re, 0.687)));
        }
        return v;
    }

    /// <summary>Side spread (m) after this travel (m).</summary>
    public static double Spread(double travel) => AshParams.SigmaA * travel / Math.Sqrt(1 + AshParams.SigmaB * travel);

    /// <summary>Mass in the air (kg).</summary>
    public double Airborne()
    {
        double m = Held;
        for (int i = 0; i < _count; i++) m += _p[i * Stride + Pm];
        return m;
    }

    public void Step(double dt, in AshInput s)
    {
        Emit(dt, s);
        int i = 0;
        while (i < _count)
        {
            if (Move(i * Stride, dt, s.Wind)) i++;
            else Remove(i);
        }
    }

    void Emit(double dt, in AshInput s)
    {
        float[] heat = s.Heat;
        ReadOnlySpan<int> hot = s.Hot.Cells;
        double sum = s.Hot.Sum;
        if (!(sum > 0)) return;
        // kW/m² over the step, by the heat of the fuel (kJ/kg), is kg/m² burnt.
        double lofted = sum * dt / Physics.HeatYieldKjPerKg * _g.CellSize * _g.CellSize * AshParams.AirborneShare;
        Lofted += lofted;
        double mass = lofted + Held;
        int n = FsConv.ToInt32(Math.Max(1, Math.Ceiling(dt * AshParams.ParcelsPerMinute / 60.0)));
        n = Math.Min(n, AshParams.MaxParcels - _count);
        if (n <= 0)
        {
            Held = mass;
            return;
        }
        Held = 0;
        // One draw in each of n equal parts of the heat: the parcels follow the heat with little noise.
        double each = mass / n;
        double seen = FsConv.D(heat[hot[0]]);
        int at = 0;
        for (int q = 0; q < n; q++)
        {
            double want = (q + _rng.Next()) / n * sum;
            while (seen <= want && at < hot.Length - 1) seen += FsConv.D(heat[hot[++at]]);
            Launch(hot[at], each, s);
        }
    }

    /// <summary>A parcel starts where the plume lets it go: the plume rule of the embers, a random share of the height where its rise equals the fall.</summary>
    void Launch(int k, double mass, in AshInput s)
    {
        int ci = k % _g.Nx;
        int cj = k / _g.Nx;
        double x = _g.X0 + (ci + _rng.Next() - 0.5) * _g.CellSize;
        double y = _g.Y0 + (cj + _rng.Next() - 0.5) * _g.CellSize;
        double v = _settling[_rng.Int(AshParams.SizeClasses)];
        TransportParams t = EmberParams.Default.Transport;
        double rise = t.Cw * FsMath.Cbrt(EmberPhysics.LineBuoyancyFlux(FsConv.D(s.Intensity[k]), AshParams.AirDensity, s.AirTempC + 273.15, t.Chi));
        double h = rise > v ? _rng.Next() * t.Zd * FsMath.Log(rise / v) : 0;
        double sx = x, sy = y;
        if (h > 0)
        {
            s.Wind(x, y, 0.5 * h, _w);
            x += FsConv.D(_w[0]) * h / rise;
            y += FsConv.D(_w[1]) * h / rise;
        }
        int o = _count++ * Stride;
        _p[o + Px] = x;
        _p[o + Py] = y;
        _p[o + Pz] = Grid.SampleBilinear(_g, _elevation, x, y) + h;
        _p[o + Pm] = mass;
        _p[o + Pv] = v;
        _p[o + Sx] = sx;
        _p[o + Sy] = sy;
        _p[o + Pt] = 0;
    }

    /// <summary>Moves a parcel; false when it has come down or left the map.</summary>
    bool Move(int o, double dt, WindFn wind)
    {
        double due = _p[o + Pt] + dt;
        // Short steps are saved up: a parcel moves in steps of about MoveSeconds.
        if (due < AshParams.MoveSeconds)
        {
            _p[o + Pt] = due;
            return true;
        }
        int parts = FsConv.ToInt32(Math.Max(1, Math.Ceiling(due / AshParams.MoveSeconds - 1e-9)));
        double h = due / parts;
        _p[o + Pt] = 0;
        double x = _p[o + Px], y = _p[o + Py], z = _p[o + Pz];
        double agl = z - Grid.SampleBilinear(_g, _elevation, x, y);
        for (int q = 0; q < parts; q++)
        {
            wind(x, y, agl > 0 ? agl : 0, _w);
            double nx = x + FsConv.D(_w[0]) * h;
            double ny = y + FsConv.D(_w[1]) * h;
            double nz = z + (FsConv.D(_w[2]) - _p[o + Pv]) * h;
            double nagl = nz - Grid.SampleBilinear(_g, _elevation, nx, ny);
            if (!(nagl > 0))
            {
                // It meets the ground inside this part.
                double f = agl > 0 ? agl / (agl - nagl) : 0;
                Land(x + (nx - x) * f, y + (ny - y) * f, o);
                return false;
            }
            x = nx;
            y = ny;
            z = nz;
            agl = nagl;
            if (Grid.CellAt(_g, x, y) >= 0) continue;
            Left += _p[o + Pm];
            return false;
        }
        _p[o + Px] = x;
        _p[o + Py] = y;
        _p[o + Pz] = z;
        return true;
    }

    /// <summary>Lays the mass down around the landing point. What falls past the edge has left the map.</summary>
    void Land(double x, double y, int o)
    {
        double mass = _p[o + Pm];
        double h = _g.CellSize;
        // Not narrower than half a cell: the grid cannot show it.
        double sigma = Math.Max(0.5 * h, Spread(FsMath.Hypot(x - _p[o + Sx], y - _p[o + Sy]))) / h;
        double fi = (x - _g.X0) / h, fj = (y - _g.Y0) / h;
        double sx = Weights(_wx, fi, sigma, _g.Nx, out int i0, out int i1);
        double sy = Weights(_wy, fj, sigma, _g.Ny, out int j0, out int j1);
        double toGrams = 1000 / (h * h) * mass / (sx * sy);
        double inX = 0, inY = 0;
        for (int i = i0; i <= i1; i++) inX += _wx[i];
        for (int j = j0; j <= j1; j++)
        {
            inY += _wy[j];
            double row = toGrams * _wy[j];
            int at = j * _g.Nx;
            for (int i = i0; i <= i1; i++) Ground[at + i] = (float)(FsConv.D(Ground[at + i]) + row * _wx[i]);
        }
        Left += mass * (1 - inX * inY / (sx * sy));
    }

    /// <summary>Weights of a normal curve on the cells of one axis; returns the sum with the cells past the edge.</summary>
    static double Weights(double[] w, double centre, double sigma, int n, out int from, out int to)
    {
        int a = FsConv.ToInt32(Math.Ceiling(centre - Math.Max(1, AshParams.KernelReach * sigma)));
        int b = FsConv.ToInt32(Math.Floor(centre + Math.Max(1, AshParams.KernelReach * sigma)));
        double sum = 0;
        // Each value from the one before: exp(-(i+1-c)²/2σ²) = exp(-(i-c)²/2σ²) · step, and the step shrinks by a constant factor.
        double per = 1 / (sigma * sigma);
        double r = a - centre;
        double v = FsMath.Exp(-0.5 * r * r * per);
        double step = FsMath.Exp(-(r + 0.5) * per);
        double shrink = FsMath.Exp(-per);
        for (int i = a; i <= b; i++)
        {
            sum += v;
            if (i >= 0 && i < n) w[i] = v;
            v *= step;
            step *= shrink;
        }
        from = Math.Max(a, 0);
        to = Math.Min(b, n - 1);
        return sum;
    }

    void Remove(int i)
    {
        int l = --_count;
        if (i != l) Array.Copy(_p, l * Stride, _p, i * Stride, Stride);
    }

    public State Checkpoint() => new()
    {
        Ground = (float[])Ground.Clone(), Parcels = _p.AsSpan(0, _count * Stride).ToArray(), Rng = _rng.State, Held = Held, Lofted = Lofted, Left = Left,
    };

    public void Restore(State s)
    {
        s.Ground.CopyTo(Ground, 0);
        s.Parcels.CopyTo(_p, 0);
        _count = s.Parcels.Length / Stride;
        _rng.State = s.Rng;
        Held = s.Held;
        Lofted = s.Lofted;
        Left = s.Left;
    }
}
