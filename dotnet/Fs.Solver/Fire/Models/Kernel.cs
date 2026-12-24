// src/fire/models/kernel.ts: the head rate of spread and intensity of one cell, without allocation.
namespace Fs.Solver.Fire.Models;

public sealed class HeadKernelOut
{
    public double R0;
    public double Rw;
    public double P2;
    public double P3;
    public double Phase;
    public double Fme;
    public double Fa;
    public double Valid;
    public double Invalid;
    public double Cfb;
    public double RSurf;
}

public static class KernelInvalid
{
    public const int Wind = 1;
    public const int Moisture = 2;
    public const int Wrf = 4;
    public const int Curing = 8;
}

public sealed class IntensityOut
{
    public double W;
    public double Intensity;
    public double FlameHeight;
    public double CrownShare;
    public double Cfb;
}

public sealed class KernelCellCache
{
    public required CellFuelParams[] Params { get; init; }
    public required byte[] Fast { get; init; }
    public required double[] Fl { get; init; }
    public required double[] LnFl { get; init; }
    public required double[] LnHu { get; init; }
    public required double[] LnWrf { get; init; }
    public required double[] Wrf { get; init; }
    public required byte[] Wet { get; init; }
}

public static class Kernel
{
    public static HeadKernelOut CreateHeadKernelOut() => throw new NotImplementedException();
    public static void HeadRosKernel(CellFuelParams p, double u10kmh, double mPct, double fa, HeadKernelOut @out, double? df = null) => throw new NotImplementedException();
    public static IntensityOut CreateIntensityOut() => throw new NotImplementedException();
    public static void IntensityKernel(CellFuelParams p, double rosMh, double fa, IntensityOut @out, double? df = null, double rSurfFraction = 1) => throw new NotImplementedException();
    public static KernelCellCache BuildKernelCache(CellFuelParams[] @params) => throw new NotImplementedException();
    public static void RefreshKernelCache(KernelCellCache c, int k, CellFuelParams p) => throw new NotImplementedException();
    public static void HeadRosKernelCached(KernelCellCache c, int k, double u10kmh, double mPct, double fa, HeadKernelOut @out, double? df = null) => throw new NotImplementedException();
}
