// snapshotHash (src/sim/testing/hash.ts, card T4.1) against the hashes that the TypeScript recorded.
using System.Globalization;
using System.Text;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests;

[TestClass]
public sealed class HashTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>
    /// What:  the hash of a decoded TypeScript snapshot equals the hash that TypeScript computed for it.
    /// Why:   every run comparison uses this hash; another text or order would report false differences.
    /// ELI18: C# and JavaScript calculate the same number for the same snapshot.
    /// </summary>
    [TestMethod]
    [TestCategory("Hash")]
    public void SnapshotHash_CommittedSnapshot_EqualsTheTypeScriptHash()
    {
        // Arrange
        var message = (Sim.FromWorker.Snapshot)Codec.DecodeMessage(Samples.Bytes(Path.Combine(Samples.Frames, "snap.bin.gz")));
        uint expected = uint.Parse(File.ReadAllText(Path.Combine(Samples.Frames, "snap.hash.txt")).Trim(), CultureInfo.InvariantCulture);

        // Act
        uint hash = Hash.SnapshotHash(message.SimSnapshot);

        // Assert
        Assert.AreEqual(expected, hash);
    }

    /// <summary>
    /// What:  every recorded snapshot (FIX/snaps) has the hash of its hashes.json.
    /// Why:   the large snapshots have fields that the small one does not have.
    /// ELI18: C# calculates the same number as JavaScript for each saved snapshot.
    /// </summary>
    [TestMethod]
    [TestCategory("Hash")]
    public void SnapshotHash_RecordedSnapshots_EqualTheRecordedHashes()
    {
        // Arrange
        var files = Samples.Recorded("snap-*.bin");
        if (files.Count == 0) Assert.Inconclusive("No snapshot recordings: set FIX (its snaps/ is made by ts-export with --keep all).");

        // Act
        var differences = new List<string>();
        foreach (string file in files)
        {
            var hashes = (OrderedDictionary<string, object?>)Tree.Parse(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(file)!, "hashes.json")))!;
            string time = Path.GetFileNameWithoutExtension(file)["snap-".Length..];
            var message = (Sim.FromWorker.Snapshot)Codec.DecodeMessage(File.ReadAllBytes(file));
            uint hash = Hash.SnapshotHash(message.SimSnapshot);
            if (hash != (double)hashes[time]!) differences.Add($"{file}: {hash}, TypeScript {hashes[time]}");
        }

        // Assert
        TestContext.WriteLine($"{files.Count} snapshots");
        Assert.IsEmpty(differences, string.Join('\n', differences.Take(5)));
    }

    private static OrderedDictionary<string, object?> OneFloat(float x) => new() { ["a"] = new[] { x } };

    private static SimSnapshot Committed() =>
        ((Sim.FromWorker.Snapshot)Codec.DecodeMessage(Samples.Bytes(Path.Combine(Samples.Frames, "snap.bin.gz")))).SimSnapshot;

    /// <summary>
    /// What:  any NaN in a typed array gives the same hash.
    /// Why:   NaN bits differ between engines; equal runs would look different.
    /// ELI18: Two "not a number" values count as equal.
    /// </summary>
    [TestMethod]
    [TestCategory("Hash")]
    public void SnapshotHash_NaNWithAPayload_EqualsThatOfAnyNaN()
    {
        // Arrange
        float payload = BitConverter.UInt32BitsToSingle(0x7fc00001);

        // Act
        uint hash = Hash.SnapshotHash(OneFloat(payload));

        // Assert
        Assert.AreEqual(Hash.SnapshotHash(OneFloat(float.NaN)), hash);
    }

    /// <summary>
    /// What:  -0 in a typed array does not give the hash of 0.
    /// Why:   the sign of zero changes later results.
    /// ELI18: Zero and minus zero count as different.
    /// </summary>
    [TestMethod]
    [TestCategory("Hash")]
    public void SnapshotHash_MinusZero_DiffersFromThatOfZero()
    {
        // Arrange
        uint zero = Hash.SnapshotHash(OneFloat(0f));

        // Act
        uint minusZero = Hash.SnapshotHash(OneFloat(-0f));

        // Assert
        Assert.AreNotEqual(zero, minusZero);
    }

    /// <summary>
    /// What:  the wall-clock time per simulated minute does not change the hash.
    /// Why:   two equal runs on two computers would look different.
    /// ELI18: The hash ignores the speed of the computer.
    /// </summary>
    [TestMethod]
    [TestCategory("Hash")]
    public void SnapshotHash_OtherMsPerSimMinute_IsTheSame()
    {
        // Arrange
        SimSnapshot snapshot = Committed();
        uint before = Hash.SnapshotHash(snapshot);

        // Act
        snapshot.Stats.MsPerSimMinute += 1000;

        // Assert
        Assert.AreEqual(before, Hash.SnapshotHash(snapshot));
    }

    /// <summary>
    /// What:  the engine card does not change the hash.
    /// Why:   it describes the device, so two equal runs on two devices would look different.
    /// ELI18: The hash ignores the description of the computer.
    /// </summary>
    [TestMethod]
    [TestCategory("Hash")]
    public void SnapshotHash_NoEngineCard_IsTheSame()
    {
        // Arrange
        SimSnapshot snapshot = Committed();
        uint before = Hash.SnapshotHash(snapshot);

        // Act
        snapshot.Engine = null;

        // Assert
        Assert.AreEqual(before, Hash.SnapshotHash(snapshot));
    }
}
