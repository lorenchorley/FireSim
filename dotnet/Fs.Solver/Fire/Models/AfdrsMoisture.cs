// src/fire/models/afdrsMoisture.ts: the AFDRS moisture provider the fire models call.
namespace Fs.Solver.Fire.Models;

public delegate double AfdrsMoistureFn(MoistureFamily family, double tC, double rh, double lmstHour, int month, double cloudFrac, double rain48, double hoursSinceRain);

public static class AfdrsMoisture
{
    public static void SetAfdrsMoistureProvider(AfdrsMoistureFn? fn) => throw new NotImplementedException();
    public static double AfdrsMoistureFor(MoistureFamily family, double tC, double rh, double lmstHour, int month, double cloudFrac, double rain48, double hoursSinceRain)
        => throw new NotImplementedException();
}
