// The part of Unicode NFKC that pasted positions and addresses need: the TypeScript calls normalize('NFKC'). The solution
// builds with InvariantGlobalization, where String.Normalize returns its input unchanged.
using System.Text;

namespace Fs.App;

public static class CompatForms
{
    /// <summary>Full-width, superscript, subscript, small and mathematical digit forms become the plain characters.</summary>
    public static string Plain(string s)
    {
        if (Ascii.IsValid(s)) return s;
        var output = new StringBuilder(s.Length);
        foreach (var rune in s.EnumerateRunes())
        {
            var c = rune.Value;
            _ = c switch
            {
                >= 0xFF01 and <= 0xFF5E => output.Append((char)(c - 0xFEE0)),
                >= 0x1D7CE and <= 0x1D7FF => output.Append((char)('0' + (c - 0x1D7CE) % 10)),
                >= 0x2074 and <= 0x2079 => output.Append((char)('4' + c - 0x2074)),
                >= 0x2080 and <= 0x2089 => output.Append((char)('0' + c - 0x2080)),
                0x2070 => output.Append('0'),
                0xB9 => output.Append('1'),
                0xB2 => output.Append('2'),
                0xB3 => output.Append('3'),
                0x2024 => output.Append('.'),
                0x2025 => output.Append(".."),
                0x2026 => output.Append("..."),
                0xFE50 => output.Append(','),
                0xFE52 => output.Append('.'),
                0xFE54 => output.Append(';'),
                0xFE55 => output.Append(':'),
                0xFF61 => output.Append('\u3002'),
                _ => output.Append(rune.ToString()),
            };
        }

        return output.ToString();
    }
}
