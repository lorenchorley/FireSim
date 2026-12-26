using System.Text.RegularExpressions;

namespace Fs.App.Tests;

[TestClass]
public sealed class ThisDeviceTests
{
    /// <summary>
    /// What:  no text of the screens has "this phone" typed in: it takes the word from ThisDevice.
    /// Why:   the Windows program would call the computer a phone, and no other test runs with that word.
    /// ELI18: The same screens run on a phone and on a computer. The text must use the correct word on each.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Texts_ThisPhone_IsNeverTypedIn()
    {
        // Arrange
        var files = Directory.EnumerateFiles(Repo.Folder("dotnet/Fs.App"), "*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Where(f => !Regex.IsMatch(f, @"[\\/](obj|bin)[\\/]") && Path.GetFileName(f) != "ThisDevice.cs");

        // Act
        var typed = files.SelectMany(f => File.ReadLines(f).Where(l => Regex.IsMatch(l, @"^(?!\s*(//|@\*|\*)).*[Tt]his phone\b")).Select(l => $"{Path.GetFileName(f)}: {l.Trim()}")).ToList();

        // Assert
        Assert.IsEmpty(typed, string.Join('\n', typed));
    }
}
