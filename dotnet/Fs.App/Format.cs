// Display formatters of the field screens. From src/ui/format.ts (texts as en-AU of the browser writes them).
// Not culture-based, so it works with InvariantGlobalization.
using System.Globalization;
using static Fs.App.Core.Units;

namespace Fs.App;

public enum SpeedUnit { Kmh, Ms }

public static class Format
{
    public const string DEFAULT_TZ = "Australia/Sydney";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string[] Weekdays = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
    private static readonly string[] Months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sept", "Oct", "Nov", "Dec"];
    private const string Dash = "–";

    /// <summary>Round half away from zero on the shortest decimal form, with a thousands separator.</summary>
    public static string FormatNumber(double v, int digits = 0)
    {
        if (!double.IsFinite(v)) return Dash;
        if (Math.Abs(v) >= 1e27) return v.ToString("N0", Inv);
        var d = decimal.Parse(v.ToString("R", Inv), NumberStyles.Float, Inv);
        var r = decimal.Round(d, digits, MidpointRounding.AwayFromZero);
        var s = r.ToString(digits == 0 ? "#,##0" : "#,##0." + new string('#', digits), Inv);
        return v < 0 && r == 0 ? "-0" : s;
    }

    // ── time ──

    public static TimeZoneInfo Zone(string tz)
    {
        if (TimeZoneInfo.TryFindSystemTimeZoneById(tz, out var z)) return z;
        // Windows without ICU (InvariantGlobalization) does not know the IANA names.
        if (tz.StartsWith("Australia/", StringComparison.Ordinal) && TimeZoneInfo.TryFindSystemTimeZoneById("AUS Eastern Standard Time", out z)) return z;
        return TimeZoneInfo.Utc;
    }

    private static DateTime Local(double ms, string tz) =>
        TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Floor(ms)), Zone(tz)).DateTime;

    public static string FormatClock(double ms, string tz = DEFAULT_TZ, bool withSeconds = false)
    {
        if (!double.IsFinite(ms)) return Dash;
        return Local(ms, tz).ToString(withSeconds ? "HH':'mm':'ss" : "HH':'mm", Inv);
    }

    public static string FormatDayClock(double ms, string tz = DEFAULT_TZ)
    {
        if (!double.IsFinite(ms)) return Dash;
        var t = Local(ms, tz);
        return $"{Weekdays[(int)t.DayOfWeek]} {t.ToString("HH':'mm", Inv)}";
    }

    public static string FormatDateTime(double ms, string tz = DEFAULT_TZ)
    {
        if (!double.IsFinite(ms)) return Dash;
        var t = Local(ms, tz);
        return $"{Weekdays[(int)t.DayOfWeek]} {t.Day} {Months[t.Month - 1]} {t.Year}, {t.ToString("HH':'mm", Inv)}";
    }

    public static double LocalHour(double ms, string tz = DEFAULT_TZ)
    {
        var t = Local(ms, tz);
        return t.Hour + t.Minute / 60.0;
    }

    public static double TzOffsetHours(double ms, string tz = DEFAULT_TZ) =>
        Zone(tz).GetUtcOffset(DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Floor(ms))).TotalHours;

    public static string ZonedDate(double ms, string tz = DEFAULT_TZ) => Local(ms, tz).ToString("yyyy'-'MM'-'dd", Inv);

    public static double ZonedTime(string date, int hour, int minute = 0, string tz = DEFAULT_TZ)
    {
        var p = date.Split('-').Select(x => int.Parse(x, Inv)).ToArray();
        double guess = new DateTimeOffset(p[0], p[1], p[2], 0, 0, 0, TimeSpan.Zero).AddHours(hour).AddMinutes(minute).ToUnixTimeMilliseconds();
        var first = guess - TzOffsetHours(guess, tz) * 3600_000;
        return guess - TzOffsetHours(first, tz) * 3600_000;
    }

    public static string ToZonedInput(double ms, string tz = DEFAULT_TZ) => Local(ms, tz).ToString("yyyy'-'MM'-'dd'T'HH':'mm", Inv);

    public static double FromZonedInput(string v, string tz = DEFAULT_TZ)
    {
        var m = System.Text.RegularExpressions.Regex.Match(v, @"^(\d{4}-\d{2}-\d{2})T(\d{2}):(\d{2})");
        return m.Success ? ZonedTime(m.Groups[1].Value, int.Parse(m.Groups[2].Value, Inv), int.Parse(m.Groups[3].Value, Inv), tz) : double.NaN;
    }

    public static string FormatDuration(double seconds)
    {
        if (!double.IsFinite(seconds)) return Dash;
        var totalMin = (long)JsRound(Math.Abs(seconds) / 60);
        var hh = totalMin / 60;
        var mm = totalMin % 60;
        if (hh == 0) return $"{mm} min";
        return mm == 0 ? $"{hh} h" : $"{hh} h {mm} min";
    }

    public static string FormatElapsed(double seconds) => (seconds < 0 ? "−" : "+") + FormatDuration(seconds);

    public static string FormatElapsedShort(double seconds, bool withSeconds = false)
    {
        if (!double.IsFinite(seconds)) return Dash;
        var sign = seconds < 0 ? "−" : "+";
        if (withSeconds)
        {
            var total = (long)JsRound(Math.Abs(seconds));
            return $"{sign}{total / 3600}:{total % 3600 / 60:00}:{total % 60:00}";
        }

        var totalMin = (long)JsRound(Math.Abs(seconds) / 60);
        return $"{sign}{totalMin / 60}:{totalMin % 60:00}";
    }

    public static string FormatStepLabel(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0) return Dash;
        var s = (long)JsRound(seconds);
        if (s < 60) return $"{s} s";
        if (s % 3600 == 0) return $"{s / 3600} h";
        return s % 60 == 0 ? $"{s / 60} min" : $"{s / 60} min {s % 60} s";
    }

    public static string FormatRelative(double deltaSeconds)
    {
        if (Math.Abs(deltaSeconds) < 60) return "now";
        return deltaSeconds > 0 ? $"in {FormatDuration(deltaSeconds)}" : $"{FormatDuration(deltaSeconds)} ago";
    }

    // ── speeds ──

    public static string FormatWind(double ms, SpeedUnit unit = SpeedUnit.Kmh)
    {
        if (!double.IsFinite(ms)) return Dash;
        return unit == SpeedUnit.Kmh ? $"{FormatNumber(MsToKmh(ms))} km/h" : $"{FormatNumber(ms, ms < 10 ? 1 : 0)} m/s";
    }

    public static string FormatRos(double ms)
    {
        if (!double.IsFinite(ms) || ms <= 0) return "0 m/h";
        var mh = ms * 3600;
        if (mh >= 1000) return $"{FormatNumber(mh / 1000, 1)} km/h";
        return mh >= 100 ? $"{FormatNumber(JsRound(mh / 10) * 10)} m/h" : $"{FormatNumber(mh)} m/h";
    }

    // ── fire quantities ──

    public static string FormatIntensity(double kWm)
    {
        if (!double.IsFinite(kWm) || kWm <= 0) return "0 kW/m";
        if (kWm < 10) return "< 10 kW/m";
        var r = kWm >= 10000 ? JsRound(kWm / 1000) * 1000 : kWm >= 1000 ? JsRound(kWm / 100) * 100 : JsRound(kWm / 10) * 10;
        return $"{FormatNumber(r)} kW/m";
    }

    public static string FormatArea(double ha)
    {
        if (!double.IsFinite(ha) || ha <= 0) return "0 ha";
        if (ha < 0.1) return "< 0.1 ha";
        return ha < 10 ? $"{FormatNumber(ha, 1)} ha" : $"{FormatNumber(ha)} ha";
    }

    public static string FormatDistance(double m)
    {
        if (!double.IsFinite(m)) return Dash;
        if (Math.Abs(m) < 1000) return $"{FormatNumber(JsRound(m / 10) * 10)} m";
        return Math.Abs(m) < 10000 ? $"{FormatNumber(m / 1000, 1)} km" : $"{FormatNumber(m / 1000)} km";
    }

    public static string FormatMetres(double m)
    {
        if (!double.IsFinite(m)) return Dash;
        return m < 10 ? $"{FormatNumber(m, 1)} m" : $"{FormatNumber(m)} m";
    }

    public static string FormatMultiplier(double f)
    {
        if (!double.IsFinite(f)) return "×–";
        if (f >= 10) return $"×{FormatNumber(f)}";
        if (f >= 0.995 && f <= 1.005) return "×1";
        if (f < 0.1) return $"×{FormatNumber(f, 2)}";
        return f < 1 ? $"×{FormatNumber(f, 2)}" : $"×{FormatNumber(f, 1)}";
    }

    // ── weather ──

    public static string FormatTemp(double c) => double.IsFinite(c) ? $"{FormatNumber(c)} °C" : Dash;
    public static string FormatRH(double rh) => double.IsFinite(rh) ? $"{FormatNumber(rh)}%" : Dash;
    public static string FormatPercent(double p, int digits = 0) => double.IsFinite(p) ? $"{FormatNumber(p, digits)}%" : Dash;

    public static string FormatDirFrom(double deg)
    {
        if (!double.IsFinite(deg)) return Dash;
        var d = JsRound(WrapDeg(deg));
        return $"{CompassName(d)} ({d % 360}°)";
    }

    public static string FormatHeading(double deg)
    {
        if (!double.IsFinite(deg)) return Dash;
        var d = JsRound(WrapDeg(deg));
        return $"towards {CompassName(d)} ({d % 360}°)";
    }

    // ── other ──

    public static string FormatLatLon(double lat, double lon, int digits = 4)
    {
        if (!double.IsFinite(lat) || !double.IsFinite(lon)) return Dash;
        var f = "F" + digits.ToString(Inv);
        return $"{Math.Abs(lat).ToString(f, Inv)}° {(lat < 0 ? "S" : "N")}, {Math.Abs(lon).ToString(f, Inv)}° {(lon < 0 ? "W" : "E")}";
    }

    public static string FormatYears(double y)
    {
        if (!double.IsFinite(y)) return "No record";
        if (y < 1) return "< 1 year";
        if (y >= 30) return "30+ years";
        var r = JsRound(y);
        return r == 1 ? "1 year" : $"{r.ToString(Inv)} years";
    }

    private static string SpeedNumber(double v) =>
        v >= 10 ? JsRound(v).ToString(Inv) : decimal.Round((decimal)v, 2, MidpointRounding.AwayFromZero).ToString("0.##", Inv);

    public static string FormatSpeedMultiple(double speed) => double.IsFinite(speed) ? $"{SpeedNumber(speed)}×" : "Max";

    public static string FormatPlaybackSpeed(double speed)
    {
        if (!double.IsFinite(speed)) return "Max";
        if (speed >= 1800 && speed % 3600 == 0) return $"{(speed / 3600).ToString(Inv)} h/s";
        if (speed >= 1800 && speed % 60 == 0) return $"{(speed / 60).ToString(Inv)} min/s";
        return FormatSpeedMultiple(speed);
    }

    public static string FormatSpeedHint(double speed)
    {
        if (!double.IsFinite(speed)) return "As fast as the phone can compute";
        if (speed == 1) return "Real time: 1 s of fire per second";
        if (speed < 1) return $"Slow motion: 1 s of fire takes {SpeedNumber(1 / speed)} s";
        if (speed < 60) return $"{SpeedNumber(speed)} s of fire per second";
        return speed < 3600 ? $"{SpeedNumber(speed / 60)} min of fire per second" : $"{SpeedNumber(speed / 3600)} h of fire per second";
    }

    public static string FormatSpeedRate(double speed)
    {
        if (!double.IsFinite(speed)) return "As fast as possible";
        if (speed == 1) return "real time";
        if (speed < 1) return "slow";
        if (speed < 60) return $"{SpeedNumber(speed)} s/s";
        return speed < 3600 ? $"{SpeedNumber(speed / 60)} min/s" : $"{SpeedNumber(speed / 3600)} h/s";
    }

    public static string FormatBytes(double b)
    {
        if (b < 1024 * 1024) return $"{FormatNumber(b / 1024)} kB";
        return $"{FormatNumber(b / (1024 * 1024), b < 10 * 1024 * 1024 ? 1 : 0)} MB";
    }
}
