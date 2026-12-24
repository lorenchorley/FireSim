// A picture as plain pixels: loading (JPEG, PNG), resizing, drawing marks, and a PNG writer. Metadata never gets into a Picture.
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using StbImageSharp;

namespace Fs.Cliffs;

public sealed class CliffException(string message) : Exception(message);

public sealed class Picture
{
    public const int MaxFileBytes = 60_000_000, MaxPixels = 80_000_000;

    public int Width { get; }
    public int Height { get; }
    /// <summary>Red, green, blue; row 0 is the top.</summary>
    public byte[] Rgb { get; }

    public Picture(int width, int height, byte[]? rgb = null)
    {
        if (width < 1 || height < 1 || (long)width * height > MaxPixels) throw new CliffException("The picture is empty or too large.");
        Width = width; Height = height; Rgb = rgb ?? new byte[width * height * 3];
        if (Rgb.Length != width * height * 3) throw new CliffException("The picture's data does not fit its size.");
    }

    public (byte R, byte G, byte B) this[int x, int y]
    {
        get { int o = (y * Width + x) * 3; return (Rgb[o], Rgb[o + 1], Rgb[o + 2]); }
        set { int o = (y * Width + x) * 3; (Rgb[o], Rgb[o + 1], Rgb[o + 2]) = value; }
    }

    /// <summary>Decodes a JPEG or PNG and turns it upright with the EXIF orientation. Nothing of the file but its pixels is kept.</summary>
    public static Picture Decode(byte[] file, int orientation = 1)
    {
        if (file.Length > MaxFileBytes) throw new CliffException("The photo file is larger than 60 MB.");
        if (!IsJpeg(file) && !IsPng(file)) throw new CliffException("The photo must be a JPEG or a PNG file.");
        ImageResult image;
        try
        {
            using var s = new MemoryStream(file, false);
            if (ImageInfo.FromStream(s) is not { } info || (long)info.Width * info.Height > MaxPixels) throw new CliffException("The photo has too many pixels, or its size cannot be read.");
            s.Position = 0;
            image = ImageResult.FromStream(s, ColorComponents.RedGreenBlue);
        }
        catch (Exception e) when (e is not CliffException and not OutOfMemoryException) { throw new CliffException("The photo cannot be decoded: the file is damaged or of an unusual kind."); }
        return new Picture(image.Width, image.Height, image.Data).Upright(orientation);
    }

    static bool IsJpeg(byte[] f) => f.Length > 3 && f[0] == 0xFF && f[1] == 0xD8 && f[2] == 0xFF;
    static bool IsPng(byte[] f) => f.Length > 8 && f[0] == 0x89 && f[1] == 0x50 && f[2] == 0x4E && f[3] == 0x47;

    Picture Upright(int orientation)
    {
        if (orientation is < 2 or > 8) return this;
        bool swap = orientation >= 5;
        var o = new Picture(swap ? Height : Width, swap ? Width : Height);
        for (int y = 0; y < o.Height; y++)
            for (int x = 0; x < o.Width; x++)
            {
                (int sx, int sy) = orientation switch
                {
                    2 => (Width - 1 - x, y),
                    3 => (Width - 1 - x, Height - 1 - y),
                    4 => (x, Height - 1 - y),
                    5 => (y, x),
                    6 => (y, Height - 1 - x),
                    7 => (Width - 1 - y, Height - 1 - x),
                    _ => (Width - 1 - y, x),
                };
                o[x, y] = this[sx, sy];
            }
        return o;
    }

    /// <summary>Resized by averaging (smaller) or by straight-line interpolation (larger).</summary>
    public Picture Resized(int width, int height)
    {
        if (width == Width && height == Height) return this;
        var channels = new float[3][];
        for (int c = 0; c < 3; c++)
        {
            var a = new float[Width * Height];
            for (int k = 0; k < a.Length; k++) a[k] = Rgb[k * 3 + c];
            channels[c] = Resample(a, Width, Height, width, height);
        }
        var o = new Picture(width, height);
        for (int k = 0; k < width * height; k++)
            for (int c = 0; c < 3; c++) o.Rgb[k * 3 + c] = (byte)Math.Clamp(Math.Round(channels[c][k]), 0, 255);
        return o;
    }

    public Picture LimitedTo(int longestSide)
    {
        int side = Math.Max(Width, Height);
        return side <= longestSide ? this : Resized(Math.Max(1, (int)Math.Round((double)Width * longestSide / side)), Math.Max(1, (int)Math.Round((double)Height * longestSide / side)));
    }

    /// <summary>One value for each pixel, resized with a triangle filter as wide as the change of size asks for.</summary>
    public static float[] Resample(float[] a, int w, int h, int w2, int h2)
    {
        static (int First, float[] Weights)[] Filter(int from, int to)
        {
            double step = (double)from / to, reach = Math.Max(1, step);
            var f = new (int, float[])[to];
            for (int i = 0; i < to; i++)
            {
                double c = (i + 0.5) * step - 0.5;
                int lo = Math.Max(0, (int)Math.Ceiling(c - reach)), hi = Math.Min(from - 1, (int)Math.Floor(c + reach));
                if (hi < lo) lo = hi = Math.Clamp((int)Math.Round(c), 0, from - 1);
                var ws = new float[hi - lo + 1];
                double sum = 0;
                for (int k = lo; k <= hi; k++) sum += ws[k - lo] = (float)Math.Max(1e-6, 1 - Math.Abs(k - c) / reach);
                for (int k = 0; k < ws.Length; k++) ws[k] = (float)(ws[k] / sum);
                f[i] = (lo, ws);
            }
            return f;
        }
        var fx = Filter(w, w2);
        var fy = Filter(h, h2);
        var t = new float[w2 * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w2; x++)
            {
                (int first, float[] ws) = fx[x];
                float s = 0;
                for (int k = 0; k < ws.Length; k++) s += ws[k] * a[y * w + first + k];
                t[y * w2 + x] = s;
            }
        var o = new float[w2 * h2];
        for (int y = 0; y < h2; y++)
        {
            (int first, float[] ws) = fy[y];
            for (int k = 0; k < ws.Length; k++)
                for (int x = 0; x < w2; x++) o[y * w2 + x] += ws[k] * t[(first + k) * w2 + x];
        }
        return o;
    }

    public string PixelSha256() => Convert.ToHexStringLower(SHA256.HashData(Rgb));

    public void Dot(double u, double v, int radius, (byte, byte, byte) colour)
    {
        if (!double.IsFinite(u) || !double.IsFinite(v) || Math.Abs(u) > 1e6 || Math.Abs(v) > 1e6) return;
        for (int y = (int)v - radius; y <= (int)v + radius; y++)
            for (int x = (int)u - radius; x <= (int)u + radius; x++)
                if (x >= 0 && y >= 0 && x < Width && y < Height) this[x, y] = colour;
    }

    public void Line(double u0, double v0, double u1, double v1, int radius, (byte, byte, byte) colour)
    {
        int n = (int)Math.Clamp(Math.Max(Math.Abs(u1 - u0), Math.Abs(v1 - v0)), 1, 10000);
        for (int i = 0; i <= n; i++) Dot(u0 + (u1 - u0) * i / n, v0 + (v1 - v0) * i / n, radius, colour);
    }

    /// <summary>Several pictures of one size in one, row by row.</summary>
    public static Picture Sheet(int columns, params Picture[] tiles)
    {
        int w = tiles[0].Width, h = tiles[0].Height, rows = (tiles.Length + columns - 1) / columns;
        var o = new Picture(columns * w + (columns - 1) * 6, rows * h + (rows - 1) * 6);
        Array.Fill(o.Rgb, (byte)255);
        for (int t = 0; t < tiles.Length; t++)
            for (int y = 0; y < h; y++)
                Array.Copy(tiles[t].Rgb, y * w * 3, o.Rgb, ((t / columns * (h + 6) + y) * o.Width + t % columns * (w + 6)) * 3, w * 3);
        return o;
    }

    static uint Crc32(byte[] data)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            c ^= b;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        }
        return ~c;
    }

    public byte[] ToPng()
    {
        var raw = new byte[Height * (Width * 3 + 1)];
        for (int y = 0; y < Height; y++)
        {
            int d = y * (Width * 3 + 1);
            raw[d] = 1; // filter "Sub": the difference with the pixel on the left
            for (int i = 0; i < Width * 3; i++) raw[d + 1 + i] = (byte)(Rgb[y * Width * 3 + i] - (i >= 3 ? Rgb[y * Width * 3 + i - 3] : 0));
        }
        using var z = new MemoryStream();
        using (var c = new ZLibStream(z, CompressionLevel.Optimal, true)) c.Write(raw);
        using var o = new MemoryStream();
        o.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        void Chunk(string type, ReadOnlySpan<byte> data)
        {
            Span<byte> n = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(n, data.Length);
            o.Write(n);
            var body = new byte[4 + data.Length];
            System.Text.Encoding.ASCII.GetBytes(type, body);
            data.CopyTo(body.AsSpan(4));
            o.Write(body);
            BinaryPrimitives.WriteUInt32BigEndian(n, Crc32(body));
            o.Write(n);
        }
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, Width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), Height);
        ihdr[8] = 8; ihdr[9] = 2;
        Chunk("IHDR", ihdr);
        Chunk("IDAT", z.ToArray());
        Chunk("IEND", []);
        return o.ToArray();
    }
}
