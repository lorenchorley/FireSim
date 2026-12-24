// Managed PNG decoder, in the place of the npm package fast-png (the parts that data/*.ts use). No licence but the
// repository's: written here, decompression by System.IO.Compression (.NET runtime, MIT).
using System.Buffers.Binary;
using System.IO.Compression;

namespace Fs.Scenario.Data;

internal sealed class DecodedPng
{
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required int Depth { get; init; }
    public required int Channels { get; init; }
    /// <summary>Unfiltered scan lines, packed as in the file (16-bit samples big-endian).</summary>
    public required byte[] Data { get; init; }
    public byte[][]? Palette { get; init; }
}

internal static class Png
{
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];

    public static bool HasSignature(ReadOnlySpan<byte> bytes) => bytes.StartsWith(Signature);

    public static DecodedPng Decode(byte[] png)
    {
        if (!HasSignature(png)) throw new InvalidDataException("wrong PNG signature");
        int width = 0, height = 0, depth = 0, colour = -1, channels = 0, interlace = 0;
        byte[][]? palette = null;
        using var idat = new MemoryStream();
        int at = 8;
        while (true)
        {
            if (at + 8 > png.Length) throw new InvalidDataException("PNG ends before IEND");
            uint length = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at));
            string type = System.Text.Encoding.ASCII.GetString(png, at + 4, 4);
            if (length > (uint)(png.Length - at - 8)) throw new InvalidDataException($"PNG chunk {type} is truncated");
            var chunk = png.AsSpan(at + 8, unchecked((int)length));
            at += 12 + chunk.Length;
            if (type == "IEND") break;
            switch (type)
            {
                case "IHDR":
                    width = BinaryPrimitives.ReadInt32BigEndian(chunk);
                    height = BinaryPrimitives.ReadInt32BigEndian(chunk[4..]);
                    depth = chunk[8];
                    if (depth is not (1 or 2 or 4 or 8 or 16)) throw new InvalidDataException($"invalid bit depth: {depth}");
                    colour = chunk[9];
                    channels = colour switch
                    {
                        0 or 3 => 1,
                        2 => 3,
                        4 => 2,
                        6 => 4,
                        _ => throw new InvalidDataException($"Unknown color type: {colour}"),
                    };
                    if (chunk[10] != 0) throw new InvalidDataException($"Unsupported compression method: {chunk[10]}");
                    if (chunk[11] != 0) throw new InvalidDataException($"Filter method {chunk[11]} not supported");
                    interlace = chunk[12];
                    break;
                case "PLTE":
                    if (chunk.Length % 3 != 0) throw new InvalidDataException("PLTE field length must be a multiple of 3");
                    palette = new byte[chunk.Length / 3][];
                    for (int i = 0; i < palette.Length; i++) palette[i] = chunk.Slice(3 * i, 3).ToArray();
                    break;
                case "tRNS" when colour == 3:
                    if (palette == null || chunk.Length > palette.Length) throw new InvalidDataException("tRNS chunk contains more alpha values than there are palette colors");
                    for (int i = 0; i < palette.Length; i++) palette[i] = [palette[i][0], palette[i][1], palette[i][2], i < chunk.Length ? chunk[i] : (byte)255];
                    break;
                case "IDAT":
                    idat.Write(chunk);
                    break;
            }
        }
        if (width <= 0 || height <= 0 || channels == 0) throw new InvalidDataException("PNG has no valid header");

        int bitsPerPixel = channels * depth;
        int filterStep = Math.Max(1, bitsPerPixel / 8);
        int stride = checked((int)(((long)width * bitsPerPixel + 7) / 8));
        var data = new byte[checked(stride * height)];

        idat.Position = 0;
        using var inflated = new ZLibStream(idat, CompressionMode.Decompress);
        if (interlace == 0)
        {
            Unfilter(inflated, data, stride, height, filterStep);
        }
        else if (interlace == 1)
        {
            if (depth < 8) throw new InvalidDataException("Interlaced PNG below 8 bits is not supported");
            int bytesPerPixel = bitsPerPixel / 8;
            ReadOnlySpan<(int X, int Y, int Dx, int Dy)> passes = [(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)];
            foreach (var (x0, y0, dx, dy) in passes)
            {
                int w = (width - x0 + dx - 1) / dx, h = (height - y0 + dy - 1) / dy;
                if (w <= 0 || h <= 0) continue;
                var pass = new byte[w * bytesPerPixel * h];
                Unfilter(inflated, pass, w * bytesPerPixel, h, filterStep);
                for (int j = 0; j < h; j++)
                    for (int i = 0; i < w; i++)
                        pass.AsSpan((j * w + i) * bytesPerPixel, bytesPerPixel).CopyTo(data.AsSpan((y0 + j * dy) * stride + (x0 + i * dx) * bytesPerPixel));
            }
        }
        else throw new InvalidDataException($"Interlace method {interlace} not supported");

        return new DecodedPng { Width = width, Height = height, Depth = depth, Channels = channels, Data = data, Palette = palette };
    }

    private static void Unfilter(Stream source, byte[] data, int stride, int height, int step)
    {
        for (int y = 0; y < height; y++)
        {
            int filter = source.ReadByte();
            if (filter < 0) throw new InvalidDataException("PNG image data is too short");
            var line = data.AsSpan(y * stride, stride);
            source.ReadExactly(line);
            var above = y > 0 ? data.AsSpan((y - 1) * stride, stride) : default;
            for (int i = 0; i < stride; i++)
            {
                int left = i >= step ? line[i - step] : 0;
                int up = y > 0 ? above[i] : 0;
                int corner = y > 0 && i >= step ? above[i - step] : 0;
                int predicted = filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => up,
                    3 => (left + up) >> 1,
                    4 => Paeth(left, up, corner),
                    _ => throw new InvalidDataException($"Unsupported filter: {filter}"),
                };
                line[i] = unchecked((byte)(line[i] + predicted));
            }
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    /// <summary>fast-png <c>convertIndexedToRgb</c>: the colour of each index (RGB, or RGBA with transparency).</summary>
    public static byte[] ConvertIndexedToRgb(DecodedPng image)
    {
        var palette = image.Palette ?? throw new InvalidDataException("Color palette is undefined.");
        int depth = image.Depth;
        if (depth > 8 || palette.Length == 0) throw new InvalidDataException("Incorrect depth value");
        int channels = palette[0].Length;
        int stride = (image.Width * depth + 7) / 8;
        var rgb = new byte[checked(image.Width * image.Height * channels)];
        int o = 0;
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
            {
                int bit = x * depth;
                int index = (image.Data[y * stride + bit / 8] >> (8 - depth - bit % 8)) & ((1 << depth) - 1);
                if (index >= palette.Length) throw new InvalidDataException("Incorrect index of palette color");
                palette[index].CopyTo(rgb, o);
                o += channels;
            }
        return rgb;
    }
}
