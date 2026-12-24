// snapshotHash (src/sim/testing/hash.ts, card T4.1) against the hashes that the TypeScript recorded.
using System.Globalization;
using System.Text;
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

    /// <summary>
    /// What:  any NaN in a typed array gives the same hash, and -0 does not give the hash of 0.
    /// Why:   NaN bits differ between engines, and the sign of zero changes later results.
    /// ELI18: Two "not a number" values count as equal. Zero and minus zero count as different.
    /// </summary>
    [TestMethod]
    [TestCategory("Hash")]
    public void SnapshotHash_NaNAndMinusZero_NaNIsCanonicalAndZeroKeepsItsSign()
    {
        // Arrange
        static OrderedDictionary<string, object?> Of(float x) => new() { ["a"] = new[] { x } };

        // Act
        uint quiet = Hash.SnapshotHash(Of(float.NaN));
        uint payload = Hash.SnapshotHash(Of(BitConverter.UInt32BitsToSingle(0x7fc00001)));

        // Assert
        Assert.AreEqual(quiet, payload);
        Assert.AreNotEqual(Hash.SnapshotHash(Of(0f)), Hash.SnapshotHash(Of(-0f)));
    }

    /// <summary>
    /// What:  the engine card and the wall-clock time do not change the hash.
    /// Why:   two equal runs on two computers would look different.
    /// ELI18: The hash ignores the speed of the computer.
    /// </summary>
    [TestMethod]
    [TestCategory("Hash")]
    public void SnapshotHash_WallClockFields_AreSkipped()
    {
        // Arrange
        var message = (Sim.FromWorker.Snapshot)Codec.DecodeMessage(Samples.Bytes(Path.Combine(Samples.Frames, "snap.bin.gz")));
        uint before = Hash.SnapshotHash(message.SimSnapshot);

        // Act
        message.SimSnapshot.Stats.MsPerSimMinute += 1000;
        message.SimSnapshot.Engine = null;

        // Assert
        Assert.AreEqual(before, Hash.SnapshotHash(message.SimSnapshot));
    }
}
