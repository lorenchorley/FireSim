// src/core/physics.ts: physical constants, moist air, local time and the stable night layer.
namespace Fs.Solver.Core;

/// <summary>The type of STABLE_NIGHT_PARAMS.</summary>
public sealed class StableNightParams
{
    public required double DThetaMax { get; init; }
    public required double HInv { get; init; }
    public required double TauGrowH { get; init; }
    public required double TauDecayH { get; init; }
    public required (double Lo, double Hi) WindGate { get; init; }
    public required (double Lo, double Hi) CloudGate { get; init; }
    public required double BreakHours { get; init; }
    public required double BreakWetExtraHours { get; init; }
    public required double WetRain24Mm { get; init; }
    public required double SnScaleK { get; init; }
    public required double NewSunriseGapH { get; init; }
}

public static class Physics
{
    public const double G = 9.81;
    public const double CP = 1005;
    public const double RD = 287;
    public const double KappaVk = 0.4;
    public const double SigmaSb = 5.67e-8;
    public const double LV = 2500000;
    public const double Rcp = 0.2857;
    public const double HeatYieldKjPerKg = 18600;
    public const double RhoRef = 1.1;

    /// <summary>STABLE_NIGHT_PARAMS.</summary>
    public static StableNightParams StableNightParams { get; } = new()
    {
        DThetaMax = 5,
        HInv = 150,
        TauGrowH = 3,
        TauDecayH = 1,
        WindGate = (3, 5),
        CloudGate = (37.5, 62.5),
        BreakHours = 3.5,
        BreakWetExtraHours = 1.5,
        WetRain24Mm = 2,
        SnScaleK = 3,
        NewSunriseGapH = 12,
    };

    /// <summary>Saturation vapour pressure (hPa) over water, Bolton (1980).</summary>
    public static double Esat(double tC) => 6.112 * FsMath.Exp((17.67 * tC) / (tC + 243.5));

    /// <summary>Relative humidity (%) from temperature and dew point (°C).</summary>
    public static double RhFromTd(double tC, double tdC) => Units.Clamp((100 * Esat(tdC)) / Esat(tC), 0, 100);

    /// <summary>Dew point (°C) from temperature (°C) and RH (%): exact inverse of esat.</summary>
    public static double DewPointC(double tC, double rh)
    {
        double g = FsMath.Log(((Units.Clamp(rh, 0.1, 100) / 100) * Esat(tC)) / 6.112);
        return (243.5 * g) / (17.67 - g);
    }

    /// <summary>ISA pressure (hPa) at altitude z (m).</summary>
    public static double PressureIsa(double zM) => 1013.25 * FsMath.Pow(1 - 2.25577e-5 * zM, 5.25588);

    /// <summary>Exner function (p/1000)^(R/cp).</summary>
    public static double Exner(double pHpa) => FsMath.Pow(pHpa / 1000, Rcp);

    /// <summary>Potential temperature (K).</summary>
    public static double Theta(double tC, double pHpa) => (tC + 273.15) / Exner(pHpa);

    /// <summary>Dry-air density (kg/m³).</summary>
    public static double AirDensity(double tC, double pHpa) => (pHpa * 100) / (RD * (tC + 273.15));

    public static double Logistic(double g) => 1 / (1 + FsMath.Exp(-g));

    /// <summary>Vapour pressure deficit (kPa).</summary>
    public static double VpdKpa(double tC, double rh) => Math.Max(0, Esat(tC) * (1 - rh / 100)) / 10;

    /// <summary>Local mean solar time (hours 0–24) at longitude lonDeg for unix ms.</summary>
    public static double LmstHour(double ms, double lonDeg) => (((ms / 3.6e6 + lonDeg / 15) % 24) + 24) % 24;

    /// <summary>
    /// Local calendar date 'yyyy-mm-dd' for NSW data (spec §0.2): the UTC calendar date of ms + 12 h.
    /// </summary>
    public static string LocalDate(double ms)
    {
        // new Date(ms + 12 * 3.6e6).toISOString().slice(0, 10)
        double t = ms + 12 * 3.6e6;
        if (!(Math.Abs(t) <= 8.64e15)) throw new ArgumentOutOfRangeException(nameof(ms), "Invalid time value");
        // Civil date from the day number (proleptic Gregorian calendar).
        int z = FsConv.ToInt32(Math.Floor(Math.Truncate(t) / 86400000)) + 719468;
        int era = (z >= 0 ? z : z - 146096) / 146097;
        int doe = z - era * 146097;
        int yoe = (doe - doe / 1460 + doe / 36524 - doe / 146096) / 365;
        int doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
        int mp = (5 * doy + 2) / 153;
        int day = doy - (153 * mp + 2) / 5 + 1;
        int month = mp < 10 ? mp + 3 : mp - 9;
        int year = yoe + era * 400 + (month <= 2 ? 1 : 0);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string y = year >= 0 && year <= 9999 ? year.ToString("D4", inv) : (year < 0 ? "-" : "+") + Math.Abs(year).ToString("D6", inv);
        return string.Create(inv, $"{y}-{month:D2}-{day:D2}")[..10];
    }

    /// <summary>Fire season of a unix ms time: local year − 1 for local months before July (spec §0.2).</summary>
    public static int Season(double ms)
    {
        string d = LocalDate(ms);
        int y = int.Parse(d.AsSpan(0, 4), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture);
        int m = int.Parse(d.AsSpan(5, 2), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture);
        return m < 7 ? y - 1 : y;
    }

    /// <summary>A fresh stable-night state (Δθ = 0) with the series' night template (default 5 K, 150 m).</summary>
    public static StableNightState InitialStableNight(NightTemplate? template = null) => new()
    {
        DTheta = 0,
        DThetaAtSunrise = 0,
        TSunrise = null,
        DThetaMax = template?.DThetaMax ?? StableNightParams.DThetaMax,
        HInv = template?.HInv ?? StableNightParams.HInv,
        Gate = 0,
        TBreak = null,
        Sn = 0,
    };

    /// <summary>Wind/cloud gate g (0–1) of the stable-night state: 1 on a calm clear night, 0 when windy or overcast.</summary>
    public static double StableNightGate(double u10, double cloudPct)
    {
        StableNightParams P = StableNightParams;
        double w = double.IsFinite(u10) ? u10 : 0;
        double c = double.IsFinite(cloudPct) ? cloudPct : 0;
        return (1 - Units.Smoothstep(P.WindGate.Lo, P.WindGate.Hi, w)) * (1 - Units.Smoothstep(P.CloudGate.Lo, P.CloudGate.Hi, c));
    }

    /// <summary>Exact night update over dtS seconds.</summary>
    private static void NightRelax(StableNightState s, double g, double dtS)
    {
        if (!(dtS > 0)) return;
        StableNightParams P = StableNightParams;
        double aGrow = g / (P.TauGrowH * 3600);
        double b = aGrow + (1 - g) / (P.TauDecayH * 3600); // > 0 for any g in [0, 1]
        double eq = (aGrow * s.DThetaMax) / b;
        s.DTheta = eq + (s.DTheta - eq) * FsMath.Exp(-b * dtS);
    }

    /// <summary>
    /// Advance the domain stable-night (cold-pool) state by <paramref name="dtS"/> seconds ENDING at inp.Time
    /// (spec §5.2a). The forcing is taken as constant over the step; the update is exact for any Δt. The sunrise is
    /// located from HoursSinceSunrise; when it falls inside the step the step is split.
    /// </summary>
    public static void StableNight(StableNightState s, StableNightInput inp, double dtS)
    {
        StableNightParams P = StableNightParams;
        double g = StableNightGate(inp.U10, inp.CloudPct);
        s.Gate = g;
        double dt = dtS > 0 ? dtS : 0;
        double t = inp.Time;
        if (!(inp.SunElevation >= 0))
        {
            NightRelax(s, g, dt);
        }
        else
        {
            double hss = double.IsFinite(inp.HoursSinceSunrise) && inp.HoursSinceSunrise > 0 ? inp.HoursSinceSunrise : 0;
            double tSr = t - hss * 3.6e6;
            double dayDt = dt;
            if (s.TSunrise is not double registered || tSr - registered > P.NewSunriseGapH * 3.6e6)
            {
                // Sunrise crossing: integrate the part of the step before sunrise as night, then register the sunrise.
                double pre = Math.Min(dt, Math.Max(0, dt - hss * 3600));
                NightRelax(s, g, pre);
                dayDt = dt - pre;
                s.DThetaAtSunrise = s.DTheta;
                s.TSunrise = tSr;
                bool wet = double.IsFinite(inp.Rain24) && inp.Rain24 >= P.WetRain24Mm;
                s.TBreak = tSr + (P.BreakHours + (wet ? P.BreakWetExtraHours : 0)) * 3.6e6;
            }
            if (inp.BreakEta is double eta && double.IsFinite(eta))
            {
                s.TBreak = t + Math.Max(0, eta) * 1000;
            }
            double tSrReg = s.TSunrise!.Value;
            double tBreak = s.TBreak ?? tSrReg + P.BreakHours * 3.6e6;
            double span = tBreak - tSrReg;
            double linear = span > 0 ? s.DThetaAtSunrise * Math.Max(0, (tBreak - t) / span) : 0;
            double mixed = s.DTheta * FsMath.Exp((-(1 - g) * dayDt) / (P.TauDecayH * 3600));
            s.DTheta = Math.Max(0, Math.Min(linear, mixed));
        }
        s.Sn = Units.Clamp(s.DTheta / P.SnScaleK, 0, 1);
    }
}
