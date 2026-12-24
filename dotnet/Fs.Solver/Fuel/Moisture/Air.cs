// src/fuel/moisture/air.ts: air temperature and dew point of each cell (lapse rate, cold pool).
namespace Fs.Solver.Fuel.Moisture;

public sealed class AirForcing
{
    public required double TS { get; set; }
    public required double TdS { get; set; }
    public required double ZS { get; set; }
    public required double Lapse { get; set; }
    public required double DTheta { get; set; }
    public required double HInv { get; set; }
    public required double DewLapse { get; set; }
}

public static class Air
{
    public static double LapseRate(double sunElevDeg, double reliefM, double? blhM, MoistureParams? p = null) => throw new NotImplementedException();
    public static void CellAir(AirForcing f, double z, double hav, double[] @out) => throw new NotImplementedException();
    public static double ColdPoolTerm(AirForcing f, double z, double hav) => throw new NotImplementedException();
    public static bool IsThermalBelt(double hav, double hInv, double halfWidth = 75) => throw new NotImplementedException();
    public static double MedianOf(float[] a) => throw new NotImplementedException();
    public static double MedianOf(double[] a) => throw new NotImplementedException();
}
