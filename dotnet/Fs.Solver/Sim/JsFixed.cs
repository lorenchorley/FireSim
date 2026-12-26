// x.toFixed(d) of JavaScript, for the texts of the engine panel. String(x) is Fs.Solver.JsText.Number.
namespace Fs.Solver.Sim;

using System.Globalization;
using System.Numerics;

internal static class JsFixed
{
    /// <summary>x.toFixed(d): the exact value of x, ties upwards in magnitude.</summary>
    public static string ToFixed(double x, int d)
    {
        if (double.IsNaN(x)) return "NaN";
        if (Math.Abs(x) >= 1e21 || double.IsInfinity(x)) return JsText.Number(x);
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
