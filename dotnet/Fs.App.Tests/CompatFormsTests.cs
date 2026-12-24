// The part of NFKC that pasted positions and addresses need (CompatForms.cs).
namespace Fs.App.Tests;

[TestClass]
public sealed class CompatFormsTests
{
    /// <summary>
    /// What:  full-width, superscript and mathematical digit forms become the plain characters, and other text stays.
    /// Why:   the solution has no Unicode data, so a link or a position typed in these forms would not be read.
    /// ELI18: Wide letters and small digits become the usual ones.
    /// </summary>
    [TestMethod]
    [TestCategory("MapLinks")]
    [DataRow("ｇｏｏｇｌｅ．ｃｏｍ", "google.com")]
    [DataRow("－３３．５，１５０", "-33.5,150")]
    [DataRow("x²₃…", "x23...")]
    [DataRow("\U0001D7CF\U0001D7D0", "12")]
    [DataRow("Królowa 33° S \U0001F525", "Królowa 33° S \U0001F525")]
    public void Plain_CompatibilityForm_GivesPlainText(string input, string expected)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var actual = CompatForms.Plain(input);

        // Assert
        Assert.AreEqual(expected, actual);
    }
}
