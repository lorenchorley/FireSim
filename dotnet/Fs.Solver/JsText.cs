// How JavaScript writes a number and a string (String(n), JSON.stringify): the codec and the snapshot hash need the same text.
using System.Globalization;
using System.Text;

namespace Fs.Solver;

public static class JsText
{
    /// <summary><c>String(v)</c> of a JavaScript number ("-0" is written "0", as JavaScript does).</summary>
    public static string Number(double v)
    {
        if (double.IsNaN(v)) return "NaN";
        if (v == 0) return "0";
        if (v < 0) return "-" + Number(-v);
        if (double.IsPositiveInfinity(v)) return "Infinity";

        // The shortest digits that read back as v; only the layout differs from .NET's.
        string r = v.ToString(CultureInfo.InvariantCulture);
        int e = r.IndexOf('E');
        int exp = e < 0 ? 0 : int.Parse(r.AsSpan(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        string m = e < 0 ? r : r[..e];
        int dot = m.IndexOf('.');
        int n = (dot < 0 ? m.Length : dot) + exp;
        string digits = dot < 0 ? m : m.Remove(dot, 1);
        int lead = 0;
        while (digits[lead] == '0') lead++;
        n -= lead;
        digits = digits[lead..].TrimEnd('0');
        int k = digits.Length;
        if (k <= n && n <= 21) return digits + new string('0', n - k);
        if (0 < n && n <= 21) return digits[..n] + "." + digits[n..];
        if (-6 < n && n <= 0) return "0." + new string('0', -n) + digits;
        int p = n - 1;
        string mantissa = k == 1 ? digits : digits[..1] + "." + digits[1..];
        return mantissa + "e" + (p >= 0 ? "+" : "-") + Math.Abs(p).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Appends <c>JSON.stringify(s)</c>: quotes, the short escapes, \u00xx for controls, \udxxx for a lone surrogate.</summary>
    public static void Quote(StringBuilder sb, string s)
    {
        sb.Append('"');
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\t': sb.Append("\\t"); break;
                case '\n': sb.Append("\\n"); break;
                case '\f': sb.Append("\\f"); break;
                case '\r': sb.Append("\\r"); break;
                default:
                    if (c < 0x20) Escape(sb, c);
                    else if (!char.IsSurrogate(c)) sb.Append(c);
                    else if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) sb.Append(c).Append(s[++i]);
                    else Escape(sb, c);
                    break;
            }
        }
        sb.Append('"');
    }

    public static string Quote(string s)
    {
        var sb = new StringBuilder(s.Length + 2);
        Quote(sb, s);
        return sb.ToString();
    }

    /// <summary>A key that a JavaScript object enumerates before the others, in numeric order.</summary>
    public static bool IsArrayIndex(string key, out uint index)
    {
        index = 0;
        if (key.Length == 0 || key.Length > 10 || (key.Length > 1 && key[0] == '0')) return false;
        foreach (char c in key)
            if (!char.IsAsciiDigit(c)) return false;
        return uint.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out index) && index != uint.MaxValue;
    }

    private static void Escape(StringBuilder sb, char c) => sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
}
