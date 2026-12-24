// JavaScript's number and date texts, which the scenario records and warnings print (toFixed, toISOString, Date.UTC). No TypeScript file.
using System.Globalization;
using System.Numerics;

namespace Fs.Scenario;

internal static class Js
{
    /// <summary><c>String(v)</c>.</summary>
    public static string Str(double v) => JsText.Number(v);

    /// <summary><c>v.toFixed(digits)</c>: exact on the binary value, a tie goes away from zero.</summary>
    public static string Fixed(double v, int digits = 0)
    {
        if (!double.IsFinite(v) || Math.Abs(v) >= 1e21) return JsText.Number(v);
        bool negative = v < 0;
        long bits = BitConverter.DoubleToInt64Bits(Math.Abs(v));
        int exponent = (int)((bits >> 52) & 0x7ff);
        long fraction = bits & 0xfffffffffffffL;
        BigInteger mantissa = exponent == 0 ? fraction : fraction | (1L << 52);
        int power = (exponent == 0 ? 1 : exponent) - 1075;
        BigInteger scaled = mantissa * BigInteger.Pow(10, digits);
        BigInteger n;
        if (power >= 0) n = scaled << power;
        else n = (scaled + (BigInteger.One << (-power - 1))) >> -power;
        string s = n.ToString(CultureInfo.InvariantCulture);
        if (digits > 0)
        {
            if (s.Length <= digits) s = new string('0', digits + 1 - s.Length) + s;
            s = s[..^digits] + "." + s[^digits..];
        }
        return negative ? "-" + s : s;
    }

    /// <summary><c>n.toLocaleString('en-AU')</c> of a whole number.</summary>
    public static string Grouped(long n) => n.ToString("#,0", CultureInfo.InvariantCulture);

    /// <summary><c>Date.UTC</c>: month from 0; months and days outside their range roll over.</summary>
    public static double DateUtc(double year, double month0, double day = 1, double hour = 0, double minute = 0, double second = 0, double ms = 0)
    {
        double y = year + Math.Floor(month0 / 12);
        double m = month0 % 12;
        if (m < 0) m += 12;
        return DaysFromCivil(y, m + 1) * 86400000.0 + (day - 1) * 86400000.0 + hour * 3600000.0 + minute * 60000.0 + second * 1000.0 + ms;
    }

    /// <summary>Days from 1970-01-01 to the first day of a month (Howard Hinnant's algorithm).</summary>
    private static double DaysFromCivil(double year, double month)
    {
        double y = month <= 2 ? year - 1 : year;
        double era = Math.Floor(y / 400);
        double yoe = y - era * 400;
        double mp = month > 2 ? month - 3 : month + 9;
        double doy = Math.Floor((153 * mp + 2) / 5);
        double doe = yoe * 365 + Math.Floor(yoe / 4) - Math.Floor(yoe / 100) + doy;
        return era * 146097 + doe - 719468;
    }

    /// <summary><c>new Date(ms).toISOString()</c>.</summary>
    public static string Iso(double ms)
    {
        if (!double.IsFinite(ms) || Math.Abs(ms) > 8.64e15) throw new ArgumentOutOfRangeException(null, "Invalid time value");
        double t = Math.Truncate(ms);
        double days = Math.Floor(t / 86400000.0);
        double rest = t - days * 86400000.0;
        double z = days + 719468;
        double era = Math.Floor(z / 146097);
        double doe = z - era * 146097;
        double yoe = Math.Floor((doe - Math.Floor(doe / 1460) + Math.Floor(doe / 36524) - Math.Floor(doe / 146096)) / 365);
        double doy = doe - (365 * yoe + Math.Floor(yoe / 4) - Math.Floor(yoe / 100));
        double mp = Math.Floor((5 * doy + 2) / 153);
        int d = FsConv.ToInt32(doy - Math.Floor((153 * mp + 2) / 5) + 1);
        int m = FsConv.ToInt32(mp < 10 ? mp + 3 : mp - 9);
        int y = FsConv.ToInt32(yoe + era * 400 + (m <= 2 ? 1 : 0));
        int msOfDay = FsConv.ToInt32(rest);
        var c = CultureInfo.InvariantCulture;
        string year = y is >= 0 and <= 9999 ? y.ToString("0000", c) : (y < 0 ? "-" : "+") + Math.Abs(y).ToString("000000", c);
        return string.Create(c, $"{year}-{m:00}-{d:00}T{msOfDay / 3600000:00}:{msOfDay / 60000 % 60:00}:{msOfDay / 1000 % 60:00}.{msOfDay % 1000:000}Z");
    }

    /// <summary><c>new Date(ms).toISOString().slice(0, 10)</c>.</summary>
    public static string IsoDay(double ms) => Iso(ms)[..10];
}
