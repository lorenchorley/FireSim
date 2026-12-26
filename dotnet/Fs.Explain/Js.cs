// What JavaScript does and .NET does not: String(number), toFixed and the stable Array.sort. No TypeScript file.
using System.Globalization;
using System.Numerics;

namespace Fs.Explain;

public static class Js
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary><c>String(v)</c>.</summary>
    public static string Str(double v)
    {
        if (double.IsNaN(v)) return "NaN";
        if (v == 0) return "0";
        if (v < 0) return "-" + Str(-v);
        if (double.IsPositiveInfinity(v)) return "Infinity";
        // The shortest round-trip digits of .NET, laid out by the rules of ECMAScript Number::toString.
        string r = v.ToString("R", Inv);
        int e = 0;
        int at = r.IndexOf('E');
        if (at >= 0)
        {
            e = int.Parse(r.AsSpan(at + 1), NumberStyles.AllowLeadingSign, Inv);
            r = r[..at];
        }
        int dot = r.IndexOf('.');
        int point = dot < 0 ? r.Length : dot;
        string digits = dot < 0 ? r : r.Remove(dot, 1);
        int lead = 0;
        while (lead < digits.Length - 1 && digits[lead] == '0') lead++;
        digits = digits[lead..].TrimEnd('0');
        int n = point - lead + e;
        int k = digits.Length;
        if (k <= n && n <= 21) return digits + new string('0', n - k);
        if (0 < n && n <= 21) return digits[..n] + "." + digits[n..];
        if (-6 < n && n <= 0) return "0." + new string('0', -n) + digits;
        int x = n - 1;
        string exp = (x < 0 ? "-" : "+") + (x < 0 ? -x : x).ToString(Inv);
        return k == 1 ? digits + "e" + exp : digits[..1] + "." + digits[1..] + "e" + exp;
    }

    /// <summary><c>v.toFixed(f)</c>: the integer nearest to the exact value of v × 10^f, the larger one on a tie.</summary>
    public static string Fixed(double v, int f)
    {
        if (double.IsNaN(v)) return "NaN";
        string sign = "";
        if (v < 0)
        {
            sign = "-";
            v = -v;
        }
        if (v >= 1e21) return sign + Str(v);
        long bits = BitConverter.DoubleToInt64Bits(v);
        int exp = (int)((bits >> 52) & 0x7FF);
        long man = bits & 0xF_FFFF_FFFF_FFFFL;
        if (exp == 0) exp = 1;
        else man |= 1L << 52;
        int e = exp - 1075;
        BigInteger scaled = new BigInteger(man) * BigInteger.Pow(10, f);
        BigInteger n = e >= 0 ? scaled << e : (scaled * 2 + (BigInteger.One << -e)) >> (1 - e);
        string m = n.ToString(Inv);
        if (f > 0)
        {
            if (m.Length <= f) m = new string('0', f + 1 - m.Length) + m;
            m = m.Insert(m.Length - f, ".");
        }
        return sign + m;
    }

    /// <summary>The sign of a comparator's difference; NaN counts as 0, as in <c>Array.sort</c>.</summary>
    public static int Cmp(double d) => d < 0 ? -1 : d > 0 ? 1 : 0;

    /// <summary><c>Array.prototype.sort</c>: stable.</summary>
    public static void Sort<T>(List<T> list, Comparison<T> compare)
    {
        var src = list.ToArray();
        var order = new int[src.Length];
        for (int i = 0; i < order.Length; i++) order[i] = i;
        Array.Sort(order, (a, b) =>
        {
            int c = compare(src[a], src[b]);
            return c != 0 ? c : a.CompareTo(b);
        });
        for (int i = 0; i < order.Length; i++) list[i] = src[order[i]];
    }
}
