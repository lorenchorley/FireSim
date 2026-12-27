// H15: leaves that dry before the front arrives. The heat balance of a leaf held at the boiling point: what the flame and the hot
// gas bring, less what the leaf gives back to the air, boils its water off. One float per cell, the share of the leaf water lost.
using Fs.Solver.Fire.Spread;
using Fs.Solver.Fuel;

namespace Fs.Solver.Derived;

/// <summary>What stands in front of a leaf.</summary>
/// <param name="Distance">Distance to the front (m).</param>
/// <param name="FlameHeight">Height of the flames (m).</param>
/// <param name="Intensity">Fire line intensity (kW/m).</param>
/// <param name="WindTo">Wind from the front to the leaf (m/s), negative when it blows the other way.</param>
/// <param name="Wind">Wind speed at 10 m (m/s).</param>
/// <param name="LeafHeight">Height of the leaf (m).</param>
/// <param name="LeafWind">Wind at the leaf (m/s).</param>
/// <param name="AirC">Air temperature (°C).</param>
public readonly record struct LeafExposure(double Distance, double FlameHeight, double Intensity, double WindTo, double Wind, double LeafHeight, double LeafWind, double AirC);

public sealed class LeafDrying
{
    static readonly double Emissive = LeafParams.FlameEmissivity * Physics.SigmaSb * FsMath.Pow(LeafParams.FlameTempK, 4);
    /// <summary>The weakest heat exchange of any leaf: the widest one in the lowest wind.</summary>
    static readonly double LeastH = LeafParams.PlateH * Math.Sqrt(LeafParams.MinLeafWind
        / Math.Max(Math.Max(LeafParams.Forest.Width, LeafParams.Heath.Width), Math.Max(LeafParams.Pine.Width, LeafParams.Grass.Width)));
    static readonly double BoilK4 = FsMath.Pow(LeafParams.Boil + 273.15, 4);

    readonly GridSpec _g;
    readonly FuelMap _fuel;
    readonly double _every;
    /// <summary>The fuel of one cell. The arrays of the map hold NaN where the value of the fuel type counts, so they are never read directly.</summary>
    readonly CellFuelParams _cell = FuelMapExt.MakeCellFuelParams();

    /// <summary>Simulated time (s) since the last update; a checkpoint holds it.</summary>
    public double Due { get; set; }

    /// <summary>Per block of cells: strongest fire and highest flame in it or beside it, and the distance past which they dry nothing.</summary>
    float[] _topIntensity = [], _topFlame = [];
    double[] _reach = [];
    int _block, _blocksX;
    /// <summary>One bit per cell: a cell that gives heat is this one or touches it.</summary>
    readonly uint[] _beside;

    /// <summary>Share of the leaf water that is gone (0 to 1), one float per cell. The brown share of the green is taken as the same number (chosen).</summary>
    public float[] Lost { get; }

    public LeafDrying(FuelMap fuel, double updateSeconds = LeafParams.UpdateSeconds)
    {
        _every = updateSeconds;
        _g = fuel.Grid;
        _fuel = fuel;
        Lost = new float[_g.Nx * _g.Ny];
        _beside = new uint[(Lost.Length >> 5) + 1];
    }

    /// <summary>The leaves of a fuel type; null where nothing grows.</summary>
    public static LeafKind? KindOf(FuelType type) => type switch
    {
        FuelType.NonFuel or FuelType.Water => null,
        FuelType.Grassland => LeafParams.Grass,
        FuelType.Heath or FuelType.AlpineHeathGrass => LeafParams.Heath,
        FuelType.PinePlantation => LeafParams.Pine,
        _ => LeafParams.Forest,
    };

    /// <summary>Radiation (W/m²) on a surface that faces a very wide upright flame from this distance and height.</summary>
    public static double Radiation(double distance, double flameHeight, double height)
    {
        double d = Math.Max(distance, 0.1);
        double up = flameHeight - height;
        double view = 0.5 * (up / Math.Sqrt(d * d + up * up) + height / Math.Sqrt(d * d + height * height));
        return LeafParams.Transmissivity * Emissive * view;
    }

    /// <summary>Rise of the gas temperature (K) in the plume of the front, at this distance downwind and height.</summary>
    public static double GasRise(double distance, double height, double intensity, double windTo) =>
        GasRise(distance, height, intensity, windTo, PlumeStrength(intensity));

    /// <summary>K I^(2/3), the same for every part of a step.</summary>
    static double PlumeStrength(double intensity)
    {
        double third = FsMath.Cbrt(intensity);
        return LeafParams.PlumeK * third * third;
    }

    static double GasRise(double distance, double height, double intensity, double windTo, double strength)
    {
        // Without wind towards the leaf the plume goes up or away.
        if (!(intensity > 0) || !(windTo > 0)) return 0;
        double b = LeafParams.TiltB * intensity;
        double sin2 = b / (b + windTo * windTo * windTo);
        double sin = Math.Sqrt(sin2), cos = Math.Sqrt(1 - sin2);
        double along = distance * cos + height * sin;
        double off = height * cos - distance * sin;
        if (!(along > 0)) return 0;
        double r = off / along;
        double fall = LeafParams.PlumeWidth * r * r;
        // Far off the axis less than a thousandth of a degree is left.
        if (fall > 20) return 0;
        return Math.Min(LeafParams.MaxGasRise, strength / along * FsMath.Exp(-fall));
    }

    /// <summary>Heat (W per m² of leaf, one side counted) left to boil water off; 0 when the leaf cannot stay at the boiling point.</summary>
    public static double DryingHeat(in LeafExposure e, in LeafKind leaf) => DryingHeat(e, leaf, PlumeStrength(e.Intensity));

    static double DryingHeat(in LeafExposure e, in LeafKind leaf, double strength)
    {
        double radiation = LeafParams.Projection * LeafParams.LeafEmissivity * Radiation(e.Distance, e.FlameHeight, e.LeafHeight);
        double gas = e.AirC + GasRise(e.Distance, e.LeafHeight, e.Intensity, e.WindTo, strength);
        double h = LeafParams.PlateH * Math.Sqrt(Math.Max(e.LeafWind, LeafParams.MinLeafWind) / leaf.Width);
        double airK = e.AirC + 273.15;
        double air2 = airK * airK;
        double back = 2 * h * (LeafParams.Boil - gas) + 2 * LeafParams.LeafEmissivity * Physics.SigmaSb * (BoilK4 - air2 * air2);
        return Math.Max(0, radiation - back);
    }

    /// <summary>
    /// False only when no leaf at this distance, of any height, width or wind, can dry. It is quick, and most cells of the band end here.
    /// The view of the flame is largest at half its height; the gas on any path is at most K I^(2/3) / distance, because exp(-41 r²) √(1 + r²) never exceeds 1.
    /// </summary>
    public static bool CanDry(double distance, double flameHeight, double intensity, double airC)
    {
        double d = Math.Max(distance, 0.1);
        double room = LeafParams.Boil - airC;
        // I^(2/3) < c is I² < c³, without a root.
        double c = room * d / LeafParams.PlumeK;
        if (!(intensity * intensity < c * c * c)) return true;
        double third = FsMath.Cbrt(intensity);
        double airK = airC + 273.15;
        double air2 = airK * airK;
        double back = 2 * LeastH * (room - LeafParams.PlumeK * third * third / d) + 2 * LeafParams.LeafEmissivity * Physics.SigmaSb * (BoilK4 - air2 * air2);
        return LeafParams.Projection * LeafParams.LeafEmissivity * Radiation(d, flameHeight, 0.5 * flameHeight) > back;
    }

    /// <summary>Heat (J per m² of leaf) to warm the leaf from the air temperature and boil all its water off.</summary>
    public static double FullHeat(in LeafKind leaf, double airC)
    {
        double warm = LeafParams.Boil - airC;
        return leaf.MassPerArea * (LeafParams.DryHeat * warm + leaf.Water * (LeafParams.WaterHeat * warm + LeafParams.Latent));
    }

    /// <summary>Water lost by the canopy of cell k so far (kg/m² of ground). The steam between two pictures is the difference.</summary>
    public double WaterLost(int k)
    {
        if (KindOf((FuelType)_fuel.Type[k]) is not { } leaf) return 0;
        // t/ha is 0.1 kg/m².
        return 0.1 * FuelMapExt.FuelParamsInto(_fuel, k, _cell).CanopyLoad * leaf.Water * FsConv.D(Lost[k]);
    }

    /// <summary>The heat of the time since the last update on the cells ahead of the front. Reads the fire, writes only <see cref="Lost"/>.</summary>
    public void Step(double dt, FireSpreadModel fire, SpreadEnvironment env, HotCells hot)
    {
        Due += dt;
        if (Due < _every - 1e-6 && hot.Count > 0) return;
        double now = env.Time + dt;
        dt = Due;
        Due = 0;
        if (hot.Count == 0) return;
        var ls = fire.LevelSet;
        FireField field = fire.Field;
        int[] band = ls.Band;
        double[] phi = ls.Phi;
        int nx = _g.Nx, ny = _g.Ny;
        double cell = _g.CellSize;
        SetReach(hot, field, ls.Far);
        float[] heatNow = fire.HeatRelease();
        for (int q = 0; q < ls.BandCount; q++)
        {
            int k = band[q];
            double d = phi[k];
            double wait = 0;
            if (!(d > 0))
            {
                // The front reached this cell since the last update: the leaves had the time before that, with the front very near.
                double since = now - FsConv.D(field.ArrivalTime[k]);
                if (!(since < dt)) continue;
                wait = Math.Max(0, since);
                d = 0;
            }
            int i = k % nx, j = k / nx;
            double reach = _reach[j / _block * _blocksX + i / _block];
            if ((d > reach && (reach == 0 || env.AirT[k] <= LeafParams.ReachAir)) || Lost[k] >= 1) continue;
            if (i == 0 || j == 0 || i == nx - 1 || j == ny - 1) continue;
            if (KindOf((FuelType)_fuel.Type[k]) is not { } leaf) continue;
            // Away from the front: the slope of the distance, taken on the side of the fire.
            double gx = Slope(phi[k - 1], d, phi[k + 1]);
            double gy = Slope(phi[k - nx], d, phi[k + nx]);
            double gn = Math.Sqrt(gx * gx + gy * gy);
            if (!(gn > 0)) continue;
            gx /= gn;
            gy /= gn;
            int ci = Math.Clamp(FsConv.ToInt32(FsConv.Round(i - d / cell * gx)), 0, nx - 1);
            int cj = Math.Clamp(FsConv.ToInt32(FsConv.Round(j - d / cell * gy)), 0, ny - 1);
            int nearest = cj * nx + ci;
            // Most of a front no longer burns: one bit saves the search.
            if ((_beside[nearest >> 5] >> (nearest & 31) & 1) == 0) continue;
            int src = Burning(field, heatNow, ci, cj);
            if (src < 0) continue;
            double flame = FsConv.D(field.FlameHeight[src]);
            if (!(flame > 0) || !CanDry(d, flame, FsConv.D(field.Intensity[src]), FsConv.D(env.AirT[k]))) continue;
            double u = FsConv.D(env.WindU[k]), v = FsConv.D(env.WindV[k]);
            double speed = Math.Sqrt(u * u + v * v);
            Plants(k, out double leafHeight, out double wrf);
            var e = new LeafExposure(d, flame, FsConv.D(field.Intensity[src]), u * gx + v * gy, speed, leafHeight, speed / wrf, FsConv.D(env.AirT[k]));
            double heat = 0;
            double strength = PlumeStrength(e.Intensity);
            // How fast the front came near: its speed at the nearest point. The strongest fire beside that point is often faster.
            float near = field.Ros[nearest];
            double ros = near > 0 ? FsConv.D(near) : Math.Max(0, FsConv.D(field.Ros[src]));
            // The front came nearer in this time: the earlier parts saw it farther away.
            double time = dt - wait;
            int parts = FsConv.ToInt32(Math.Min(LeafParams.MostParts, Math.Max(1, Math.Ceiling(ros * time / LeafParams.PartMetres))));
            double length = time / parts;
            for (int p = 0; p < parts; p++)
            {
                double from = d + ros * (p + 0.5) * length;
                if (from > reach && env.AirT[k] <= LeafParams.ReachAir) break;
                heat += length * DryingHeat(e with { Distance = from }, leaf, strength);
            }
            if (heat > 0) Lost[k] = (float)Math.Min(1, FsConv.D(Lost[k]) + heat / FullHeat(leaf, e.AirC));
        }
    }

    /// <summary>
    /// How far fire dries leaves, per block of cells. The burning cell that dries a leaf is at most the width of the band and two
    /// cells away, less than a block, so it lies in the block of the leaf or in one beside it. Most of a front no longer burns,
    /// or burns weakly: this ends most cells. It changes no result: past the reach the full balance gives zero.
    /// </summary>
    void SetReach(HotCells hot, FireField f, double far)
    {
        if (_reach.Length == 0)
        {
            _block = FsConv.ToInt32(Math.Ceiling(far / _g.CellSize)) + 3;
            _blocksX = (_g.Nx - 1) / _block + 1;
            _reach = new double[_blocksX * ((_g.Ny - 1) / _block + 1)];
            _topIntensity = new float[_reach.Length];
            _topFlame = new float[_reach.Length];
        }
        Array.Clear(_reach);
        Array.Clear(_topIntensity);
        Array.Clear(_topFlame);
        Array.Clear(_beside);
        int rows = _reach.Length / _blocksX;
        foreach (int k in hot.Cells)
        {
            if (f.BurnState[k] != (byte)BurnState.Burning) continue;
            int ci = k % _g.Nx, cj = k / _g.Nx;
            for (int j = Math.Max(0, cj - 1); j <= Math.Min(_g.Ny - 1, cj + 1); j++)
                for (int i = Math.Max(0, ci - 1); i <= Math.Min(_g.Nx - 1, ci + 1); i++)
                {
                    int n = j * _g.Nx + i;
                    _beside[n >> 5] |= 1u << (n & 31);
                }
            int bx = ci / _block, by = cj / _block;
            for (int y = Math.Max(0, by - 1); y <= Math.Min(rows - 1, by + 1); y++)
                for (int x = Math.Max(0, bx - 1); x <= Math.Min(_blocksX - 1, bx + 1); x++)
                {
                    int b = y * _blocksX + x;
                    _topIntensity[b] = Math.Max(_topIntensity[b], f.Intensity[k]);
                    _topFlame[b] = Math.Max(_topFlame[b], f.FlameHeight[k]);
                }
        }
        for (int b = 0; b < _reach.Length; b++)
        {
            if (!(_topFlame[b] > 0)) continue;
            double r = 0.5 * _g.CellSize;
            while (r < far && CanDry(r, FsConv.D(_topFlame[b]), FsConv.D(_topIntensity[b]), LeafParams.ReachAir)) r += 0.5 * _g.CellSize;
            _reach[b] = r;
        }
    }

    /// <summary>Height of the leaves that the cell shows (trees, else shrubs, else grass) and the wind reduction factor.</summary>
    void Plants(int k, out double leafHeight, out double wrf)
    {
        var type = (FuelType)_fuel.Type[k];
        float tree = _fuel.CanopyHeight[k], cover = _fuel.CanopyCover[k], shrub = _fuel.ElevatedHeight[k], low = _fuel.NearSurfaceHeight[k];
        float reduction = _fuel.Wrf is { } w ? w[k] : float.NaN;
        double ho = FsConv.D(tree), co = FsConv.D(cover), el = FsConv.D(shrub), ns = FsConv.D(low);
        wrf = FsConv.D(reduction);
        if (!float.IsFinite(tree + cover + shrub + low + reduction))
        {
            // At least one is "the value of the fuel type": the full lookup, which is slower.
            CellFuelParams c = FuelMapExt.FuelParamsInto(_fuel, k, _cell);
            (ho, co, el, ns, wrf) = (c.HO, c.Cover, c.HEl, c.HNs, c.Wrf);
        }
        if (!(wrf > 0)) wrf = 1;
        bool trees = ho > 0 && co > 0 && type is not (FuelType.Heath or FuelType.AlpineHeathGrass or FuelType.Grassland);
        leafHeight = trees ? LeafParams.TreeLevel * ho : LeafParams.LowLevel * (el > 0 ? el : ns);
    }

    static double Slope(double before, double here, double after) =>
        before < after ? (before < here ? here - before : 0) : (after < here ? after - here : 0);

    /// <summary>The burning cell with the highest intensity in the 3 by 3 cells around the nearest point of the front, or -1.</summary>
    int Burning(FireField f, float[] heat, int ci, int cj)
    {
        int best = -1;
        float top = 0;
        for (int j = Math.Max(0, cj - 1); j <= Math.Min(_g.Ny - 1, cj + 1); j++)
            for (int i = Math.Max(0, ci - 1); i <= Math.Min(_g.Nx - 1, ci + 1); i++)
            {
                int k = j * _g.Nx + i;
                if (f.BurnState[k] != (byte)BurnState.Burning || !(f.Intensity[k] > top) || !(heat[k] > 0)) continue;
                top = f.Intensity[k];
                best = k;
            }
        return best;
    }
}
