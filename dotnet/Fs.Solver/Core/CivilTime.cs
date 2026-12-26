// Civil time of New South Wales, without the time zones of the system: Windows without ICU does not know "Australia/Sydney",
// and its own zone for Sydney is wrong in 2000, in 2006 and before 1996. The dates are those of the IANA data.
namespace Fs.Solver.Core;

public static class CivilTime
{
    public const string Sydney = "Australia/Sydney";
    const double RuleFromMs = 1199145600000; // 2008-01-01: from then on, the same two Sundays each year
    const double DayMs = 86.4e6;

    /// <summary>Offsets from UTC (minutes) from each instant (unix s) up to 2008.</summary>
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

    /// <summary>Minutes to add to UTC at an instant; null for a zone that neither this table nor the system knows.</summary>
    public static double? OffsetMinutes(double ms, string zone = Sydney)
    {
        if (zone == Sydney) return SydneyMinutes(ms);
        if (zone is "UTC" or "GMT") return 0;
        return TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var z) ? z.GetUtcOffset(DateTime.UnixEpoch.AddMilliseconds(Math.Floor(ms))).TotalMinutes : null;
    }

    static int SydneyMinutes(double ms)
    {
        if (ms < RuleFromMs)
        {
            var minutes = 600;
            foreach (var (from, m) in SydneyBefore2008)
            {
                if (ms < from * 1000.0) break;
                minutes = m;
            }
            return minutes;
        }
        // Summer time ends on the first Sunday of April and starts on the first Sunday of October, at 2 h standard time.
        var year = ms < 253402300800000 ? DateTime.UnixEpoch.AddMilliseconds(Math.Floor(ms)).Year : 9999;
        return ms < Change(year, 4) || ms >= Change(year, 10) ? 660 : 600;
    }

    static double Change(int year, int month)
    {
        var first = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
        var sunday = first.AddDays((7 - (int)first.DayOfWeek) % 7);
        return (sunday - DateTime.UnixEpoch).TotalMilliseconds - DayMs / 3; // 2 h in the zone of 10 h: 16 h UTC of the day before
    }
}
