// How JavaScript writes a number: `${x}` (Number::toString) and x.toFixed(d). For the texts that go on the wire.
namespace Fs.Solver.Sim;

using System.Globalization;
using System.Numerics;

internal static class JsText
{
    /// <summary>ECMAScript Number::toString, radix 10.</summary>
    public static string Number(double x)
    {
        if (double.IsNaN(x)) return "NaN";
        if (x == 0) return "0";
        if (double.IsPositiveInfinity(x)) return "Infinity";
        if (double.IsNegativeInfinity(x)) return "-Infinity";
        if (x < 0) return "-" + Number(-x);
        // "R" gives the shortest digits that read back, in plain or exponent form. Only the layout differs from JavaScript.
        string r = x.ToString("R", CultureInfo.InvariantCulture);
        int e = r.IndexOf('E');
        int exp = e < 0 ? 0 : int.Parse(r.AsSpan(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        string mantissa = e < 0 ? r : r[..e];
        int dot = mantissa.IndexOf('.');
        string raw = dot < 0 ? mantissa : mantissa.Remove(dot, 1);
        int point = (dot < 0 ? mantissa.Length : dot) + exp;
        int lead = 0;
        while (raw[lead] == '0') lead++;
        string digits = raw[lead..].TrimEnd('0');
        int n = point - lead; // x = 0.d1d2..dk * 10^n
        int k = digits.Length;
        if (k <= n && n <= 21) return digits + new string('0', n - k);
        if (0 < n && n <= 21) return digits[..n] + "." + digits[n..];
        if (-6 < n && n <= 0) return "0." + new string('0', -n) + digits;
        string sign = n - 1 >= 0 ? "+" : "-";
        string power = Math.Abs(n - 1).ToString(CultureInfo.InvariantCulture);
        return k == 1 ? digits + "e" + sign + power : digits[..1] + "." + digits[1..] + "e" + sign + power;
    }

    /// <summary>x.toFixed(d): the exact value of x, ties upwards in magnitude.</summary>
    public static string ToFixed(double x, int d)
    {
        if (double.IsNaN(x)) return "NaN";
        if (Math.Abs(x) >= 1e21 || double.IsInfinity(x)) return Number(x);
        bool negative = x < 0;
        double a = Math.Abs(x);
        long bits = BitConverter.DoubleToInt64Bits(a);
        int be = FsConv.ToInt32((bits >> 52) & 0x7ff);
        long frac = bits & 0xfffffffffffffL;
        BigInteger m = be == 0 ? frac : frac | (1L << 52);
        int e = (be == 0 ? 1 : be) - 1075;
        BigInteger scaled = m * BigInteger.Pow(10, d);
        BigInteger n;
        if (e >= 0) n = scaled << e;
        else
        {
            BigInteger half = BigInteger.One << (-e - 1);
            n = (scaled + half) >> -e;
        }
        string s = n.ToString(CultureInfo.InvariantCulture);
        if (d > 0)
        {
            if (s.Length <= d) s = new string('0', d + 1 - s.Length) + s;
            s = s[..^d] + "." + s[^d..];
        }
        return negative ? "-" + s : s;
    }
}
