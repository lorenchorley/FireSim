// src/atmosphere/dynamics.ts: the column, advection and diffusion operators of the 3-D air.
// Kernel to call: Fs.Kernel.Air.AirAdvect for Advect.
namespace Fs.Solver.Atmosphere;

public sealed class ColumnMap
{
    public required int PlaneF { get; init; }
    public required int[] C0 { get; init; }
    public required int[] C1 { get; init; }
    public required double[] InvJ2 { get; init; }
}

public static class Dynamics
{
    public static void Collocate(AtmosGrid g, float[] u, float[] v, float[] w, float[] uc, float[] vc, float[] wc, float[]? Ui, float[]? Vi, float[]? Wi, double[]? stats = null)
        => throw new NotImplementedException();
    public static void Displacements(AtmosGrid g, float[] Ui, float[] Vi, float[] Wi, double dt, float[] Dx, float[] Dy, float[] Dz) => throw new NotImplementedException();
    public static void Advect(AtmosGrid g, float[] Dx, float[] Dy, float[] Dz, float[] src, float[] dst, int nxF, int nyF, int nzF, double ox, double oy, double oz, float[]? src2 = null, float[]? dst2 = null)
        => throw new NotImplementedException();
    public static void Smagorinsky(AtmosGrid g, double dt, float[] u, float[] v, float[] w, float[] uc, float[] vc, float[] wc, float[] th, float[] gth, float[] dth, float[] slopeLim, float[] kmh, float[] kmv, float[] khh, float[] khv)
        => throw new NotImplementedException();
    public static void DiffuseH(AtmosGrid g, double dt, float[] K, float[] src, float[] dst, int nxF, int nyF, int nzF, double ox, double oy, double oz) => throw new NotImplementedException();
    public static ColumnMap ColumnMap(AtmosGrid g, int nxF, int nyF, double ox, double oy, double[] Jf) => throw new NotImplementedException();
    public static void DiffuseVLevels(AtmosGrid g, double dt, float[] K, float[] f, ColumnMap map, double[] cp, double[] kw) => throw new NotImplementedException();
    public static void DiffuseVW(AtmosGrid g, double dt, float[] K, float[] w, double[] invJ2, double[] cp) => throw new NotImplementedException();
}
