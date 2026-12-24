// src/terrain/analysis.ts: slopes, curvature, landforms and relief of the terrain.
namespace Fs.Solver.Terrain;

using Terrain = Fs.Solver.Core.Terrain;

public sealed class LandformThresholds
{
    public required double CliffSlopeDeg { get; set; }
    public required double FlatSlopeDeg { get; set; }
    public required double RidgeMaxSlopeDeg { get; set; }
    public required double SpurMinSlopeDeg { get; set; }
    public required double GullyMinSlopeDeg { get; set; }
    public required double ValleyFloorMaxSlopeDeg { get; set; }
    public required double CriticalMaxSlopeDeg { get; set; }
    public required double TpiSdFactor { get; set; }
    public required double TpiMin { get; set; }
    public required double TpiMax { get; set; }
    public required double TpiSmallSdFactor { get; set; }
    public required double TpiSmallMin { get; set; }
    public required double TpiSmallMax { get; set; }
    public required double Curvature { get; set; }
    public required double CriticalCurvature { get; set; }
    public required double CriticalRadiusM { get; set; }
    public required double LowerSlopeRelPos { get; set; }
    public required double UpperSlopeRelPos { get; set; }
    /// <summary>Set in <see cref="TerrainDerived.Thresholds"/> only.</summary>
    public double? TpiUnit { get; set; }
    public double? TpiSmallUnit { get; set; }
    public LandformThresholds Copy() => (LandformThresholds)MemberwiseClone();
}

public sealed class BuildTerrainOptions
{
    /// <summary><c>Partial&lt;LandformThresholds&gt;</c>: changes a copy of the defaults.</summary>
    public Action<LandformThresholds>? Thresholds { get; set; }
}

public sealed class TerrainDerived
{
    public required float[] TpiSmall { get; set; }
    public required float[] PlanCurvature { get; set; }
    public required float[] ProfileCurvature { get; set; }
    public required float[] Hxx { get; set; }
    public required float[] Hyy { get; set; }
    public required float[] Hxy { get; set; }
    public required float[] RelPos { get; set; }
    public required float[] LocalRelief { get; set; }
    public required float[] HeightAboveValley { get; set; }
    public required LandformThresholds Thresholds { get; set; }
}

public sealed class HessianInfo
{
    public required double LambdaMax { get; set; }
    public required double LambdaMin { get; set; }
    public required double AcrossValleyAzimuth { get; set; }
}

public enum ReliefClass
{
    [Wire("flat")] Flat,
    [Wire("undulating")] Undulating,
    [Wire("hilly")] Hilly,
    [Wire("mountainous")] Mountainous,
}

public sealed class ReliefStats
{
    public required double MinElevation { get; set; }
    public required double MaxElevation { get; set; }
    public required double Relief { get; set; }
    public required double MeanElevation { get; set; }
    public required double StdElevation { get; set; }
    public required double MeanSlopeDeg { get; set; }
    public required double MedianSlopeDeg { get; set; }
    public required double P90SlopeDeg { get; set; }
    public required double MaxSlopeDeg { get; set; }
    public required double FractionSteep20 { get; set; }
    public required double FractionSteep30 { get; set; }
    public required double MedianLocalRelief { get; set; }
    public required ReliefClass ReliefClass { get; set; }
    public required double MeanTRI { get; set; }
    public required double[] LandformFractions { get; set; }
}

public static class Analysis
{
    public const double FlatSlopeDeg = 0.5;
    public const double TpiRadiusM = 300;
    public const double TpiSmallRadiusM = 100;
    public const double CurvatureSmoothRadiusM = 50;
    public const double CriticalPointSmoothRadiusM = 150;
    public const double RelativePositionRadiusM = 1000;
    public static LandformThresholds DefaultLandformThresholds => throw new NotImplementedException();
    /// <summary>LANDFORM_NAMES, indexed by <see cref="Landform"/>.</summary>
    public static IReadOnlyList<string> LandformNames => throw new NotImplementedException();

    public static (float[] Min, float[] Max) SlidingMinMax(GridSpec g, float[] f, int r) => throw new NotImplementedException();
    public static (float[] Min, float[] Max) SlidingMinMax(GridSpec g, double[] f, int r) => throw new NotImplementedException();
    public static Terrain BuildTerrain(GridSpec grid, float[] elevation, string source, BuildTerrainOptions? opts = null) => throw new NotImplementedException();
    public static TerrainDerived TerrainDerived(Terrain terrain) => throw new NotImplementedException();
    public static double DirectionalSlopeDeg(Terrain terrain, int k, double azimuthDeg) => throw new NotImplementedException();
    public static double UpslopeAzimuth(Terrain terrain, int k) => throw new NotImplementedException();
    public static HessianInfo HessianAt(Terrain terrain, int k) => throw new NotImplementedException();
    public static double ValleyAxisAzimuth(Terrain terrain, int k) => throw new NotImplementedException();
    public static double DownValleyAzimuth(Terrain terrain, int k) => throw new NotImplementedException();
    public static float[] WindShelter(Terrain terrain, double windFromDeg, double maxDistM = 300) => throw new NotImplementedException();
    public static string CompassPoint(double azimuthDeg) => throw new NotImplementedException();
    public static string AspectName(double aspectDeg) => throw new NotImplementedException();
    public static ReliefStats ReliefStats(Terrain terrain) => throw new NotImplementedException();
}
