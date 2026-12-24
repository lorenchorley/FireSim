// src/fuel/fuelMap.ts: builds the fuel map and reads the fuel of a cell.
// The functions are statics of FuelMapExt (a class named FuelMap would hide Core.FuelMap).
using Fs.Solver.Terrain;

namespace Fs.Solver.Fuel;

using Terrain = Fs.Solver.Core.Terrain;

public sealed class CanopyRaster
{
    public required float[] Height { get; set; }
    public required float[] Cover { get; set; }
    public required byte[] Valid { get; set; }
}

public sealed class BuildFuelArgs
{
    public required Terrain Terrain { get; set; }
    public required TerrainDerived Derived { get; set; }
    public required byte[] ClassId { get; set; }
    public HistoryRaster? History { get; set; }
    public CanopyRaster? Canopy { get; set; }
    public required double T0 { get; set; }
    public required double DroughtFactor { get; set; }
    public required double Kbdi { get; set; }
    public required int Month { get; set; }
    public Action<FuelParams>? Params { get; set; }
    public byte[]? MinorityWet { get; set; }
    public byte[]? Severity { get; set; }
    public string[]? Sources { get; set; }
}

public sealed class FuelBuildContext
{
    public required double T0 { get; set; }
    public required double DroughtFactor { get; set; }
    public required double Kbdi { get; set; }
    public required int Month { get; set; }
    /// <summary>Not carried by the codec (a delegate).</summary>
    [WireIgnore] public Action<FuelParams>? Params { get; set; }
}

public sealed class CellWriteEnv
{
    public required FuelParams P { get; set; }
    public required double T0 { get; set; }
    public required double DroughtFactor { get; set; }
    public required double Kbdi { get; set; }
    public required int Month { get; set; }
    public required FuelState State { get; set; }
}

/// <summary>The arrays <c>ensureFuelArrays</c> guarantees.</summary>
public sealed class FuelArrays
{
    public required byte[] FuelClass { get; set; }
    public required float[] Wrf { get; set; }
    public required float[] CanopyLoad { get; set; }
    public required float[] CanopyHeightEff { get; set; }
    public required ushort[] Flags { get; set; }
    public required float[] MoistureOffset { get; set; }
    public required byte[] FireCount30 { get; set; }
    public required byte[] FireCountTfi { get; set; }
}

public sealed class FuelMapExt : FuelMap
{
    public float[]? FaBlendW { get; set; }
    public byte[]? CellContext { get; set; }
    public double[]? SyntheticBurnTime { get; set; }
    public byte[]? Severity { get; set; }
    public FuelBuildContext? BuildContext { get; set; }

    public const int CtxChmValid = 1;
    public const int CtxRidge = 2;
    public const int CtxHighElev = 4;
    public const int CtxCliff = 8;
    public const int CtxInferred = 16;
    public const int CtxMinorityWet = 32;

    public static GrassState GrassStateFromLoad(double lg) => throw new NotImplementedException();
    public static double ClassMoistureOffset(ResolvedFuelClass cls, double kbdi) => throw new NotImplementedException();
    public static double CuringFor(ResolvedFuelClass cls, int month, bool highElev, double df, FuelParams P) => throw new NotImplementedException();
    public static double CanopyHeightEffFor(ResolvedFuelClass cls, bool chmValid, double chmHeight, bool underWoodland, FuelParams P) => throw new NotImplementedException();
    public static FuelArrays EnsureFuelArrays(FuelMapExt f) => throw new NotImplementedException();
    public static void WriteCell(FuelMapExt f, int k, int classId, CellHistory h, CellWriteEnv env, bool inferred, bool reuseState = false) => throw new NotImplementedException();
    public static CellHistory CellHistoryFor(FuelMapExt f, FuelHistoryCompact? history, int k, CellHistory @out) => throw new NotImplementedException();
    public static double FaBlendWeight(double tpiSmall, double aspectDeg, FuelParams? P = null) => throw new NotImplementedException();
    public static FuelMap BuildFuelMap(BuildFuelArgs args) => throw new NotImplementedException();
    public static CellFuelParams MakeCellFuelParams() => throw new NotImplementedException();
    public static CellFuelParams FuelParamsInto(FuelMap fuel, int k, CellFuelParams @out, Action<FuelParams>? @params = null) => throw new NotImplementedException();
    public static CellFuelParams FuelParamsAt(FuelMap fuel, int k) => throw new NotImplementedException();
    public static string FuelSummary(FuelMap fuel, int k) => throw new NotImplementedException();
    public static T CloneFuelMap<T>(T f) where T : FuelMap => throw new NotImplementedException();
}
