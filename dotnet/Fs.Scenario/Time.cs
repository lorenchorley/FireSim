// src/scenario/time.ts: civil dates in Australia/Sydney (daylight saving) and local mean solar time (LMST = UTC + lon/15 h).
using System.Globalization;

namespace Fs.Scenario;

public static class Time
{
    const double H = 3.6e6;
    const double Day = 86.4e6;
    const string Sydney = CivilTime.Sydney;

    /// <summary>Offset (ms) of the civil time in <paramref name="tz"/> from UTC at instant <paramref name="ms"/> (+10 h AEST, +11 h AEDT).</summary>
    public static double ZoneOffsetMs(double ms, string tz = Sydney)
    {
        // The range of DateTime.
        if (!double.IsFinite(ms) || ms < -62135596800000 || ms > 253402300799999) return 10 * H;
        return CivilTime.OffsetMinutes(ms, tz) is { } minutes ? FsConv.Round(minutes) * 60000 : 10 * H;
    }

    /// <summary>Civil calendar date 'yyyy-mm-dd' of instant <paramref name="ms"/> in <paramref name="tz"/>.</summary>
    public static string CivilDate(double ms, string tz = Sydney) => Js.IsoDay(ms + ZoneOffsetMs(ms, tz));

    /// <summary>UTC instant of a civil wall-clock time in <paramref name="tz"/> (the earlier instant in an ambiguous hour).</summary>
    public static double CivilToUtc(double y, double month1, double d, double h = 0, double mi = 0, double s = 0, string tz = Sydney)
    {
        double wall = Js.DateUtc(y, month1 - 1, d, h, mi, s);
        double t = wall - ZoneOffsetMs(wall - 10 * H, tz);
        t = wall - ZoneOffsetMs(t, tz);
        return t;
    }

    /// <summary>The year, month and day of an ISO date.</summary>
    internal static (double Y, double M, double D) Parts(string date)
    {
        string[] p = date.Split('-');
        return (Number(p[0]), Number(p[1]), Number(p[2]));
    }

    static double Number(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : double.NaN;

    static double DayMs(string date)
    {
        var (y, m, d) = Parts(date);
        return Js.DateUtc(y, m - 1, d);
    }

    /// <summary>ISO date plus n days.</summary>
    public static string AddDaysIso(string date, double n) => Js.IsoDay(DayMs(date) + n * Day);

    /// <summary>Whole days from ISO date a to ISO date b (b - a).</summary>
    public static double DaysBetweenIso(string a, string b) => FsConv.Round((DayMs(b) - DayMs(a)) / Day);

    /// <summary>UTC instant of <paramref name="hourLmst"/> local mean solar time on the LMST date <paramref name="date"/> at longitude <paramref name="lonDeg"/>.</summary>
    public static double LmstToUtc(string date, double hourLmst, double lonDeg) => DayMs(date) + (hourLmst - lonDeg / 15) * H;

    /// <summary>LMST calendar date 'yyyy-mm-dd' of an instant.</summary>
    public static string LmstDate(double ms, double lonDeg) => Js.IsoDay(ms + lonDeg / 15 * H);

    /// <summary>UTC instant of LMST midnight starting the LMST day that contains <paramref name="ms"/>.</summary>
    public static double LmstMidnight(double ms, double lonDeg)
    {
        double shift = lonDeg / 15 * H;
        return Math.Floor((ms + shift) / Day) * Day - shift;
    }
}
