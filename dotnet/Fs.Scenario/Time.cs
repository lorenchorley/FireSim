// src/scenario/time.ts: civil dates in Australia/Sydney (daylight saving) and local mean solar time (LMST = UTC + lon/15 h).
using System.Globalization;

namespace Fs.Scenario;

public static class Time
{
    const double H = 3.6e6;
    const double Day = 86.4e6;
    const string Sydney = "Australia/Sydney";

    // Windows without ICU (InvariantGlobalization) knows the zone only by its Windows name, and Windows applies the 2008 rules to every earlier year.
    const string SydneyWindows = "AUS Eastern Standard Time";
    const double WindowsRulesFromMs = 1199145600000;

    // Offsets (minutes) of Australia/Sydney from each instant (unix s) up to 2008, as the IANA data has them.
    static readonly (long From, int Minutes)[] SydneyBefore2008 =
    [
        (-1672560000, 660), (-1665388800, 600), (-883641600, 660), (-876124800, 600), (-860400000, 660), (-844675200, 600), (-828345600, 660),
        (-813225600, 600), (57686400, 660), (67968000, 600), (89136000, 660), (100022400, 600), (120585600, 660), (131472000, 600),
        (152035200, 660), (162921600, 600), (183484800, 660), (194976000, 600), (215539200, 660), (226425600, 600), (246988800, 660),
        (257875200, 600), (278438400, 660), (289324800, 600), (309888000, 660), (320774400, 600), (341337600, 660), (352224000, 600),
        (372787200, 660), (386697600, 600), (404841600, 660), (415728000, 600), (436291200, 660), (447177600, 600), (467740800, 660),
        (478627200, 600), (499190400, 660), (511286400, 600), (530035200, 660), (542736000, 600), (562089600, 660), (574790400, 600),
        (594144000, 660), (606240000, 600), (625593600, 660), (636480000, 600), (657043200, 660), (667929600, 600), (688492800, 660),
        (699379200, 600), (719942400, 660), (731433600, 600), (751996800, 660), (762883200, 600), (783446400, 660), (794332800, 600),
        (814896000, 660), (828201600, 600), (846345600, 660), (859651200, 600), (877795200, 660), (891100800, 600), (909244800, 660),
        (922550400, 600), (941299200, 660), (954000000, 600), (967305600, 660), (985449600, 600), (1004198400, 660), (1017504000, 600),
        (1035648000, 660), (1048953600, 600), (1067097600, 660), (1080403200, 600), (1099152000, 660), (1111852800, 600), (1130601600, 660),
        (1143907200, 600), (1162051200, 660), (1174752000, 600), (1193500800, 660),
    ];

    static readonly Dictionary<string, TimeZoneInfo?> Zones = new(StringComparer.Ordinal);

    static TimeZoneInfo? Zone(string tz)
    {
        lock (Zones)
        {
            if (!Zones.TryGetValue(tz, out TimeZoneInfo? zone))
            {
                if (!TimeZoneInfo.TryFindSystemTimeZoneById(tz, out zone) && tz == Sydney) TimeZoneInfo.TryFindSystemTimeZoneById(SydneyWindows, out zone);
                Zones[tz] = zone;
            }
            return zone;
        }
    }

    /// <summary>Offset (ms) of the civil time in <paramref name="tz"/> from UTC at instant <paramref name="ms"/> (+10 h AEST, +11 h AEDT).</summary>
    public static double ZoneOffsetMs(double ms, string tz = Sydney)
    {
        TimeZoneInfo? zone = Zone(tz);
        // The range of DateTime.
        if (zone == null || !double.IsFinite(ms) || ms < -62135596800000 || ms > 253402300799999) return 10 * H;
        if (zone.Id == SydneyWindows && ms < WindowsRulesFromMs) return OffsetBefore2008(ms);
        DateTime at = DateTime.UnixEpoch.AddMilliseconds(Math.Floor(ms));
        return FsConv.Round(zone.GetUtcOffset(at).TotalSeconds / 60) * 60000;
    }

    internal static double OffsetBefore2008(double ms)
    {
        int minutes = 600;
        foreach (var (from, m) in SydneyBefore2008)
        {
            if (ms < from * 1000.0) break;
            minutes = m;
        }
        return minutes * 60000.0;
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
