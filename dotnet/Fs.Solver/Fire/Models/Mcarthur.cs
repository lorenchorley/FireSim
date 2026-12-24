// src/fire/models/mcarthur.ts: McArthur FFDI and Mk5.
namespace Fs.Solver.Fire.Models;

public sealed class Mk5Result
{
    public required double RosMh { get; set; }
    public required double FlameHeight { get; set; }
    public required double SpottingKm { get; set; }
}

public static class Mcarthur
{
    public static double Ffdi(double tC, double rh, double u10kmh, double df)
    {
        if (!(df > 0)) return 0;
        return 2 * FsMath.Exp(-0.45 + 0.987 * FsMath.Log(df) - 0.0345 * rh + 0.0338 * tC + 0.0234 * u10kmh);
    }

    public static Mk5Result Mk5(double ffdiValue, double wTha)
    {
        double r = 0.0012 * ffdiValue * wTha;
        return new Mk5Result
        {
            RosMh = 1000 * r,
            FlameHeight = Math.Max(0, 13 * r + 0.24 * wTha - 2),
            SpottingKm = Math.Max(0, r * (4.17 - 0.033 * wTha) - 0.36),
        };
    }

    public static string LegacyFfdiRating(double ffdiValue)
    {
        if (ffdiValue >= 100) return "Catastrophic";
        if (ffdiValue >= 75) return "Extreme";
        if (ffdiValue >= 50) return "Severe";
        if (ffdiValue >= 25) return "Very High";
        if (ffdiValue >= 12) return "High";
        return "Low–Moderate";
    }
}
