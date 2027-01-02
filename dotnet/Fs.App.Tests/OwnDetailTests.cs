// The finer grids in a program that runs them with its own engine: the choice, the look at the free memory, the expected time.
using Fs.App.Contracts;
using Fs.Solver.Core;

namespace Fs.App.Tests;

[TestClass]
public sealed class OwnDetailTests
{
    private const double GIB = 1024d * 1024 * 1024;

    private sealed class Computer(double? free = null) : IOwnFinerGrids
    {
        public double? FreeMemory() => free;
    }

    /// <summary>The speeds kept after a run of 10 m cells over 6 km with the fast tier, that computed 812.4 s of fire a second.</summary>
    private static double? KeptAfter(double fireS, IOwnFinerGrids? own)
    {
        var scenario = Make.Scenario();
        scenario.Extent = 6000;
        scenario.Options.FireCellSize = 10;
        var newest = Make.Snapshot(fireS);
        newest.Engine = ModelInfoTests.Engine();
        var speeds = new OwnSpeeds(new Prefs(new MemoryPreferenceStore()), own);
        speeds.Keep(scenario, newest);
        return speeds.Of(10, 6000, QualityTier.Fast);
    }

    /// <summary>
    /// What:  a finer level applies when the program runs it itself and no desktop is there.
    /// Why:   the Windows program would offer 10 m on Setup and build 30 m.
    /// ELI18: The Windows program can calculate the fine grids. It must use the grid that the person chose.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void ChosenDetail_OwnEngine_IsTheLevelChosen()
    {
        // Arrange
        var detail = new DesktopDetailChoice(new DesktopSlot(), new Computer());
        detail.State.Set(s => s with { Level = DetailChoice.Finest });
        // Act
        var chosen = detail.ChosenDetail();
        // Assert
        Assert.AreEqual(DesktopDetailLevel.Finest, chosen);
    }

    /// <summary>
    /// What:  a run that fits in the free memory is not refused, and one that does not fit is.
    /// Why:   the computer would run out of memory in the middle of a simulation, or a good computer would refuse to start.
    /// ELI18: A fine grid needs much memory. The program starts only when the computer has enough of it.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(DetailChoice.Finest, 8.0, false)]
    [DataRow(DetailChoice.Finest, 1.5, true)]
    [DataRow(DetailChoice.Finer, 1.5, false)]
    [DataRow(DetailChoice.Standard, 0.1, false)]
    public void MemoryRefusalOf_FreeMemory_RefusesOnlyWhatDoesNotFit(DetailChoice level, double freeGb, bool refused)
    {
        // Arrange
        var free = freeGb * GIB;
        // Act
        var refusal = OwnDetail.MemoryRefusalOf(level, 6, false, free);
        // Assert
        Assert.AreEqual(refused, refusal is not null);
    }

    /// <summary>
    /// What:  the level offered in place of the 10 m grid.
    /// Why:   the button would offer a grid that does not fit either.
    /// ELI18: When the finest grid is too big, the program offers the next one that has room.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(1.5, DetailChoice.Finer)]
    [DataRow(0.5, DetailChoice.Standard)]
    public void MemoryRefusalOf_ShortOfMemory_OffersTheFinestLevelThatFits(double freeGb, DetailChoice expected)
    {
        // Arrange
        var free = freeGb * GIB;
        // Act
        var refusal = OwnDetail.MemoryRefusalOf(DetailChoice.Finest, 6, false, free);
        // Assert
        Assert.AreEqual(expected, refusal!.Instead);
    }

    /// <summary>
    /// What:  the standard detail in a nearly full computer gets a word, and in one with room none.
    /// Why:   a run would start in a full computer without a word, or a good computer would show a warning for nothing.
    /// ELI18: When little memory is free, the program warns the person. It still lets the person start.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(0.5, true)]
    [DataRow(4.0, false)]
    public void NearlyFull_StandardDetail_WarnsOnlyWhenMemoryIsShort(double freeGb, bool warned)
    {
        // Arrange
        var free = freeGb * GIB;
        // Act
        var word = OwnDetail.NearlyFull(DetailChoice.Standard, 6, false, free);
        // Assert
        Assert.AreEqual(warned, word is not null);
    }

    /// <summary>
    /// What:  a run that fits without the looks of the map does not fit with them when the memory is just enough.
    /// Why:   Setup would start a run that fills the computer, because the looks take memory that nobody counted.
    /// ELI18: A nicer picture needs more memory. The program counts this memory before it starts.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(false, false)]
    [DataRow(true, true)]
    public void MemoryRefusalOf_MemoryJustEnoughForThePlainMap_RefusesOnlyWithLooks(bool looks, bool refused)
    {
        // Arrange
        var free = OwnDetail.MemoryNeeded(DetailChoice.Finer, 6, looks: false);
        // Act
        var refusal = OwnDetail.MemoryRefusalOf(DetailChoice.Finer, 6, looks, free);
        // Assert
        Assert.AreEqual(refused, refusal is not null);
    }

    /// <summary>
    /// What:  a computer that does not say how much memory is free.
    /// Why:   the finer grids would be closed there for no reason.
    /// ELI18: When the program cannot read the free memory, it does not stop the person.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void MemoryRefusalOf_UnknownMemory_RefusesNothing()
    {
        // Arrange
        double? free = null;
        // Act
        var refusal = OwnDetail.MemoryRefusalOf(DetailChoice.Finest, 9, false, free);
        // Assert
        Assert.IsNull(refusal);
    }

    /// <summary>
    /// What:  the expected time after a run of the same kind on this computer: 6 h of fire at 60 times the real speed is 6 min.
    /// Why:   a slow computer would promise the time of a fast one for ever.
    /// ELI18: The program remembers how fast the last run was. It uses that speed to say how long the next one takes.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void ExpectedTime_AfterARunOfThisKind_UsesItsSpeed()
    {
        // Arrange
        var plan = new RunPlan(6, 10, 6, TierRequest.Fast);
        // Act
        var words = OwnDetail.ExpectedTime(plan, (_, _, _) => 60);
        // Assert
        Assert.StartsWith("Expected calculation time: about 6\u00a0min for 6\u00a0h of fire (measured in your last run of this kind).", words);
    }

    /// <summary>
    /// What:  the expected time says where it comes from when this computer has no run of the kind yet.
    /// Why:   the time of another computer would be read as a promise.
    /// ELI18: Before the first run, the time comes from another computer. The program says so.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void ExpectedTime_NoRunYet_SaysItIsFromOneComputer()
    {
        // Arrange
        var plan = new RunPlan(6, 10, 6, TierRequest.Fast);
        // Act
        var words = OwnDetail.ExpectedTime(plan, (_, _, _) => null);
        // Assert
        Assert.Contains("(measured on one computer; this one can be faster or slower)", words);
    }

    /// <summary>
    /// What:  the High 3-D air is kept only for the finer grids where it was measured to be bearable.
    /// Why:   a run over a large area with 10 m cells would take longer than the fire itself is watched.
    /// ELI18: The best air model is very slow with a very fine grid. For a large area the program uses the standard air model.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(DetailChoice.Finest, 3.0, TierRequest.High, TierRequest.High)]
    [DataRow(DetailChoice.Finest, 6.0, TierRequest.High, TierRequest.Standard)]
    [DataRow(DetailChoice.Finer, 6.0, TierRequest.High, TierRequest.High)]
    [DataRow(DetailChoice.Finer, 9.0, TierRequest.High, TierRequest.Standard)]
    [DataRow(DetailChoice.Finest, 9.0, TierRequest.Fast, TierRequest.Fast)]
    [DataRow(DetailChoice.Standard, 9.0, TierRequest.High, TierRequest.High)]
    public void TierFor_LevelAndArea_LeavesOutHighWhereItIsTooSlow(DetailChoice level, double km, TierRequest asked, TierRequest expected)
    {
        // Arrange
        TierRequest? tier = asked;
        // Act
        var built = OwnDetail.TierFor(level, km, tier);
        // Assert
        Assert.AreEqual(expected, built);
    }

    /// <summary>
    /// What:  the speed that is remembered after a run of one hour of fire.
    /// Why:   Setup would never learn how fast this computer is.
    /// ELI18: After a run, the program writes down its speed for the next time.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void Keep_AfterAnHourOfFire_RemembersTheSpeed()
    {
        // Arrange
        var own = new Computer();
        // Act
        var speed = KeptAfter(3600, own);
        // Assert
        Assert.AreEqual(812.4, speed);
    }

    /// <summary>
    /// What:  a run that is too short, and a program that does not run the finer grids, keep no speed.
    /// Why:   the slow first minutes of a run, or the storage of a phone, would be used for a number that says nothing.
    /// ELI18: A very short run does not show how fast the computer is. The program does not remember it.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(600.0, true)]
    [DataRow(3600.0, false)]
    public void Keep_ShortRunOrOtherProgram_RemembersNothing(double fireS, bool own)
    {
        // Arrange
        var computer = own ? new Computer() : null;
        // Act
        var speed = KeptAfter(fireS, computer);
        // Assert
        Assert.IsNull(speed);
    }
}
