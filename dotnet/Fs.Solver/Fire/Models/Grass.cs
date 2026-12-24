// src/fire/models/grass.ts: the grassland rate of spread.
namespace Fs.Solver.Fire.Models;

public static class Grass
{
    public static double GrassPhiM(double mPct, double u10) => throw new NotImplementedException();
    public static double GrassPhiC(double curingPct) => throw new NotImplementedException();
    public static GrassState GrassStateFromLoad(double lTha) => throw new NotImplementedException();
    public static double GrassWindRate(double u10, GrassState state, bool fbitgLowWind = false) => throw new NotImplementedException();
    public static double GrassRos(double u10, double mPct, double curingPct, GrassState state, double waf, bool fbitgLowWind = false) => throw new NotImplementedException();
}
