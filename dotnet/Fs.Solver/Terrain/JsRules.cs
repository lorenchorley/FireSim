// JavaScript behaviour that the terrain and fuel files need: its NaN, typed-array sort, toFixed, number text, trim and UTC dates. No TypeScript file.
using System.Globalization;

namespace Fs.Solver.Terrain;

internal static class JsRules
{
    /// <summary>JavaScript's NaN: the sign bit is clear, unlike <c>double.NaN</c>.</summary>
    internal static readonly double NaN = BitConverter.Int64BitsToDouble(0x7FF8000000000000);
    internal static readonly float NaNf = BitConverter.Int32BitsToSingle(0x7FC00000);

    /// <summary><c>TypedArray.prototype.sort()</c>: ascending, -0 before +0, NaN last.</summary>
    internal static void TypedSort(float[] a) => Array.Sort(a, 0, a.Length, FloatOrder.Instance);
    internal static void TypedSort(float[] a, int start, int length) => Array.Sort(a, start, length, FloatOrder.Instance);
    internal static void TypedSort(double[] a, int start, int length) => Array.Sort(a, start, length, DoubleOrder.Instance);

    sealed class FloatOrder : IComparer<float>
    {
        internal static readonly FloatOrder Instance = new();
        public int Compare(float x, float y) => DoubleOrder.Instance.Compare(x, y);
    }

    sealed class DoubleOrder : IComparer<double>
    {
        internal static readonly DoubleOrder Instance = new();
        public int Compare(double x, double y)
        {
            if (x < y) return -1;
            if (x > y) return 1;
            if (double.IsNaN(x)) return double.IsNaN(y) ? 0 : 1;
            if (double.IsNaN(y)) return -1;
            bool nx = double.IsNegative(x), ny = double.IsNegative(y);
            return nx == ny ? 0 : nx ? -1 : 1;
        }
    }

    /// <summary>JavaScript <c>Number.prototype.toFixed</c>: the exact binary value, halves away from zero. For magnitudes below 1e15.</summary>
    internal static string ToFixed(double x, int digits)
    {
        if (double.IsNaN(x)) return "NaN";
        if (!(Math.Abs(x) < 1e15)) return Text(x);
        long bits = BitConverter.DoubleToInt64Bits(x);
        int exp = (int)((bits >> 52) & 0x7FF);
        long mantissa = bits & 0xFFFFFFFFFFFFFL;
        if (exp == 0) exp = 1;
        else mantissa |= 1L << 52;
        int shift = 1075 - exp; // |x| = mantissa / 2^shift
        UInt128 scale = 1;
        for (int d = 0; d < digits; d++) scale *= 10;
        UInt128 v = (UInt128)(ulong)mantissa * scale;
        UInt128 n;
        if (shift <= 0) n = v << -shift;
        else if (shift >= 127) n = 0;
        else n = (v + ((UInt128)1 << (shift - 1))) >> shift;
        string s = n.ToString(CultureInfo.InvariantCulture).PadLeft(digits + 1, '0');
        if (digits > 0) s = s[..^digits] + "." + s[^digits..];
        return x < 0 ? "-" + s : s;
    }

    /// <summary>JavaScript <c>String(number)</c>, for numbers that need no exponent.</summary>
    internal static string Text(double x) => x == 0 ? "0" : x.ToString(CultureInfo.InvariantCulture);

    /// <summary>The characters JavaScript's <c>trim</c> and <c>\s</c> take as white space.</summary>
    internal static bool IsSpace(char c) =>
        c is (>= '\t' and <= '\r') or ' ' or '\u00A0' or '\u1680' or (>= '\u2000' and <= '\u200A') or '\u2028' or '\u2029' or '\u202F' or '\u205F' or '\u3000' or '\uFEFF';

    /// <summary>JavaScript <c>String.prototype.trim</c>.</summary>
    internal static string Trim(string s)
    {
        int a = 0, b = s.Length;
        while (a < b && IsSpace(s[a])) a++;
        while (b > a && IsSpace(s[b - 1])) b--;
        return s[a..b];
    }

    /// <summary>JavaScript <c>Number(string)</c> for decimal text (no hex, octal or binary).</summary>
    internal static double Number(string s)
    {
        string t = Trim(s);
        if (t.Length == 0) return 0;
        const NumberStyles Styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
        return double.TryParse(t, Styles, CultureInfo.InvariantCulture, out double v) ? v : NaN;
    }

    /// <summary>JavaScript <c>Date.UTC</c> with a month from 0 (years 0 to 99 mean 1900 to 1999). Days and months may overflow.</summary>
    internal static double DateUtc(double year, double month0, double day = 1, double hour = 0)
    {
        double y = Math.Truncate(year), m = Math.Truncate(month0), d = Math.Truncate(day), h = Math.Truncate(hour);
        if (!double.IsFinite(y + m + d + h)) return NaN;
        if (y >= 0 && y <= 99) y += 1900;
        double ym = y + Math.Floor(m / 12);
        double mn = m - Math.Floor(m / 12) * 12; // 0..11
        double days = DaysFromCivil(ym, mn + 1, 1) + d - 1;
        return days * 86400000 + h * 3600000;
    }

    /// <summary>The first ten characters of <c>new Date(ms).toISOString()</c>, for years 0 to 9999.</summary>
    internal static string IsoDate(double ms)
    {
        if (!(Math.Abs(ms) <= 8.64e15)) throw new ArgumentOutOfRangeException(nameof(ms), "Invalid time value");
        double z = Math.Floor(Math.Truncate(ms) / 86400000) + 719468;
        double era = Math.Floor(z / 146097);
        double doe = z - era * 146097;
        double yoe = Math.Floor((doe - Math.Floor(doe / 1460) + Math.Floor(doe / 36524) - Math.Floor(doe / 146096)) / 365);
        double doy = doe - (365 * yoe + Math.Floor(yoe / 4) - Math.Floor(yoe / 100));
        double mp = Math.Floor((5 * doy + 2) / 153);
        double day = doy - Math.Floor((153 * mp + 2) / 5) + 1;
        double month = mp < 10 ? mp + 3 : mp - 9;
        double year = yoe + era * 400 + (month <= 2 ? 1 : 0);
        return Text(year).PadLeft(4, '0') + "-" + Text(month).PadLeft(2, '0') + "-" + Text(day).PadLeft(2, '0');
    }

    /// <summary>Days since 1970-01-01 of a calendar date (month 1..12).</summary>
    static double DaysFromCivil(double y, double m, double d)
    {
        if (m <= 2) y -= 1;
        double era = Math.Floor(y / 400);
        double yoe = y - era * 400;
        double doy = Math.Floor((153 * (m > 2 ? m - 3 : m + 9) + 2) / 5) + d - 1;
        double doe = yoe * 365 + Math.Floor(yoe / 4) - Math.Floor(yoe / 100) + doy;
        return era * 146097 + doe - 719468;
    }
}
