// Reads the simulated air of one snapshot at any place, the way the engine and src/render/atmosphereSampler.ts do: the four
// columns around the point, each in its own height coordinate, then blended. New in .NET; used by FrontSection and RunComparison.
namespace Fs.App.Analysis;

public sealed class AirSampler
{
    private readonly AtmosphereView _air;
    private readonly GridSpec _g;
    private readonly int _plane;
    private readonly bool _terrainFollowing;
    private readonly double _inverseTop;
    private readonly int[] _low = new int[4];
    private readonly double[] _weight = new double[4];
    private readonly double[] _up = new double[4];
    private readonly int[] _column = new int[4];

    private AirSampler(AtmosphereView air)
    {
        (_air, _g) = (air, air.Grid);
        _plane = _g.Nx * _g.Ny;
        _terrainFollowing = air.Layout == AirLayout.TerrainFollowing;
        _inverseTop = _terrainFollowing && air.TopM is > 0 ? 1 / air.TopM.Value : 0;
        Base = air.BaseM ?? 0;
        HasSmoke = air.Smoke.Length >= _plane * air.Nz;
        HasWarmth = air.ThetaAnomaly.Length >= _plane * air.Nz;
    }

    /// <summary>Height above sea level of the lowest ground of the model (m).</summary>
    public double Base { get; }
    public bool HasSmoke { get; }
    public bool HasWarmth { get; }

    /// <summary>null when the snapshot holds no three-dimensional wind.</summary>
    public static AirSampler? Of(AtmosphereView? air)
    {
        if (air is null || air.Nz < 2 || air.Grid.Nx < 2 || air.Grid.Ny < 2) return null;
        var n = air.Grid.Nx * air.Grid.Ny * air.Nz;
        return air.U.Length >= n && air.V.Length >= n && air.W.Length >= n && air.TerrainHeight.Length >= air.Grid.Nx * air.Grid.Ny ? new AirSampler(air) : null;
    }

    /// <summary>The place lies between the middles of the outer cells: beyond them the model says nothing.</summary>
    public bool Contains(double x, double y) =>
        x >= _g.X0 && y >= _g.Y0 && x <= _g.X0 + (_g.Nx - 1) * _g.CellSize && y <= _g.Y0 + (_g.Ny - 1) * _g.CellSize;

    /// <summary>The model's ground, smoother than the real one (m above sea level).</summary>
    public double Ground(double x, double y)
    {
        Columns(x, y);
        var h = 0.0;
        for (var q = 0; q < 4; q++) h += _weight[q] * _air.TerrainHeight[_column[q]];
        return Base + h;
    }

    /// <summary>Wind to the east, to the north and up (m/s), extra warmth (K) and smoke, at a height above sea level.</summary>
    public (double U, double V, double W, double Warmth, double Smoke) At(double x, double y, double z)
    {
        Columns(x, y);
        var levels = _air.Levels;
        for (var q = 0; q < 4; q++)
        {
            double h = _air.TerrainHeight[_column[q]];
            var height = _terrainFollowing ? (z - Base - h) / (1 - h * _inverseTop) : z - Base;
            var k = 0;
            while (k < _air.Nz - 2 && levels[k + 1] <= height) k++;
            _low[q] = k * _plane + _column[q];
            _up[q] = Math.Clamp((height - levels[k]) / (levels[k + 1] - levels[k]), 0, 1);
        }

        return (Blend(_air.U), Blend(_air.V), Blend(_air.W), HasWarmth ? Blend(_air.ThetaAnomaly) : 0, HasSmoke ? Blend(_air.Smoke) : 0);
    }

    private double Blend(float[] field)
    {
        var sum = 0.0;
        for (var q = 0; q < 4; q++)
        {
            double low = field[_low[q]];
            sum += _weight[q] * (low + (field[_low[q] + _plane] - low) * _up[q]);
        }

        return sum;
    }

    private void Columns(double x, double y)
    {
        var fx = Math.Clamp((x - _g.X0) / _g.CellSize, 0, _g.Nx - 1);
        var fy = Math.Clamp((y - _g.Y0) / _g.CellSize, 0, _g.Ny - 1);
        var i = Math.Min((int)fx, _g.Nx - 2);
        var j = Math.Min((int)fy, _g.Ny - 2);
        var (tx, ty) = (fx - i, fy - j);
        for (var q = 0; q < 4; q++)
        {
            _column[q] = (j + (q >> 1)) * _g.Nx + i + (q & 1);
            _weight[q] = ((q & 1) == 1 ? tx : 1 - tx) * ((q >> 1) == 1 ? ty : 1 - ty);
        }
    }
}
