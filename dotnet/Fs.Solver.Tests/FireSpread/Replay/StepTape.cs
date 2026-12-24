// The probes' steps.json (ts-export/probes/install.ts): after every step, a hash of each fire array and the draws of the fire stream.
using System.Runtime.InteropServices;
using System.Text.Json;
using Fs.Solver.Core;

namespace Fs.Solver.Tests.FireSpread;

internal sealed class StepTape
{
    private const uint Increment = 0x6D2B79F5;
    private readonly JsonElement _steps;
    private readonly uint _seed;
    private readonly uint _inverse;

    public StepTape(string path)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(path));
        _steps = doc.RootElement.GetProperty("steps").Clone();
        // The fire stream is seeded with seed + 1; a zero seed starts from a constant (core/rng.ts).
        uint s = unchecked((uint)(doc.RootElement.GetProperty("seed").GetInt64() + 1));
        _seed = s == 0 ? 0x9e3779b9 : s;
        // Newton's iteration for the inverse of the increment modulo 2^32: the state gives the number of draws.
        uint x = Increment;
        for (int i = 0; i < 5; i++) x = unchecked(x * (2 - Increment * x));
        _inverse = x;
    }

    public IEnumerable<string> Differences(int step, FireField f, uint rngState)
    {
        if (step >= _steps.GetArrayLength())
        {
            yield return $"steps.json has no step {step}";
            yield break;
        }
        JsonElement want = _steps[step];
        JsonElement fire = want.GetProperty("fire");
        (string Name, byte[] Bytes)[] arrays =
        [
            ("arrivalTime", Bytes(f.ArrivalTime)), ("burnState", f.BurnState), ("ros", Bytes(f.Ros)), ("intensity", Bytes(f.Intensity)),
            ("flameHeight", Bytes(f.FlameHeight)), ("spreadDir", Bytes(f.SpreadDir)), ("driver", f.Driver), ("phase", f.Phase),
        ];
        foreach (var (name, bytes) in arrays)
        {
            string hash = Fnv(bytes);
            if (fire.GetProperty(name).GetProperty("h").GetString() != hash) yield return $"steps.json step {step}: {name} differs";
        }
        uint draws = unchecked((rngState - _seed) * _inverse);
        uint expected = want.GetProperty("draws").GetProperty("fire").GetUInt32();
        if (draws != expected) yield return $"steps.json step {step}: {draws} fire draws, not {expected}";
    }

    private static byte[] Bytes(float[] a)
    {
        float[] copy = [.. a];
        float nan = BitConverter.Int32BitsToSingle(0x7FC00000);
        for (int i = 0; i < copy.Length; i++) if (float.IsNaN(copy[i])) copy[i] = nan;
        return MemoryMarshal.AsBytes<float>(copy).ToArray();
    }

    private static string Fnv(byte[] bytes)
    {
        uint h = 0x811c9dc5;
        foreach (byte b in bytes) h = unchecked((h ^ b) * 16777619);
        return h.ToString("x8");
    }
}
