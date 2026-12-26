// When the host asks for a collection of memory.
namespace Fs.Host.Tests;

[TestClass]
public class PictureMemoryTests
{
    private long _allocated;
    private int _collections;
    private int _givenBack;

    private PictureMemory Make() => new(() => _allocated, () => _collections++, () => _givenBack++);

    /// <summary>
    /// What:  a picture sent after less memory than the limit was used.
    /// Why:   the host would collect for every small message and slow the simulation down.
    /// ELI18: The host used little memory. It does not clean.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public void FramePosted_BelowTheLimit_DoesNotCollect()
    {
        // Arrange
        var memory = Make();
        _allocated = PictureMemory.EveryBytes - 1;

        // Act
        memory.FramePosted();

        // Assert
        Assert.AreEqual(0, _collections);
    }

    /// <summary>
    /// What:  the pictures of a long run.
    /// Why:   without the regular collection a run on a fine grid takes 300 MiB more than it needs.
    /// ELI18: Each time the host used the limit of new memory, it cleans one time.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public void FramePosted_DuringALongRun_CollectsOncePerLimit()
    {
        // Arrange
        var memory = Make();

        // Act
        for (var i = 0; i < 8; i++)
        {
            _allocated += PictureMemory.EveryBytes / 2;
            memory.FramePosted();
        }

        // Assert
        Assert.AreEqual(4, _collections);
    }

    /// <summary>
    /// What:  the end of the only session.
    /// Why:   an idle host would keep the memory of the last simulation, 650 MiB on a fine grid, until the next one.
    /// ELI18: No simulation is left. The host gives the memory back to the computer.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public void SessionEnded_NoOtherSession_GivesTheMemoryBack()
    {
        // Arrange
        var memory = Make();
        memory.SessionStarted();

        // Act
        memory.SessionEnded();

        // Assert
        Assert.AreEqual((0, 1), (_collections, _givenBack));
    }

    /// <summary>
    /// What:  the end of one session while another one runs.
    /// Why:   to give the memory back stops every simulation for a moment, which the other user would see.
    /// ELI18: One simulation stays. The host cleans, but it does not stop that simulation.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public void SessionEnded_WithAnotherSession_OnlyCollects()
    {
        // Arrange
        var memory = Make();
        memory.SessionStarted();
        memory.SessionStarted();

        // Act
        memory.SessionEnded();

        // Assert
        Assert.AreEqual((1, 0), (_collections, _givenBack));
    }
}
