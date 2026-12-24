// src/fire/models/heath.ts: the heathland rate of spread (2024 refit and v1).
namespace Fs.Solver.Fire.Models;

public static class Heath
{
    public static double HeathWaf(bool underWoodland) => throw new NotImplementedException();
    public static double HeathRefitSI(double u10, double mPct, double hEl, double waf) => throw new NotImplementedException();
    public static double HeathRefitRos(double u10, double mPct, double hEl, double waf) => throw new NotImplementedException();
    public static double HeathV1Damping(double u10, double mPct) => throw new NotImplementedException();
    public static double HeathV1Ros(double u10, double mPct, double hEl, double waf) => throw new NotImplementedException();
    public static double HeathRos(double u10, double mPct, double hEl, double waf, bool v1) => throw new NotImplementedException();
}
