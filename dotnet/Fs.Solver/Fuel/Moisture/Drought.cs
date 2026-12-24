// src/fuel/moisture/drought.ts: KBDI and the drought factor.
namespace Fs.Solver.Fuel.Moisture;

public sealed class DroughtState
{
    public required double Kbdi { get; set; }
    public required double Df { get; set; }
    public required double[] KbdiDaily { get; set; }
    public required double AnnualRainfall { get; set; }
    public required string[] Warnings { get; set; }
}

public static class Drought
{
    public const double KbdiMax = 203.2;
    /// <summary>Interception removed once per rain spell (mm).</summary>
    public const double KbdiSpellInterception = 5;
    /// <summary>No evapotranspiration when Tmax is below this.</summary>
    public const double KbdiColdDayC = 10;

    /// <summary>Daily KBDI increment (mm) at KBDI k, daily max temperature (°C), annual rainfall (mm).</summary>
    public static double KbdiIncrement(double k, double tMaxC, double annualRainMm)
    {
        if (!(tMaxC >= KbdiColdDayC)) return 0;
        double et = (1e-3 * (KbdiMax - k) * (0.968 * FsMath.Exp(0.0875 * tMaxC + 1.5552) - 8.3)) / (1 + 10.88 * FsMath.Exp(-0.001736 * annualRainMm));
        return et > 0 ? et : 0;
    }

    /// <summary>One KBDI pass from <paramref name="k0"/>: the value at the end of each day.</summary>
    public static double[] KbdiPass(IReadOnlyList<DailyWeather> daily, double annualRainMm, double k0 = 0)
    {
        var @out = new double[daily.Count];
        double k = Math.Min(KbdiMax, Math.Max(0, k0));
        double removed = 0; // interception already removed in the current spell
        for (int i = 0; i < daily.Count; i++)
        {
            DailyWeather d = daily[i];
            k = Math.Min(KbdiMax, k + KbdiIncrement(k, d.TMax, annualRainMm));
            double p = double.IsFinite(d.Rain) && d.Rain > 0 ? d.Rain : 0;
            if (p > 0)
            {
                double rem = Math.Min(p, Math.Max(0, KbdiSpellInterception - removed));
                removed += rem;
                k = Math.Max(0, k - (p - rem));
            }
            else removed = 0;
            @out[i] = k;
        }
        return @out;
    }

    /// <summary>KBDI per day after the two-pass cyclic spin-up (pass-2 values).</summary>
    public static double[] KbdiSeries(IReadOnlyList<DailyWeather> daily, double annualRainfall)
    {
        if (daily.Count == 0) return [];
        double[] p1 = KbdiPass(daily, annualRainfall, 0);
        return KbdiPass(daily, annualRainfall, p1[^1]);
    }

    /// <summary>Finkele (2006) limit on the rain-recency factor x at KBDI k.</summary>
    public static double DroughtXLimit(double k) => k < 20 ? 1 / (1 + 0.1135 * k) : 75 / (270.525 - 1.267 * k);

    /// <summary>Griffiths drought factor from KBDI and a (limited) rain-recency factor x.</summary>
    public static double DroughtFactorFromX(double k, double x)
    {
        double df = (10.5 * (1 - FsMath.Exp(-(k + 30) / 40)) * (41 * x * x + x)) / (40 * x * x + x + 1);
        return Math.Min(10, df);
    }

    /// <summary>
    /// Rain-recency factor x (before the Finkele limit) from daily rain, the last entry being the most recent day,
    /// whose N is <paramref name="nLast"/>.
    /// </summary>
    public static double RainRecencyX(IReadOnlyList<double> rain, int nLast = 1)
    {
        double x = 1;
        int n = rain.Count;
        int i = 0;
        while (i < n)
        {
            if (rain[i] > 2)
            {
                double p = 0;
                int wet = i;
                int j = i;
                for (; j < n && rain[j] > 2; j++)
                {
                    p += rain[j];
                    if (rain[j] > rain[wet]) wet = j;
                }
                double nDays = n - 1 - wet + nLast;
                if (nDays < 0.8) nDays = 0.8;
                double n13 = FsMath.Pow(nDays, 1.3);
                double xe = n13 / (n13 + p - 2);
                if (xe < x) x = xe;
                i = j;
            }
            else i++;
        }
        return x;
    }

    /// <summary>Drought factor (0–10) from yesterday's KBDI and the last 20 days of rain.</summary>
    public static double DroughtFactor(double kbdi, IReadOnlyList<double> rainLast20, double? rainTodayMm = null)
    {
        var rain = new List<double>(21);
        for (int i = Math.Max(0, rainLast20.Count - 20); i < rainLast20.Count; i++)
        {
            double v = rainLast20[i];
            rain.Add(double.IsFinite(v) && v > 0 ? v : 0);
        }
        int nLast = 1;
        if (rainTodayMm is double today && double.IsFinite(today) && today > 0)
        {
            rain.Add(today);
            nLast = 0; // today's wettest day: N = 0, then 0.8
        }
        double x = Math.Min(Math.Min(1, RainRecencyX(rain, nLast)), DroughtXLimit(kbdi));
        return DroughtFactorFromX(kbdi, x);
    }

    /// <summary>Noble et al. (1980) drought factor, kept for comparison only.</summary>
    public static double DroughtFactorNoble(double kbdi, double daysSinceRain, double lastRainMm)
    {
        double n = Math.Max(0, daysSinceRain) + 1;
        double n15 = FsMath.Pow(n, 1.5);
        double df = (0.191 * (kbdi + 104) * n15) / (3.52 * n15 + Math.Max(0, lastRainMm) - 1);
        return Math.Min(10, Math.Max(0, df));
    }

    /// <summary>KBDI consistent with a user-entered DF and no recent rain (spec §11.5).</summary>
    public static double KbdiFromDf(double df)
    {
        static double F(double k) => DroughtFactorFromX(k, Math.Min(1, DroughtXLimit(k)));
        if (!(df > F(0))) return 0;
        double target = Math.Min(df, 10);
        const double step = 0.5;
        double lo = 0;
        double hi = -1;
        for (double k = step; k <= KbdiMax + 1e-9; k += step)
        {
            if (F(k) >= target)
            {
                hi = k;
                break;
            }
            lo = k;
        }
        if (hi < 0) return KbdiMax;
        for (int it = 0; it < 50; it++)
        {
            double mid = 0.5 * (lo + hi);
            if (F(mid) >= target) hi = mid;
            else lo = mid;
        }
        return hi;
    }

    /// <summary>KBDI and DF for a scenario from its daily history (365 days ending yesterday).</summary>
    public static DroughtState DroughtState(IReadOnlyList<DailyWeather>? daily, double? annualRainfall = null, double? rainTodayMm = null)
    {
        var warnings = new List<string>();
        if (daily == null || daily.Count == 0)
        {
            warnings.Add("No daily rainfall history: drought factor 7 and KBDI 60 assumed.");
            return new DroughtState { Kbdi = 60, Df = 7, KbdiDaily = [], AnnualRainfall = annualRainfall ?? double.NaN, Warnings = [.. warnings] };
        }
        double r;
        if (annualRainfall is double given && given > 0) r = given;
        else
        {
            double tot = 0;
            foreach (DailyWeather d in daily) tot += double.IsFinite(d.Rain) && d.Rain > 0 ? d.Rain : 0;
            r = (1.25 * tot * 365) / Math.Max(365, daily.Count);
            // r.toFixed(0): halves go up.
            warnings.Add($"Annual rainfall unknown: using 1.25 × the last {daily.Count} days ({JsText.Number(FsConv.Round(r))} mm).");
        }
        if (daily.Count < 300) warnings.Add($"Only {daily.Count} days of rainfall history: KBDI may under-read.");
        double[] kbdiDaily = KbdiSeries(daily, r);
        double kbdi = kbdiDaily[^1];
        var last20 = new List<double>(20);
        for (int i = Math.Max(0, daily.Count - 20); i < daily.Count; i++) last20.Add(daily[i].Rain);
        double df = DroughtFactor(kbdi, last20, rainTodayMm);
        return new DroughtState { Kbdi = kbdi, Df = df, KbdiDaily = kbdiDaily, AnnualRainfall = r, Warnings = [.. warnings] };
    }
}
