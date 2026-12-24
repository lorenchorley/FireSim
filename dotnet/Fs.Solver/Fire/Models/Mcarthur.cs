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
    public static double Ffdi(double tC, double rh, double u10kmh, double df) => throw new NotImplementedException();
    public static Mk5Result Mk5(double ffdiValue, double wTha) => throw new NotImplementedException();
    public static string LegacyFfdiRating(double ffdiValue) => throw new NotImplementedException();
}
