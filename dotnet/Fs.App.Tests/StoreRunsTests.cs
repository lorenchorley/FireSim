// The run on screen as a stored run, and the kept copy of it. New in .NET.
using Fs.App.Analysis;
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

[TestClass]
public sealed class StoreRunsTests
{
    private static SnapshotRun Run(double upTo) => new("This run", SnapshotStoreTests.History(upTo), new FrameEncoder());

    /// What:  the stored run gives one picture for each time that the history holds.
    /// Why:   the replay would show the wrong time, or no picture.
    /// ELI18: Each time of the list has its own picture.
    [TestMethod]
    [TestCategory("History")]
    public async Task Frame_EachTimeOfTheHistory_GivesThePictureOfThatTime()
    {
        // Arrange
        var run = Run(600);
        // Act
        var times = new List<double>();
        for (var i = 0; i < run.Times.Count; i++) times.Add((await run.Snapshot(i)).Time);
        // Assert
        CollectionAssert.AreEqual(Enumerable.Range(0, 11).Select(i => i * 60d).ToArray(), times);
    }

    /// What:  the kept copy holds as many pictures as the byte budget allows, the first and the last among them.
    /// Why:   the copy would take memory without limit.
    /// ELI18: A small budget keeps few pictures. The end of the run is always there.
    [TestMethod]
    [TestCategory("History")]
    public async Task Of_BudgetOfThreePictures_KeepsTheFirstOneInTheMiddleAndTheLast()
    {
        // Arrange
        var run = Run(600);
        var one = (await run.Frame(run.Times.Count - 1)).Length;
        // Act
        var kept = await KeptRun.Of("The kept run", run, 3.5 * one);
        // Assert
        Assert.AreEqual(3, kept.Times.Count);
        Assert.AreEqual(0, kept.Times[0]);
        Assert.AreEqual(600, kept.Times[^1]);
        Assert.IsLessThanOrEqualTo(3.5 * one, kept.Bytes);
    }

    /// What:  a budget smaller than one picture keeps the last picture only.
    /// Why:   "Keep this run" would give an empty run, and the comparison would fail.
    /// ELI18: With a very small budget, we keep the end of the run.
    [TestMethod]
    [TestCategory("History")]
    public async Task Of_BudgetUnderOnePicture_KeepsTheLastPicture()
    {
        // Arrange
        var run = Run(600);
        // Act
        var kept = await KeptRun.Of("The kept run", run, 1);
        // Assert
        CollectionAssert.AreEqual(new[] { 600d }, kept.Times.ToArray());
    }

    /// What:  a long run with a large budget keeps at most 24 pictures, in time order.
    /// Why:   keeping a run would take a long time on a phone.
    /// ELI18: We keep not more than 24 pictures.
    [TestMethod]
    [TestCategory("History")]
    public async Task Of_LongRunWithLargeBudget_KeepsAtMostTwentyFourPictures()
    {
        // Arrange
        var run = Run(3000);
        // Act
        var kept = await KeptRun.Of("The kept run", run, 1e12);
        // Assert
        Assert.AreEqual(KeptRun.MostPictures, kept.Times.Count);
        CollectionAssert.AreEqual(kept.Times.Order().Distinct().ToArray(), kept.Times.ToArray());
    }
}
