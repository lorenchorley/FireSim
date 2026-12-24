// src/atmosphere/surface.ts: surface heat budget and slope flows.
namespace Fs.Solver.Atmosphere;

public static class Surface
{
    public static double NetRadiation(double qsw, double albedo, double tK, double cloud) => throw new NotImplementedException();
    public static double SensibleHeatFlux(double qsw, double albedo, double tK, double cloud, double kbdi) => throw new NotImplementedException();
    public static double AnabaticSpeed(double qh, double dzUp, double rho, double tK) => throw new NotImplementedException();
    public static double KatabaticSpeed(double qh, double dzDown, double L, double sinA, double rho, double tK) => throw new NotImplementedException();
    public static double ExpLayerFraction(double z0, double z1, double alpha) => throw new NotImplementedException();
    public static double CrownLayerFraction(double z0, double z1, double H, double decay = AtmosParams.CrownDecay) => throw new NotImplementedException();
}
