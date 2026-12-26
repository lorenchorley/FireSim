// Condition 3 of CONTRACT.md, section 8, for the cliff rule: how much the number of opened cells depends on each limit.
using Fs.Solver.Fire;
using Fs.Solver.Tests.Cliffs;

namespace Fs.Solver.Tests.Studies;

[TestClass]
public sealed class CliffLimitsStudy
{
    /// <summary>
    /// What:  the opened cells at the three sites with each limit of the rule a little lower and a little higher, one at a time.
    /// Why:   the dependence of the counts on three chosen numbers would not be known.
    /// ELI18: We move each limit a little. We count again.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    public void OpenWalls_EachLimitMoved_WritesTheCounts()
    {
        // Arrange
        StudyOut.Folder();
        (string, CliffOpeningParams)[] cases =
        [
            ("as specified", new()), ("cover 0.6", new() { MinCover = 0.6f }), ("cover 0.8", new() { MinCover = 0.8f }),
            ("slope 55", new() { MaxSlopeDeg = 55 }), ("slope 65", new() { MaxSlopeDeg = 65 }),
            ("cliff share 0.2", new() { MaxCliffFraction = 0.2f }), ("cliff share 0.4", new() { MaxCliffFraction = 0.4f }),
        ];
        List<string> lines = ["limits,site,walls,opened,left,added,still_bare"];

        // Act
        foreach (var (name, p) in cases)
            foreach (string site in new[] { "katoomba", "kanangra", "grose" })
            {
                CliffRuleTests.SiteCount c = CliffRuleTests.Count(site, p);
                lines.Add($"{name},{site},{c.Walls},{c.Opened},{c.Left},{c.Added},{c.StillBare}");
            }

        // Assert
        StudyOut.Write("cliff-limits.csv", lines);
        Assert.HasCount(1 + cases.Length * 3, lines);
    }
}
