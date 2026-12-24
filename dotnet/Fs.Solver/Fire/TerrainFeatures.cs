// src/fire/terrainFeatures.ts: drainage, gullies, saddles, ridges, cliffs and crests of the terrain.
// The functions are statics of TerrainFeaturesExt (a class named TerrainFeatures would hide Core.TerrainFeatures).
using Fs.Solver.Terrain;

namespace Fs.Solver.Fire;

using Terrain = Fs.Solver.Core.Terrain;

public static class TerrainFeatureParams
{
    public const double DrainageMinAreaM2 = 50000;
    public const double FillEpsilonM = 0.0001;
    public const double AxisHalfSpanM = 90;
    public const double SlopeScaleM = 30;
    public const double PathFlatDeg = 4;
    public const double PathWindowM = 90;

    public static class Trench
    {
        public const double StepM = 10, HalfWidthM = 150, SlopeLoDeg = 10, SlopeSpanDeg = 10, RiseLoM = 10, RiseSpanM = 20, WallInfluenceM = 60, BaseMinT = 0.3;
    }

    public static class Saddle
    {
        public const double MaxSlopeDeg = 10, MinRelPos = 0.6, MinCurvatureFactor = 2;
    }

    public static class Ridge
    {
        public const double MinRelPos = 0.9;
    }

    public static class Cliff
    {
        public const double MinFraction = 0.3, P90SlopeDeg = 60, SubCellCliffDeg = 60;
    }

    public static class NarrowValley
    {
        public const double MaxFloorWidthM = 200, MinWallSlopeDeg = 15, SearchM = 300, FootRiseM = 10;
    }

    public static class Crest
    {
        public const double StepM = 30, MaxDistM = 600, SectorDeg = 22.5;
    }
}

public sealed class TerrainFeaturesData
{
    public required float[] FlowAcc { get; set; }
    public required byte[] Drainage { get; set; }
    public required float[] Trench { get; set; }
    public required float[] GullyAxis { get; set; }
    public required int[] GullyBase { get; set; }
    public required byte[] Saddle { get; set; }
    public required byte[] Ridge { get; set; }
    public required byte[] Cliff { get; set; }
    public float[]? Rock { get; set; }
    public byte[]? Chute { get; set; }
    public required byte[] NarrowValley { get; set; }
    public required float[] Slope30 { get; set; }
    public required float[] ValleyDrop { get; set; }
    public required float[] CrestRise { get; set; }
    public required float[] CrestDist { get; set; }
    public required int[] Receiver { get; set; }
    public required int[] Ascent { get; set; }
}

/// <summary>The crest answers of one wind sector.</summary>
public sealed class CrestSectorMaps
{
    public required double SectorFromDeg { get; set; }
    public required float[] D { get; set; }
    public required float[] ZCrest { get; set; }
    public required float[] Relief { get; set; }
    public required int[] KCrest { get; set; }
}

public sealed class TerrainFeaturesExt : TerrainFeatures
{
    public required int[] Receiver { get; init; }
    public required int[] Ascent { get; init; }
    public bool CrestInto(int k, double windFromDeg, CrestInfo @out) => throw new NotImplementedException();
    public CrestSectorMaps CrestSector(double windFromDeg) => throw new NotImplementedException();
    public TerrainFeaturesData Data() => throw new NotImplementedException();

    public static double[] PriorityFloodFill(GridSpec g, float[] z, double eps = TerrainFeatureParams.FillEpsilonM) => throw new NotImplementedException();
    public static double[] PriorityFloodFill(GridSpec g, double[] z, double eps = TerrainFeatureParams.FillEpsilonM) => throw new NotImplementedException();
    public static int[] D8Receivers(GridSpec g, float[] zf) => throw new NotImplementedException();
    public static int[] D8Receivers(GridSpec g, double[] zf) => throw new NotImplementedException();
    public static (float[] Acc, int[] Order, int[] MainDonor) FlowAccumulation(GridSpec g, int[] recv) => throw new NotImplementedException();
    public static float[] SlopeAtScale(Terrain terrain, TerrainHiRes? hiRes = null, double scaleM = TerrainFeatureParams.SlopeScaleM) => throw new NotImplementedException();
    public static (float[] SlopeP90Deg, float[] CliffFraction) SubCellSlopeStats(GridSpec fire, TerrainHiRes hiRes, double cliffDeg = TerrainFeatureParams.Cliff.SubCellCliffDeg)
        => throw new NotImplementedException();
    public static TerrainFeaturesExt RestoreTerrainFeatures(TerrainFeaturesData data, Terrain terrain, TerrainDerived derived) => throw new NotImplementedException();
    public static TerrainFeaturesExt ComputeTerrainFeatures(Terrain terrain, TerrainDerived derived, TerrainHiRes? hiRes = null) => throw new NotImplementedException();
}
