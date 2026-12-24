// src/fire/models/spotting.ts: the spotting distance envelope.
namespace Fs.Solver.Fire.Models;

public static class Spotting
{
    public static double SpottingRaw(double rosMh, double u10kmh, double fhsS)
    {
        double u = u10kmh > FireModelParams.Spotting.U10Min ? u10kmh : FireModelParams.Spotting.U10Min;
        double f = fhsS > FireModelParams.Spotting.FhsMin ? fhsS : FireModelParams.Spotting.FhsMin;
        double x = rosMh / FsMath.Pow(u, 0.25);
        if (!(x > 0)) return FireModelParams.Spotting.ShortRange;
        return Math.Abs(176.969 * FsMath.Atan(f) * Math.Sqrt(x) + (1568800 / f) * FsMath.Pow(x, -1.5) - 3015.09);
    }

    public static double SpottingEnvelope(double rosMh, double u10kmh, double fhsS)
    {
        if (!(rosMh >= FireModelParams.Spotting.RosMin)) return FireModelParams.Spotting.ShortRange;
        double s1000 = SpottingRaw(FireModelParams.Spotting.RosFit, u10kmh, fhsS);
        if (rosMh < FireModelParams.Spotting.RosFit)
            return FireModelParams.Spotting.ShortRange
                + ((s1000 - FireModelParams.Spotting.ShortRange) * (rosMh - FireModelParams.Spotting.RosMin)) / (FireModelParams.Spotting.RosFit - FireModelParams.Spotting.RosMin);
        double s = SpottingRaw(rosMh, u10kmh, fhsS);
        return s > s1000 ? s : s1000;
    }
}
