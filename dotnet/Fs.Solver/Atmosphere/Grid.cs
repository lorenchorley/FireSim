// src/atmosphere/grid.ts: the terrain-following grid of the air. The functions are statics of AtmosGrid (a class named Grid would hide Core.Grid).
namespace Fs.Solver.Atmosphere;

using Terrain = Fs.Solver.Core.Terrain;

public class AtmosGridOptions
{
    public double? CellSize { get; set; }
    public int? Levels { get; set; }
    public double? Dz1 { get; set; }
    public double? AtmosTop { get; set; }
}

public sealed class AtmosGrid
{
    public required GridSpec Grid { get; set; }
    public required int Nx { get; set; }
    public required int Ny { get; set; }
    public required int Nz { get; set; }
    public required int Plane { get; set; }
    public required int N { get; set; }
    public required int NU { get; set; }
    public required int NV { get; set; }
    public required int NW { get; set; }
    public required double Dx { get; set; }
    public required double Hp { get; set; }
    public required double ZMin { get; set; }
    public required double ZTop { get; set; }
    public required double Stretch { get; set; }
    public required double Dz1 { get; set; }
    public required double[] Dzeta { get; set; }
    public required double[] ZetaC { get; set; }
    public required double[] ZetaF { get; set; }
    public required double[] DzetaW { get; set; }
    public required double[] Zs { get; set; }
    public required double[] J { get; set; }
    public required double[] Zsx { get; set; }
    public required double[] Zsy { get; set; }
    public required double[] Ju { get; set; }
    public required double[] Jv { get; set; }
    public required float[] HBar { get; set; }
    public required float[] Z0 { get; set; }
    public required float[] Disp { get; set; }
    public required float[] Cd { get; set; }
    public required int NDavies { get; set; }
    public required GridSpec FireGrid { get; set; }
    public required int[] ColOfFire { get; set; }
    public required int[] FireCount { get; set; }
    public required float[] ZFloor { get; set; }
    public required double ZP90 { get; set; }
    public required double Relief { get; set; }
    public required double MaxSlopeDeg { get; set; }
    public required int SmoothingPasses { get; set; }
    public required AtmosTierSettings Tier { get; set; }

    public static double StretchRatio(int levels, double dz1, double Hp) => throw new NotImplementedException();
    public static double AtmosCellSize(double extent, QualityTier tier) => throw new NotImplementedException();
    public static (double Z0, double D, double Cd) CanopyDrag(double hBar, double z1) => throw new NotImplementedException();
    public static AtmosGrid BuildAtmosGrid(Terrain terrain, TerrainHiRes? hiRes, FuelMap? fuel, QualityTier tier, double extent, AtmosGridOptions? opts = null)
        => throw new NotImplementedException();
    public static double AglOf(AtmosGrid g, int c, double zeta) => throw new NotImplementedException();
    public static double LevelFrac(AtmosGrid g, int c, double zAgl) => throw new NotImplementedException();
}
