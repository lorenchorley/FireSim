// The depth network: which files it needs, how they are fetched and checked, and how it is run (ONNX Runtime, processor only).
// The answer is always "nearness": larger = nearer, meant to be a straight-line function of 1/distance.
using System.Security.Cryptography;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Fs.Cliffs;

/// <summary>Nearness for each pixel of a map that covers the whole photo.</summary>
public sealed record Nearness(int Width, int Height, float[] Values, string ModelId, string Revision, string Sha256)
{
    public Nearness ResizedTo(int w, int h) => this with { Width = w, Height = h, Values = Picture.Resample(Values, Width, Height, w, h) };
}

public interface IDepthNetwork
{
    Nearness Estimate(Picture photo, CancellationToken stop = default);
}

public sealed record ModelFile(string Name, Uri Source, long Bytes, string Sha256);

/// <param name="GivesDistance">The network gives distance and not nearness: it is turned over.</param>
/// <param name="LongSide">Longest side of the picture given to the network. Multiples of 14.</param>
/// <param name="Square">The network wants a square: the picture is stretched into it.</param>
public sealed record DepthModel(string Id, string Revision, string Licence, string LicenceSource, ModelFile[] Files, bool GivesDistance, int LongSide, bool Square = false)
{
    static ModelFile File(string repo, string revision, string path, string name, long bytes, string sha) =>
        new(name, new Uri($"https://huggingface.co/{repo}/resolve/{revision}/{path}"), bytes, sha);

    /// <summary>Depth Anything V2 Small. Licence as listed on both model pages on 2026-12-24.</summary>
    public static readonly DepthModel V2Small = new("depth-anything-v2-small", "4472b7362082ad9968fee890ca0f1e5aca36b93d", "Apache-2.0", "https://huggingface.co/depth-anything/Depth-Anything-V2-Small",
        [File("onnx-community/depth-anything-v2-small", "4472b7362082ad9968fee890ca0f1e5aca36b93d", "onnx/model.onnx", "model.onnx", 99060839, "afb6a5c28f3b6bf1618c6e43f02073ef9dfdc70e937502d51603e57b0a1df10c")], false, 1036);

    /// <summary>Depth Anything 3 Small.</summary>
    public static readonly DepthModel V3Small = new("depth-anything-v3-small", "0b6a7f3bf5595f9950b91389e0da3a0de130324c", "Apache-2.0", "https://huggingface.co/depth-anything/DA3-SMALL",
        [File("onnx-community/depth-anything-v3-small", "0b6a7f3bf5595f9950b91389e0da3a0de130324c", "onnx/model.onnx", "model.onnx", 640691, "396008798244a074297fd88e450433b1357fc687f534939375c804ded86e7b2a"),
         File("onnx-community/depth-anything-v3-small", "0b6a7f3bf5595f9950b91389e0da3a0de130324c", "onnx/model.onnx_data", "model.onnx_data", 104702464, "802bb24741e67f5bb2b369fc64d40afe11439cc895d676d658d65cfb75c9860f")], true, 1008);

    /// <summary>Depth Anything 3 Base.</summary>
    public static readonly DepthModel V3Base = new("depth-anything-v3-base", "c56b234c94b459a116d5dc782edf4f2db5889276", "Apache-2.0", "https://huggingface.co/depth-anything/DA3-BASE",
        [File("onnx-community/depth-anything-v3-base", "c56b234c94b459a116d5dc782edf4f2db5889276", "onnx/model.onnx", "model.onnx", 646912, "d9e7775d8b0340ce9416cfdb4356651ef72abab75eb1485f0aeefa352d78255c"),
         File("onnx-community/depth-anything-v3-base", "c56b234c94b459a116d5dc782edf4f2db5889276", "onnx/model.onnx_data", "model.onnx_data", 412068352, "09de4dcff3fefe48b04fedbf146151f3339e6115416a72bf9b36dee3aafd03bd")], true, 1008);

    /// <summary>Depth Anything 3 Mono Large, the study's choice, with weights in 16-bit numbers.</summary>
    public static readonly DepthModel V3MonoLarge = new("depth-anything-v3-mono-large-fp16", "17ee0593a09b26b69e0922f1e794fa32b025349e", "Apache-2.0", "https://huggingface.co/depth-anything/DA3MONO-LARGE",
        [File("Jens-Duttke/Depth-Anything-3-MONO-ONNX", "17ee0593a09b26b69e0922f1e794fa32b025349e", "da-v3-mono-large_fp16_opset21_optimized.onnx", "model.onnx", 687732291, "33f7e4e609bb13ba7874edcc274a92a6ca5cbea8d1c54abeb1dbb2e7441fb764")], false, 1036, true);

    public static readonly DepthModel[] All = [V2Small, V3Small, V3Base, V3MonoLarge];
    public static readonly DepthModel Default = V2Small;

    public long TotalBytes => Files.Sum(f => f.Bytes);
}

/// <summary>What the user is asked before the network is fetched.</summary>
public sealed record DownloadQuestion(string ModelId, string Licence, long Bytes, string Host, IReadOnlyList<Uri> Sources);

/// <summary>Keeps networks in a folder of the application. A file is used only when its size and SHA-256 are right.</summary>
public sealed class ModelStore(string folder, HttpClient? http = null)
{
    string PathOf(DepthModel m, ModelFile f) => Path.Combine(folder, m.Id, m.Revision[..12], f.Name);

    /// <summary>Path of the network's main file, or null when a file is missing or not right.</summary>
    public string? Find(DepthModel m)
    {
        foreach (var f in m.Files) if (!IsRight(PathOf(m, f), f)) return null;
        return PathOf(m, m.Files[0]);
    }

    static bool IsRight(string path, ModelFile f)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != f.Bytes) return false;
        using var s = info.OpenRead();
        return Convert.ToHexStringLower(SHA256.HashData(s)) == f.Sha256;
    }

    /// <summary>Fetches what is missing after <paramref name="agree"/> has said yes. No callback or a no: nothing is fetched, and the answer is null.</summary>
    public async Task<string?> GetAsync(DepthModel m, Func<DownloadQuestion, Task<bool>>? agree, IProgress<double>? progress = null, CancellationToken stop = default)
    {
        if (Find(m) is { } ready) return ready;
        if (m.Licence != "Apache-2.0") throw new CliffException("Only networks under the Apache-2.0 licence may be used.");
        if (http is null || agree is null || !await agree(new(m.Id, m.Licence, m.TotalBytes, m.Files[0].Source.Host, [.. m.Files.Select(f => f.Source)]))) return null;
        long done = 0;
        foreach (var f in m.Files)
        {
            string path = PathOf(m, f), part = path + ".part";
            if (IsRight(path, f)) { done += f.Bytes; continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            try
            {
                using var answer = await http.GetAsync(f.Source, HttpCompletionOption.ResponseHeadersRead, stop);
                answer.EnsureSuccessStatusCode();
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long got = 0;
                await using (var from = await answer.Content.ReadAsStreamAsync(stop))
                await using (var to = File.Create(part))
                {
                    var buffer = new byte[1 << 17];
                    for (int n; (n = await from.ReadAsync(buffer, stop)) > 0;)
                    {
                        got += n;
                        if (got > f.Bytes) throw new CliffException("The depth network that came is larger than expected. It was not kept.");
                        hash.AppendData(buffer, 0, n);
                        await to.WriteAsync(buffer.AsMemory(0, n), stop);
                        progress?.Report((done + got) / (double)m.TotalBytes);
                    }
                }
                if (got != f.Bytes || Convert.ToHexStringLower(hash.GetHashAndReset()) != f.Sha256) throw new CliffException("The depth network that came is not the expected file. It was not kept.");
                File.Move(part, path, true);
                done += f.Bytes;
            }
            catch (HttpRequestException) { throw new CliffException("The depth network could not be fetched. Check the internet connection."); }
            finally { if (File.Exists(part)) File.Delete(part); }
        }
        return PathOf(m, m.Files[0]);
    }
}

public sealed class OnnxDepthNetwork : IDepthNetwork, IDisposable
{
    readonly InferenceSession _session;
    readonly DepthModel _model;
    readonly string _input, _output;
    readonly int _rank;
    readonly bool _half;

    public OnnxDepthNetwork(DepthModel model, string path, int threads = 4)
    {
        _model = model;
        using var o = new SessionOptions { IntraOpNumThreads = Math.Clamp(threads, 1, Math.Min(6, Environment.ProcessorCount)), InterOpNumThreads = 1, LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR };
        _session = new InferenceSession(path, o);
        _input = _session.InputNames[0];
        var meta = _session.InputMetadata[_input];
        _rank = meta.Dimensions.Length;
        _half = meta.ElementDataType == TensorElementType.Float16;
        _output = _session.OutputNames.FirstOrDefault(n => n.Contains("depth", StringComparison.OrdinalIgnoreCase)) ?? _session.OutputNames[0];
    }

    public string ModelId => _model.Id;

    public string Describe() => $"in: {string.Join(", ", _session.InputMetadata.Select(m => $"{m.Key} {m.Value.ElementDataType} [{string.Join(",", m.Value.Dimensions)}]"))}; out: {string.Join(", ", _session.OutputMetadata.Select(m => $"{m.Key} {m.Value.ElementDataType} [{string.Join(",", m.Value.Dimensions)}]"))}";

    public Nearness Estimate(Picture photo, CancellationToken stop = default)
    {
        double scale = (double)_model.LongSide / Math.Max(photo.Width, photo.Height);
        int Side(int n) => _model.Square ? _model.LongSide : Math.Max(14, (int)Math.Round(n * scale / 14) * 14);
        int w = Side(photo.Width), h = Side(photo.Height);
        var p = photo.Resized(w, h);
        float[] mean = [0.485f, 0.456f, 0.406f], spread = [0.229f, 0.224f, 0.225f];
        var x = new float[3 * w * h];
        for (int c = 0; c < 3; c++)
            for (int k = 0; k < w * h; k++) x[c * w * h + k] = (p.Rgb[k * 3 + c] / 255f - mean[c]) / spread[c];
        long[] shape = _rank == 5 ? [1, 1, 3, h, w] : [1, 3, h, w];
        using var input = _half ? OrtValue.CreateTensorValueFromMemory(Array.ConvertAll(x, v => (Float16)v), shape) : OrtValue.CreateTensorValueFromMemory(x, shape);
        using var options = new RunOptions();
        using var cancel = stop.Register(() => options.Terminate = true);
        float[] y;
        try
        {
            using var result = _session.Run(options, [_input], [input], [_output]);
            var info = result[0].GetTensorTypeAndShape();
            y = info.ElementDataType == TensorElementType.Float16 ? Array.ConvertAll(result[0].GetTensorDataAsSpan<Float16>().ToArray(), v => (float)v) : result[0].GetTensorDataAsSpan<float>().ToArray();
            if (y.Length != w * h) throw new CliffException($"The depth network gave {y.Length} values for a picture of {w} x {h}.");
        }
        catch (OnnxRuntimeException) { stop.ThrowIfCancellationRequested(); throw; }
        if (_model.GivesDistance) for (int k = 0; k < y.Length; k++) y[k] = 1 / Math.Max(y[k], 1e-4f);
        foreach (float v in y) if (!float.IsFinite(v)) throw new CliffException("The depth network gave values that are not numbers.");
        return new(w, h, y, _model.Id, _model.Revision, _model.Files[^1].Sha256);
    }

    public void Dispose() => _session.Dispose();
}
