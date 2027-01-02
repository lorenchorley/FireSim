// What the photo adds to the drawn walls: its ledges, overhangs, cracks, plants and water, as marks in the photo's own pixels.
// The map looks each drawn point of a wall up in this picture through the camera that was found (Fs.Map bridge/cliff), so the
// marks stand where the photo shows them and the walls keep the shape, the rock layers and the trees of the map.
using Fs.Cliffs;

namespace Fs.Cliffs.App;

/// <summary>The camera and the lines of a reading. This is what is kept beside the area; the pictures are made from it.</summary>
public sealed record WallLines(
    Camera Camera,
    IReadOnlyList<ReadLine> Ledges,
    IReadOnlyList<ReadLine> Overhangs,
    IReadOnlyList<ReadLine> Cracks,
    IReadOnlyList<ReadRegion> Regions)
{
    private const uint Magic = 0x314c5746; // "FWL1"

    /// <summary>The lines of a reading, or null when it names nothing that can be drawn on a wall.</summary>
    public static WallLines? From(Camera camera, PhotoReading? reading)
    {
        if (reading is null) return null;
        var regions = reading.Regions.Where(r => r.Kind is RegionKind.Plants or RegionKind.Water).ToList();
        return reading.Ledges.Count + reading.Overhangs.Count + reading.Cracks.Count + regions.Count == 0
            ? null
            : new(camera, reading.Ledges, reading.Overhangs, reading.Cracks, regions);
    }

    public byte[] ToBytes()
    {
        using var bytes = new MemoryStream();
        using var w = new BinaryWriter(bytes);
        w.Write(Magic);
        var c = Camera;
        foreach (var v in (double[])[c.Position.X, c.Position.Y, c.Position.Z, c.YawDeg, c.PitchDeg, c.RollDeg, c.FocalPx]) w.Write(v);
        w.Write(c.Width);
        w.Write(c.Height);
        foreach (var list in (IReadOnlyList<ReadLine>[])[Ledges, Overhangs, Cracks])
        {
            w.Write((byte)list.Count);
            foreach (var l in list) Write(w, l.Confidence, l.Points);
        }

        w.Write((byte)Regions.Count);
        foreach (var r in Regions)
        {
            w.Write((byte)r.Kind);
            Write(w, r.Confidence, r.Outline);
        }

        w.Flush();
        return bytes.ToArray();
    }

    private static void Write(BinaryWriter w, double confidence, (double U, double V)[] points)
    {
        w.Write(confidence);
        w.Write((byte)points.Length);
        foreach (var (u, v) in points)
        {
            w.Write(u);
            w.Write(v);
        }
    }

    /// <summary>The file read again. Anything that is not in the form is refused.</summary>
    public static WallLines Read(byte[] file)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(file));
            if (file.Length > 200_000 || r.ReadUInt32() != Magic) throw Bad();
            var n = new double[7];
            for (var i = 0; i < n.Length; i++) n[i] = Finite(r.ReadDouble(), 1e7);
            var (width, height) = (r.ReadInt32(), r.ReadInt32());
            if (width is < 16 or > 20_000 || height is < 16 or > 20_000 || n[6] <= 0) throw Bad();
            var camera = new Camera(new(n[0], n[1], n[2]), n[3], n[4], n[5], n[6], width, height);
            var lines = new List<ReadLine>[3];
            for (var k = 0; k < 3; k++)
            {
                lines[k] = [];
                for (int count = r.ReadByte(); count > 0; count--)
                {
                    var (confidence, points) = ReadOne(r);
                    lines[k].Add(new(points, confidence));
                }
            }

            var regions = new List<ReadRegion>();
            for (int count = r.ReadByte(); count > 0; count--)
            {
                var kind = (RegionKind)r.ReadByte();
                if (!Enum.IsDefined(kind)) throw Bad();
                var (confidence, points) = ReadOne(r);
                regions.Add(new(kind, points, confidence));
            }

            return r.BaseStream.Position == r.BaseStream.Length ? new(camera, lines[0], lines[1], lines[2], regions) : throw Bad();
        }
        catch (EndOfStreamException)
        {
            throw Bad();
        }
    }

    private static (double, (double, double)[]) ReadOne(BinaryReader r)
    {
        var confidence = Finite(r.ReadDouble(), 1);
        var points = new (double, double)[r.ReadByte()];
        if (points.Length < 2) throw Bad();
        for (var i = 0; i < points.Length; i++) points[i] = (Finite(r.ReadDouble(), 1), Finite(r.ReadDouble(), 1));
        return (confidence, points);
    }

    private static double Finite(double v, double most) => double.IsFinite(v) && Math.Abs(v) <= most ? v : throw Bad();

    private static CliffException Bad() => new("The saved walls file is damaged.");
}

/// <summary>
/// The pictures the map draws from, in the camera's pixels. Marks: four bytes a pixel (dark, light, plants, water). Depth: the
/// distance of the 10 m ground at each pixel of a smaller picture (0 where there is sky), so that a wall behind another is left.
/// Relief: one byte a pixel, how far the wall stands out (over 128) or goes in (under 128), in steps of <see cref="ReliefStepM"/>.
/// The places come from the photo; the sizes are a guess.
/// </summary>
public sealed record WallPaint(Camera Camera, byte[] Marks, byte[] Depth, int DepthWidth, int DepthHeight, int Painted, byte[] Relief)
{
    public const double ReliefStepM = 0.05;
    public const double LedgeOutM = 2.5, RoofOutM = 3, RoofInM = 1.5, CrackInM = 2.5;

    public const int MaxWidth = 1600;

    // Metres on the wall. The places come from the photo; these sizes are an assumption, as the depths of the surface are.
    private const double LipM = 3, ShelfShadowM = 3, RoofShadowM = 10, CrackM = 2.5, EndFadeM = 8, LeastPx = 2;

    public static WallPaint Make(SiteTerrain terrain, WallLines lines, CancellationToken stop = default)
    {
        var full = lines.Camera;
        var camera = full.Width > MaxWidth ? full.Scaled(MaxWidth, Math.Max(1, full.Height * MaxWidth / full.Width)) : full;
        var (w, h) = (camera.Width, camera.Height);
        var seen = new DepthBuffer(w, h);
        seen.AddTerrain(camera, terrain, PoseSolver.NearM);
        var marks = new byte[w * h * 4];
        var relief = new byte[w * h];
        Array.Fill(relief, (byte)128);

        // The larger movement wins where two lines meet.
        void Move(int u, int v, double metresOut)
        {
            var k = v * w + u;
            var value = (byte)Math.Clamp(128 + Math.Round(metresOut / ReliefStepM), 1, 255);
            if (Math.Abs(value - 128) > Math.Abs(relief[k] - 128)) relief[k] = value;
        }

        // 1 inside [from, to] (m), falling to 0 over `soft` metres on both sides.
        static double Plateau(double off, double from, double to, double soft) => Math.Clamp(1 + Math.Min(off - from, to - off) / soft, 0, 1);

        void Mark(int u, int v, int channel, double amount)
        {
            var k = (v * w + u) * 4 + channel;
            var value = (byte)Math.Clamp(amount * 255, 0, 255);
            if (value > marks[k]) marks[k] = value;
        }

        // A line lies on one wall: ground much nearer or further in the same pixels is another one.
        void Along(ReadLine line, bool upright, double reachM, Action<int, int, double, double, double> draw)
        {
            var along = line.Points.Select(p => upright ? p.V * h : p.U * w).ToArray();
            int from = (int)Math.Ceiling(along.Min()), to = (int)Math.Floor(along.Max());
            var places = new List<(int At, double Place)>();
            var depths = new List<float>();
            for (var at = Math.Max(0, from); at <= Math.Min(to, (upright ? h : w) - 1); at++)
            {
                if ((upright ? line.ColumnAt((at + 0.0) / h) * w : line.RowAt((at + 0.0) / w) * h) is not { } place) continue;
                places.Add((at, place));
                var (u, v) = upright ? ((int)place, at) : (at, (int)place);
                if (u >= 0 && v >= 0 && u < w && v < h && float.IsFinite(seen.Depth[v * w + u])) depths.Add(seen.Depth[v * w + u]);
            }

            if (depths.Count == 0) return;
            depths.Sort();
            double wall = depths[depths.Count / 2], metres = wall / camera.FocalPx, weight = Math.Min(1, 0.4 + line.Confidence);
            var reach = (int)Math.Ceiling(Math.Max(LeastPx, reachM / metres));
            var wobble = upright ? (int)Math.Ceiling(3 / metres) : 0;
            foreach (var (at, straight) in places)
            {
                // A crack in rock is not a ruled line: it wanders a few metres from the line that was read.
                var place = upright ? straight + (2 * Noise(at * metres / 11 + from) + 0.8 * Noise(at * metres / 3.5)) / metres : straight;
                var fade = weight * Math.Clamp(Math.Min(at - from, to - at) * metres / EndFadeM, 0.25, 1);
                for (var across = (int)place - reach - wobble; across <= (int)place + reach + wobble; across++)
                {
                    var (u, v) = upright ? (across, at) : (at, across);
                    if (u < 0 || v < 0 || u >= w || v >= h) continue;
                    var d = seen.Depth[v * w + u];
                    if (!float.IsFinite(d) || Math.Abs(d / wall - 1) > 0.15) continue;
                    // Positive: left of a crack, or above a ledge.
                    draw(u, v, (place - across - 0.5) * metres, metres, fade);
                }
            }
        }

        // Smooth noise from -1 to 1, the same on each computer.
        static double Noise(double t)
        {
            static double At(int i) => (unchecked((uint)(i * 374761393 + 668265263) * 1274126177u) >> 8) / 8388607.5 - 1;
            var i = (int)Math.Floor(t);
            var f = t - i;
            return At(i) + (At(i + 1) - At(i)) * f * f * (3 - 2 * f);
        }

        static double Band(double off, double from, double to, double metres)
        {
            // 1 inside [from, to] (m), falling to 0 over one pixel.
            to = Math.Max(to, from + LeastPx * metres);
            return Math.Clamp(1 + Math.Min(off - from, to - off) / metres, 0, 1);
        }

        foreach (var l in lines.Ledges)
        {
            stop.ThrowIfCancellationRequested();
            // The rock below stands further out: its top catches the light, the foot of the wall above is in shade.
            Along(l, false, LipM + ShelfShadowM + 6, (u, v, off, m, a) =>
            {
                // The shelf stands out just under the line and dies away further down.
                Move(u, v, a * LedgeOutM * Plateau(off, -5, -0.5, off > -2 ? 1 : 4));
                Mark(u, v, 1, a * Band(off, -Math.Max(LipM, LeastPx * m), 0, m));
                Mark(u, v, 0, 0.75 * a * Band(off, 0, ShelfShadowM, m));
            });
        }

        foreach (var l in lines.Overhangs)
        {
            // The rock above stands further out: a lit lip, and under it the shadow of the roof, fading downwards.
            Along(l, false, RoofShadowM, (u, v, off, m, a) =>
            {
                Move(u, v, off >= 0 ? a * RoofOutM * Plateau(off, 0.5, 5, off < 2 ? 1 : 4) : -a * RoofInM * Plateau(off, -RoofShadowM + 3, -0.5, 3));
                Mark(u, v, 1, 0.8 * a * Band(off, 0, LipM * 0.6, m));
                if (off <= 0 && off >= -RoofShadowM) Mark(u, v, 0, a * Math.Min(1, 1.4 * (1 + off / RoofShadowM)));
            });
        }

        foreach (var l in lines.Cracks)
        {
            Along(l, true, CrackM * 2, (u, v, off, m, a) =>
            {
                Move(u, v, -a * CrackInM * Plateau(off, -1, 1, 1.5));
                Mark(u, v, 0, a * Band(off, -Math.Max(CrackM, LeastPx * m) / 2, Math.Max(CrackM, LeastPx * m) / 2, m));
                Mark(u, v, 1, 0.5 * a * Band(off, Math.Max(CrackM, LeastPx * m) / 2, CrackM * 1.6, m));
            });
        }

        foreach (var r in lines.Regions)
        {
            stop.ThrowIfCancellationRequested();
            var channel = r.Kind == RegionKind.Water ? 3 : 2;
            var (u0, u1) = ((int)(r.Outline.Min(p => p.U) * w), (int)(r.Outline.Max(p => p.U) * w));
            var (v0, v1) = ((int)(r.Outline.Min(p => p.V) * h), (int)(r.Outline.Max(p => p.V) * h));
            var amount = Math.Min(1, 0.4 + r.Confidence);
            for (var v = Math.Max(0, v0); v <= Math.Min(h - 1, v1); v++)
                for (var u = Math.Max(0, u0); u <= Math.Min(w - 1, u1); u++)
                    if (r.Contains((u + 0.5) / w, (v + 0.5) / h))
                        Mark(u, v, channel, amount);
        }

        var painted = 0;
        for (var k = 0; k < marks.Length; k += 4)
            if ((marks[k] | marks[k + 1] | marks[k + 2] | marks[k + 3]) != 0)
                painted++;

        // The smaller picture of distances: the nearest of each block, so that a thin ridge still hides what is behind it.
        var step = Math.Max(1, w / 600);
        int dw = (w + step - 1) / step, dh = (h + step - 1) / step;
        var depth = new float[dw * dh];
        for (var v = 0; v < h; v++)
            for (var u = 0; u < w; u++)
            {
                var d = seen.Depth[v * w + u];
                ref var o = ref depth[v / step * dw + u / step];
                if (float.IsFinite(d) && (o == 0 || d < o)) o = d;
            }

        var depthBytes = new byte[depth.Length * 4];
        Buffer.BlockCopy(depth, 0, depthBytes, 0, depthBytes.Length);
        return new(camera, marks, depthBytes, dw, dh, painted, relief);
    }
}
