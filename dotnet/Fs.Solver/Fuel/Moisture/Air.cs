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
    public static double LapseRate(double sunElevDeg, double reliefM, double? blhM, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        double blh = blhM is { } b && double.IsFinite(b) ? b : p.BlhDefault;
        double relief = Math.Max(1, reliefM);
        double sunW = Units.Smoothstep(p.LapseSunLoDeg, p.LapseSunHiDeg, sunElevDeg);
        if (sunW == 0) return p.LapseNight;
        return p.LapseNight + (p.LapseDay - p.LapseNight) * sunW * Units.Smoothstep(p.LapseBlhLo * relief, p.LapseBlhHi * relief, blh);
    }

    public static void CellAir(AirForcing f, double z, double hav, double[] @out)
    {
        double zq = z;
        double pool = 0;
        if (f.DTheta > 0 && f.HInv > 0 && hav < f.HInv)
        {
            double h = hav > 0 ? hav : 0;
            double sn = Math.Min(1, f.DTheta / Physics.StableNightParams.SnScaleK);
            zq = z + sn * (f.HInv - h);
            pool = f.DTheta * (1 - h / f.HInv);
        }
        double dz = (zq - f.ZS) / 1000;
        double t = f.TS - f.Lapse * dz - pool;
        double td = f.TdS - f.DewLapse * dz;
        @out[0] = t;
        @out[1] = td < t ? td : t;
    }

    public static double ColdPoolTerm(AirForcing f, double z, double hav)
    {
        double[] o = [0, 0];
        CellAir(f, z, hav, o);
        return o[0] - (f.TS - (f.Lapse * (z - f.ZS)) / 1000);
    }

    public static bool IsThermalBelt(double hav, double hInv, double halfWidth = 75) => Math.Abs(hav - hInv) <= halfWidth;

    public static double MedianOf(float[] a)
    {
        var v = new long[a.Length];
        int n = 0;
        for (int i = 0; i < a.Length; i++)
        {
            double x = a[i];
            if (double.IsFinite(x)) v[n++] = SortKey(x);
        }
        return Median(v, n);
    }

    public static double MedianOf(double[] a)
    {
        var v = new long[a.Length];
        int n = 0;
        foreach (double x in a)
        {
            if (double.IsFinite(x)) v[n++] = SortKey(x);
        }
        return Median(v, n);
    }

    // The order of a sorted typed array: -0 before +0. The same mapping turns the key back into the value.
    static long SortKey(double x)
    {
        long bits = BitConverter.DoubleToInt64Bits(x);
        return bits ^ ((bits >> 63) & long.MaxValue);
    }

    static double FromKey(long k) => BitConverter.Int64BitsToDouble(k ^ ((k >> 63) & long.MaxValue));

    static double Median(long[] v, int n)
    {
        if (n == 0) return 0;
        Array.Sort(v, 0, n);
        int m = n >> 1;
        return n % 2 != 0 ? FromKey(v[m]) : 0.5 * (FromKey(v[m - 1]) + FromKey(v[m]));
    }
}
