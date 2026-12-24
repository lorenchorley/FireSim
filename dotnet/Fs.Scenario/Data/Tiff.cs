// Managed reader of the parts of a (Big)TIFF that canopy.ts reads through the npm package geotiff: the first image, its
// georeference and windows of band 0, over range requests with geotiff's block cache. No package: written here, with
// System.IO.Compression (.NET runtime, MIT).
using System.Buffers.Binary;
using System.IO.Compression;

namespace Fs.Scenario.Data;

/// <summary>Bytes of a range of the file, and the size of the whole file when the answer says it.</summary>
internal delegate Task<(byte[] Data, long? FileSize)> RangeReader(long offset, int length, CancellationToken signal);

/// <summary>geotiff's BlockedSource: 4 KB blocks, at most 512 kept, neighbouring missing blocks asked for in one request.</summary>
internal sealed class BlockSource(RangeReader read, int blockSize, int cacheSize)
{
    private readonly Lock gate = new();
    private readonly Dictionary<long, (Task<byte[]> Task, LinkedListNode<long> Node)> blocks = [];
    private readonly LinkedList<long> recent = new();
    private long? fileSize;

    /// <summary>The bytes of the range; those after the end of the file are zero.</summary>
    public async Task<byte[]> Read(long offset, int length, CancellationToken signal)
    {
        long top = offset + length;
        long? size;
        lock (gate) size = fileSize;
        if (size is long s) top = Math.Min(s, top);
        long low = offset / blockSize, high = (top - 1) / blockSize;
        var wanted = new List<(long Id, Task<byte[]> Task)>();
        var missing = new List<(long Id, TaskCompletionSource<byte[]> Source)>();
        lock (gate)
        {
            for (long id = low; id <= high; id++)
            {
                if (blocks.TryGetValue(id, out var held))
                {
                    recent.Remove(held.Node);
                    recent.AddLast(held.Node);
                    wanted.Add((id, held.Task));
                }
                else
                {
                    var source = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
                    missing.Add((id, source));
                    wanted.Add((id, source.Task));
                    blocks[id] = (source.Task, recent.AddLast(id));
                }
            }
            while (blocks.Count > cacheSize && recent.First is { } oldest)
            {
                blocks.Remove(oldest.Value);
                recent.RemoveFirst();
            }
        }
        for (int first = 0; first < missing.Count;)
        {
            int last = first;
            while (last + 1 < missing.Count && missing[last + 1].Id == missing[last].Id + 1) last++;
            await Fill(missing.GetRange(first, last - first + 1), signal).ConfigureAwait(false);
            first = last + 1;
        }

        var result = new byte[length];
        foreach (var (id, task) in wanted)
        {
            var block = await task.ConfigureAwait(false);
            long start = id * blockSize;
            long from = Math.Max(start, offset), to = Math.Min(start + block.Length, offset + length);
            if (to > from) Array.Copy(block, from - start, result, from - offset, to - from);
        }
        return result;
    }

    private async Task Fill(List<(long Id, TaskCompletionSource<byte[]> Source)> group, CancellationToken signal)
    {
        try
        {
            long start = group[0].Id * blockSize;
            var (data, total) = await read(start, checked(group.Count * blockSize), signal).ConfigureAwait(false);
            if (total is long t) lock (gate) fileSize = t;
            for (int i = 0; i < group.Count; i++)
            {
                long from = Math.Min((long)i * blockSize, data.Length), to = Math.Min((long)(i + 1) * blockSize, data.Length);
                group[i].Source.SetResult(data.AsSpan(unchecked((int)from), unchecked((int)(to - from))).ToArray());
            }
        }
        catch (Exception e)
        {
            lock (gate)
                foreach (var (id, _) in group)
                    if (blocks.Remove(id, out var held)) recent.Remove(held.Node);
            foreach (var (_, source) in group)
                if (source.TrySetException(e)) _ = source.Task.Exception; // observed here, thrown to whoever awaits it
            throw;
        }
    }
}

internal sealed class TiffImage
{
    private readonly record struct Field(int Type, long Count, byte[]? Inline, long Offset);

    private readonly BlockSource source;
    private readonly bool little;
    private readonly Dictionary<int, Field> fields = [];
    private int bytesPerSample, bytesPerPixel, sampleFormat, compression, predictor, samples, planar;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public int TileWidth { get; private set; }
    public int TileHeight { get; private set; }
    public bool IsTiled { get; private set; }
    /// <summary>[minX, minY, maxX, maxY].</summary>
    public double[] BoundingBox { get; private set; } = [];
    public double ResolutionX { get; private set; }
    public double ResolutionY { get; private set; }
    private double noData;

    private TiffImage(BlockSource source, bool little)
    {
        this.source = source;
        this.little = little;
    }

    private static int SizeOfType(int type) => type switch
    {
        1 or 2 or 6 or 7 => 1,
        3 or 8 => 2,
        4 or 9 or 11 or 13 => 4,
        5 or 10 or 12 or 16 or 17 or 18 => 8,
        _ => throw new InvalidDataException($"Invalid field type: {type}"),
    };

    private ulong Unsigned(ReadOnlySpan<byte> b) => b.Length switch
    {
        1 => b[0],
        2 => little ? BinaryPrimitives.ReadUInt16LittleEndian(b) : BinaryPrimitives.ReadUInt16BigEndian(b),
        4 => little ? BinaryPrimitives.ReadUInt32LittleEndian(b) : BinaryPrimitives.ReadUInt32BigEndian(b),
        _ => little ? BinaryPrimitives.ReadUInt64LittleEndian(b) : BinaryPrimitives.ReadUInt64BigEndian(b),
    };

    private double Value(ReadOnlySpan<byte> b, int type) => type switch
    {
        11 => BitConverter.Int32BitsToSingle(unchecked((int)Unsigned(b))),
        12 => BitConverter.Int64BitsToDouble(unchecked((long)Unsigned(b))),
        5 => (double)Unsigned(b[..4]) / Unsigned(b[4..]),
        10 => (double)unchecked((int)Unsigned(b[..4])) / unchecked((int)Unsigned(b[4..])),
        6 => unchecked((sbyte)b[0]),
        8 => unchecked((short)Unsigned(b)),
        9 => unchecked((int)Unsigned(b)),
        17 => unchecked((long)Unsigned(b)),
        _ => Unsigned(b),
    };

    // The bytes of one value of a field, read when it is wanted (as geotiff's deferred arrays).
    private async Task<(byte[] Bytes, int Type)> Item(int tag, long index, CancellationToken signal)
    {
        var f = fields[tag];
        if (index < 0 || index >= f.Count) throw new InvalidDataException($"TIFF field {tag} has no value {index}");
        int size = SizeOfType(f.Type);
        var bytes = f.Inline != null ? f.Inline.AsSpan(checked((int)(index * size)), size).ToArray() : await source.Read(f.Offset + index * size, size, signal).ConfigureAwait(false);
        return (bytes, f.Type);
    }

    private async Task<double> At(int tag, long index, CancellationToken signal)
    {
        var (bytes, type) = await Item(tag, index, signal).ConfigureAwait(false);
        return Value(bytes, type);
    }

    // Offsets and byte counts are whole numbers: taken from the bytes, not through a double.
    private async Task<long> Position(int tag, long index, CancellationToken signal) =>
        checked((long)Unsigned((await Item(tag, index, signal).ConfigureAwait(false)).Bytes));

    private async Task<double> First(int tag, double otherwise, CancellationToken signal) =>
        fields.ContainsKey(tag) ? await At(tag, 0, signal).ConfigureAwait(false) : otherwise;

    private async Task<double[]> All(int tag, CancellationToken signal)
    {
        var values = new double[checked((int)fields[tag].Count)];
        for (int i = 0; i < values.Length; i++) values[i] = await At(tag, i, signal).ConfigureAwait(false);
        return values;
    }

    private static int Whole(double v) => Fs.Solver.FsConv.ToInt32(v);

    public static async Task<TiffImage> Open(BlockSource source, CancellationToken signal)
    {
        var head = await source.Read(0, 16, signal).ConfigureAwait(false);
        int mark = (head[0] << 8) | head[1];
        if (mark is not (0x4949 or 0x4d4d)) throw new InvalidDataException("Invalid byte order value.");
        var tiff = new TiffImage(source, mark == 0x4949);
        ulong magic = tiff.Unsigned(head.AsSpan(2, 2));
        if (magic is not (42 or 43)) throw new InvalidDataException("Invalid magic number.");
        bool big = magic == 43;
        if (big && tiff.Unsigned(head.AsSpan(4, 2)) != 8) throw new InvalidDataException("Unsupported offset byte-size.");
        long ifd = checked((long)tiff.Unsigned(big ? head.AsSpan(8, 8) : head.AsSpan(4, 4)));

        int countSize = big ? 8 : 2, entrySize = big ? 20 : 12, inline = big ? 8 : 4;
        ulong entries = tiff.Unsigned(await source.Read(ifd, countSize, signal).ConfigureAwait(false));
        var table = await source.Read(ifd + countSize, checked((int)entries * entrySize), signal).ConfigureAwait(false);
        for (int i = 0; i < (int)entries; i++)
        {
            var e = table.AsSpan(i * entrySize, entrySize);
            int tag = unchecked((int)tiff.Unsigned(e[..2]));
            int type = unchecked((int)tiff.Unsigned(e.Slice(2, 2)));
            long count = checked((long)tiff.Unsigned(e.Slice(4, big ? 8 : 4)));
            var value = e.Slice(entrySize - inline, inline);
            if (type is 0 or 14 or 15 or > 18) continue;
            tiff.fields[tag] = count * SizeOfType(type) <= inline
                ? new Field(type, count, value.ToArray(), 0)
                : new Field(type, count, null, checked((long)tiff.Unsigned(value)));
        }
        await tiff.Describe(signal).ConfigureAwait(false);
        return tiff;
    }

    private async Task Describe(CancellationToken signal)
    {
        Width = Whole(await First(256, 0, signal).ConfigureAwait(false));
        Height = Whole(await First(257, 0, signal).ConfigureAwait(false));
        if (Width <= 0 || Height <= 0) throw new InvalidDataException("TIFF image has no size");
        samples = Whole(await First(277, 1, signal).ConfigureAwait(false));
        planar = Whole(await First(284, 1, signal).ConfigureAwait(false));
        int bits = Whole(await First(258, 1, signal).ConfigureAwait(false));
        if (bits is not (8 or 16 or 32 or 64)) throw new NotSupportedException($"TIFF samples of {bits} bits are not supported");
        bytesPerSample = bits / 8;
        bytesPerPixel = planar == 2 ? bytesPerSample : bytesPerSample * samples;
        sampleFormat = Whole(await First(339, 1, signal).ConfigureAwait(false));
        compression = Whole(await First(259, 1, signal).ConfigureAwait(false));
        predictor = Whole(await First(317, 1, signal).ConfigureAwait(false));
        IsTiled = !fields.ContainsKey(273);
        if (IsTiled)
        {
            TileWidth = Whole(await First(322, 0, signal).ConfigureAwait(false));
            TileHeight = Whole(await First(323, 0, signal).ConfigureAwait(false));
        }
        else
        {
            TileWidth = Width;
            int rows = Whole(await First(278, 0, signal).ConfigureAwait(false));
            // RowsPerStrip may be 2^32 - 1 ("all"), which reads as negative.
            TileHeight = rows > 0 ? Math.Min(rows, Height) : Height;
        }
        if (TileWidth <= 0 || TileHeight <= 0) throw new InvalidDataException("TIFF blocks have no size");
        if (fields.TryGetValue(42113, out var gdal) && gdal.Type == 2)
        {
            var text = System.Text.Encoding.ASCII.GetString(Array.ConvertAll(await All(42113, signal).ConfigureAwait(false), c => unchecked((byte)Whole(c)))).TrimEnd('\0');
            noData = double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) && !double.IsNaN(v) ? v : 0;
        }

        double originX, originY, resolutionX, resolutionY;
        double[]? transform = fields.ContainsKey(34264) ? await All(34264, signal).ConfigureAwait(false) : null;
        if (fields.TryGetValue(33922, out var tie) && tie.Count == 6) (originX, originY) = (await At(33922, 3, signal).ConfigureAwait(false), await At(33922, 4, signal).ConfigureAwait(false));
        else if (transform != null) (originX, originY) = (transform[3], transform[7]);
        else throw new InvalidDataException("The image does not have an affine transformation.");
        if (fields.ContainsKey(33550)) (resolutionX, resolutionY) = (await At(33550, 0, signal).ConfigureAwait(false), -await At(33550, 1, signal).ConfigureAwait(false));
        else if (transform == null) throw new InvalidDataException("The image does not have an affine transformation.");
        else if (transform[1] == 0 && transform[4] == 0) (resolutionX, resolutionY) = (transform[0], -transform[5]);
        else (resolutionX, resolutionY) = (Math.Sqrt(transform[0] * transform[0] + transform[4] * transform[4]), -Math.Sqrt(transform[1] * transform[1] + transform[5] * transform[5]));
        ResolutionX = resolutionX;
        ResolutionY = resolutionY;

        if (transform != null)
        {
            double a = transform[0], b = transform[1], d = transform[3], e = transform[4], f = transform[5], h = transform[7];
            (double I, double J)[] corners = [(0, 0), (0, Height), (Width, 0), (Width, Height)];
            var xs = corners.Select(c => d + a * c.I + b * c.J).ToArray();
            var ys = corners.Select(c => h + e * c.I + f * c.J).ToArray();
            BoundingBox = [xs.Min(), ys.Min(), xs.Max(), ys.Max()];
        }
        else
        {
            double x2 = originX + resolutionX * Width, y2 = originY + resolutionY * Height;
            BoundingBox = [Math.Min(originX, x2), Math.Min(originY, y2), Math.Max(originX, x2), Math.Max(originY, y2)];
        }
    }

    /// <summary>Band 0 of the window [x0, x1) × [y0, y1), row by row.</summary>
    public async Task<double[]> ReadWindow(int x0, int y0, int x1, int y1, CancellationToken signal)
    {
        int width = x1 - x0;
        var output = new double[checked(width * (y1 - y0))];
        int perRow = (Width + TileWidth - 1) / TileWidth;
        for (int ty = y0 / TileHeight; ty * TileHeight < y1; ty++)
            for (int tx = x0 / TileWidth; tx * TileWidth < x1; tx++)
            {
                long index = (long)ty * perRow + tx;
                long offset = await Position(IsTiled ? 324 : 273, index, signal).ConfigureAwait(false);
                int count = checked((int)await Position(IsTiled ? 325 : 279, index, signal).ConfigureAwait(false));
                int rows = IsTiled || (ty + 1) * TileHeight <= Height ? TileHeight : Height - ty * TileHeight;
                byte[]? block = count == 0 ? null : Decode(await source.Read(offset, count, signal).ConfigureAwait(false), rows);
                int fromY = Math.Max(y0, ty * TileHeight), toY = Math.Min(y1, ty * TileHeight + rows);
                int fromX = Math.Max(x0, tx * TileWidth), toX = Math.Min(x1, (tx + 1) * TileWidth);
                for (int y = fromY; y < toY; y++)
                    for (int x = fromX; x < toX; x++)
                        output[(y - y0) * width + (x - x0)] = block == null ? noData : Sample(block, ((y - ty * TileHeight) * TileWidth + (x - tx * TileWidth)) * bytesPerPixel);
            }
        return output;
    }

    private double Sample(byte[] block, int at)
    {
        ulong raw = Unsigned(block.AsSpan(at, bytesPerSample));
        return sampleFormat switch
        {
            3 => bytesPerSample == 4 ? BitConverter.Int32BitsToSingle(unchecked((int)raw)) : BitConverter.Int64BitsToDouble(unchecked((long)raw)),
            2 => bytesPerSample switch { 1 => unchecked((sbyte)raw), 2 => unchecked((short)raw), 4 => unchecked((int)raw), _ => unchecked((long)raw) },
            _ => raw,
        };
    }

    private byte[] Decode(byte[] encoded, int rows)
    {
        int size = checked(TileWidth * rows * bytesPerPixel);
        var block = new byte[size];
        switch (compression)
        {
            case 1:
                encoded.AsSpan(0, Math.Min(size, encoded.Length)).CopyTo(block);
                break;
            case 5:
                Lzw(encoded, block);
                break;
            case 8 or 32946:
                using (var z = new ZLibStream(new MemoryStream(encoded), CompressionMode.Decompress))
                    z.ReadAtLeast(block, size, throwOnEndOfStream: false);
                break;
            case 32773:
                PackBits(encoded, block);
                break;
            default:
                throw new NotSupportedException($"Unknown compression method identifier: {compression}");
        }
        if (predictor is 2 or 3) Unpredict(block, rows);
        return block;
    }

    private void Unpredict(byte[] block, int rows)
    {
        int stride = planar == 2 ? 1 : samples;
        int rowBytes = stride * TileWidth * bytesPerSample;
        for (int y = 0; y < rows && y * rowBytes < block.Length; y++)
        {
            var row = block.AsSpan(y * rowBytes, rowBytes);
            if (predictor == 2)
            {
                // Each sample is the difference from the one a pixel before it.
                for (int i = stride * bytesPerSample; i < rowBytes; i += bytesPerSample)
                {
                    var here = row.Slice(i, bytesPerSample);
                    ulong sum = unchecked(Unsigned(here) + Unsigned(row.Slice(i - stride * bytesPerSample, bytesPerSample)));
                    for (int b = 0; b < bytesPerSample; b++) here[little ? b : bytesPerSample - 1 - b] = unchecked((byte)(sum >> (8 * b)));
                }
            }
            else
            {
                for (int i = stride; i < rowBytes; i++) row[i] = unchecked((byte)(row[i] + row[i - stride]));
                var copy = row.ToArray();
                int words = rowBytes / bytesPerSample;
                for (int i = 0; i < words; i++)
                    for (int b = 0; b < bytesPerSample; b++) row[bytesPerSample * i + b] = copy[(bytesPerSample - b - 1) * words + i];
            }
        }
    }

    // TIFF LZW: codes of 9 to 12 bits, high bit first, the width grows one code early.
    private static void Lzw(byte[] input, byte[] output)
    {
        const int clear = 256, end = 257, limit = 4096;
        var prefix = new int[limit];
        var suffix = new byte[limit];
        var first = new byte[limit];
        var length = new int[limit];
        for (int i = 0; i < 256; i++) (suffix[i], first[i], length[i]) = (unchecked((byte)i), unchecked((byte)i), 1);
        int next = 258, bits = 9, previous = -1, written = 0;
        int buffer = 0, held = 0, at = 0;
        while (written < output.Length)
        {
            while (held < bits && at < input.Length)
            {
                buffer = (buffer << 8) | input[at++];
                held += 8;
            }
            if (held < bits) break;
            int code = (buffer >> (held - bits)) & ((1 << bits) - 1);
            held -= bits;
            if (code == end) break;
            if (code == clear)
            {
                (next, bits, previous) = (258, 9, -1);
                continue;
            }
            if (code > next || (previous < 0 && code > 255)) throw new InvalidDataException($"Invalid LZW code: {code}");
            if (previous >= 0 && next < limit)
            {
                prefix[next] = previous;
                first[next] = first[previous];
                suffix[next] = code == next ? first[previous] : first[code];
                length[next] = length[previous] + 1;
                next++;
            }
            int c = code;
            for (int i = written + length[code] - 1; i >= written; i--)
            {
                if (i < output.Length) output[i] = suffix[c];
                c = prefix[c];
            }
            written += length[code];
            previous = code;
            if (next + 1 >= (1 << bits) && bits < 12) bits++;
        }
    }

    private static void PackBits(byte[] input, byte[] output)
    {
        int o = 0;
        for (int i = 0; i < input.Length && o < output.Length;)
        {
            int header = unchecked((sbyte)input[i++]);
            if (header >= 0)
            {
                int n = Math.Min(Math.Min(header + 1, input.Length - i), output.Length - o);
                Array.Copy(input, i, output, o, n);
                i += header + 1;
                o += n;
            }
            else if (header != -128 && i < input.Length)
            {
                int n = Math.Min(1 - header, output.Length - o);
                output.AsSpan(o, n).Fill(input[i++]);
                o += n;
            }
        }
    }
}
