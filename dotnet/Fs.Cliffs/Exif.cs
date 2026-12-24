// Reads the few EXIF fields the camera search can use: place, direction, focal length, date, orientation. Every offset is checked: a photo is a file
// from outside. A field that is missing or makes no sense is null. The values are start values only.
using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Fs.Cliffs;

public sealed record PhotoFacts(GeoPoint? Place, double? PlaceErrorM, double? DirectionDeg, double? Focal35Mm, DateOnly? TakenOn, int Orientation)
{
    public static readonly PhotoFacts None = new(null, null, null, null, null, 1);

    /// <summary>Focal length in pixels for a picture of this size (35 mm film: diagonal 43.27 mm).</summary>
    public double? FocalPx(int width, int height) => Focal35Mm * Math.Sqrt((double)width * width + (double)height * height) / 43.27;
}

public static class Exif
{
    public static PhotoFacts Read(ReadOnlySpan<byte> jpeg)
    {
        if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8) return PhotoFacts.None;
        int p = 2;
        while (p + 4 <= jpeg.Length && jpeg[p] == 0xFF)
        {
            int marker = jpeg[p + 1];
            if (marker == 0xDA || marker == 0xD9) break;
            int size = BinaryPrimitives.ReadUInt16BigEndian(jpeg[(p + 2)..]);
            if (size < 2 || p + 2 + size > jpeg.Length) break;
            var body = jpeg.Slice(p + 4, size - 2);
            if (marker == 0xE1 && body.Length > 14 && body[..6].SequenceEqual("Exif\0\0"u8)) return new Tiff(body[6..].ToArray()).Facts();
            p += 2 + size;
        }
        return PhotoFacts.None;
    }

    sealed class Tiff(byte[] data)
    {
        readonly bool _little = data[0] == (byte)'I';

        int U16(int at) => at < 0 || at + 2 > data.Length ? 0 : _little ? BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at)) : BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(at));
        uint U32(int at) => at < 0 || at + 4 > data.Length ? 0 : _little ? BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at)) : BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(at));

        Dictionary<int, (int Type, int Count, int At)> Directory(uint offset)
        {
            var d = new Dictionary<int, (int, int, int)>();
            if (offset == 0 || offset > data.Length - 2) return d;
            int n = U16((int)offset);
            for (int i = 0; i < n && offset + 2 + (i + 1) * 12 <= data.Length; i++)
            {
                int e = (int)offset + 2 + i * 12, type = U16(e + 2);
                uint count = U32(e + 4);
                int unit = type switch { 1 or 2 or 7 => 1, 3 => 2, 4 or 9 => 4, 5 or 10 => 8, _ => 0 };
                if (unit == 0 || count > 65535) continue;
                long bytes = unit * (long)count, at = bytes <= 4 ? e + 8 : U32(e + 8);
                if (at + bytes <= data.Length) d[U16(e)] = (type, (int)count, (int)at);
            }
            return d;
        }

        double? Number(Dictionary<int, (int Type, int Count, int At)> d, int tag, int index = 0)
        {
            if (!d.TryGetValue(tag, out var f) || index >= f.Count) return null;
            switch (f.Type)
            {
                case 3: return U16(f.At + index * 2);
                case 4: return U32(f.At + index * 4);
                case 5:
                    uint q = U32(f.At + index * 8 + 4);
                    return q == 0 ? null : U32(f.At + index * 8) / (double)q;
                default: return null;
            }
        }

        string? Text(Dictionary<int, (int Type, int Count, int At)> d, int tag) =>
            d.TryGetValue(tag, out var f) && f.Type == 2 ? Encoding.ASCII.GetString(data, f.At, Math.Min(f.Count, 64)).TrimEnd('\0', ' ') : null;

        public PhotoFacts Facts()
        {
            if (data.Length < 8 || U16(2) != 42) return PhotoFacts.None;
            var main = Directory(U32(4));
            var exif = Directory((uint)(Number(main, 0x8769) ?? 0));
            var gps = Directory((uint)(Number(main, 0x8825) ?? 0));
            double? Angle(int tag, int refTag, string negative, double limit)
            {
                double? d = Number(gps, tag) + (Number(gps, tag, 1) ?? 0) / 60 + (Number(gps, tag, 2) ?? 0) / 3600;
                string? side = Text(gps, refTag);
                return d is null || side is null || d > limit ? null : side == negative ? -d : d;
            }
            double? lat = Angle(2, 1, "S", 90), lon = Angle(4, 3, "W", 180);
            GeoPoint? place = lat is { } a && lon is { } b && (a != 0 || b != 0) ? new GeoPoint(a, b) : null;
            double? direction = Number(gps, 17) is { } dir and >= 0 and <= 360 ? dir : null;
            double? focal = Number(exif, 0xA405) is { } f35 and >= 8 and <= 1200 ? f35 : null;
            string? taken = Text(exif, 0x9003);
            DateOnly? on = taken is { Length: >= 10 } && DateOnly.TryParseExact(taken[..10], "yyyy:MM:dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
            int turn = (int)(Number(main, 0x0112) ?? 1);
            return new(place, Number(gps, 31) is { } err and > 0 and < 10000 ? err : null, direction, focal, on, turn is >= 1 and <= 8 ? turn : 1);
        }
    }
}
