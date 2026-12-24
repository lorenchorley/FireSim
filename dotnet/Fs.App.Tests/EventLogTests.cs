// From src/ui/eventLog.test.ts. The two tests of the browser's PerformanceObserver stay with the page (wwwroot/js/app.js).
namespace Fs.App.Tests;

[TestClass]
public sealed class EventLogTests
{
    private sealed class Clock
    {
        public double T = 1_000_000;
    }

    private static (EventLog Log, Clock Clock) Fresh()
    {
        var clock = new Clock();
        return (new EventLog(40, () => clock.T), clock);
    }

    private static EventLog FortyFive()
    {
        var (log, clock) = Fresh();
        for (var i = 0; i < 45; i++)
        {
            log.Add(EventKind.Run, $"event {i}", i * 60);
            clock.T += 1000;
        }

        return log;
    }

    /// <summary>
    /// What:  after 45 events the ring holds the last 40, the oldest first.
    /// Why:   the statistics screen would grow without limit or show the wrong events.
    /// ELI18: The list keeps only the newest 40 lines.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Add_MoreThanCapacity_KeepsTheLastFortyOldestFirst()
    {
        // Arrange
        var log = FortyFive();

        // Act
        var list = log.List();

        // Assert
        Assert.AreEqual("40 event 5 event 44", $"{list.Count} {list[0].Text} {list[39].Text}");
    }

    /// <summary>
    /// What:  an event carries its wall clock, its run clock and its kind.
    /// Why:   the screen would print the wrong time beside an event.
    /// ELI18: Each line remembers when it happened.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Add_Event_KeepsBothClocks()
    {
        // Arrange
        var log = FortyFive();

        // Act
        var last = log.List()[39];

        // Assert
        Assert.AreEqual(new LogEvent(1_000_000 + 44 * 1000, 44 * 60, EventKind.Run, "event 44"), last);
    }

    /// <summary>
    /// What:  Begin forgets the events and notes when the new run started.
    /// Why:   a new run would show the events of the run before.
    /// ELI18: A new run starts with an empty list.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Begin_AfterAnEvent_EmptiesTheRingAndNotesTheStart()
    {
        // Arrange
        var (log, clock) = Fresh();
        log.Add(EventKind.Run, "old");
        clock.T += 5000;

        // Act
        log.Begin();

        // Assert
        Assert.AreEqual("0 1005000", $"{log.List().Count} {log.RunStartMs}");
    }

    /// <summary>
    /// What:  only the tasks that started inside the window are counted, with their total and the longest.
    /// Why:   the screen would report old slow moments as current ones.
    /// ELI18: The count uses only the last minute.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(100_000, 60_000, 2, 180, 120)]
    [DataRow(100_000, 10_000, 0, 0, 0)]
    public void Recent_Window_CountsOnlyTasksInside(double now, double window, int count, double total, double max)
    {
        // Arrange
        var tasks = new LongTasks();
        tasks.Add(10_000, 80);
        tasks.Add(50_000, 120);
        tasks.Add(70_000, 60);

        // Act
        var recent = tasks.Recent(now, window);

        // Assert
        Assert.AreEqual((count, total, max), recent);
    }

    /// <summary>
    /// What:  a busy stretch keeps the newest 128 tasks.
    /// Why:   the ring would overflow or keep only the oldest tasks.
    /// ELI18: The counter remembers the newest 128 slow moments.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Recent_MoreThan128Tasks_KeepsTheNewest()
    {
        // Arrange
        var tasks = new LongTasks();
        for (var i = 0; i < 200; i++) tasks.Add(i * 100, 50 + i % 2);

        // Act
        var (count, _, max) = tasks.Recent(20_000, 1e9);

        // Assert
        Assert.AreEqual((128, 51.0), (count, max));
    }
}
