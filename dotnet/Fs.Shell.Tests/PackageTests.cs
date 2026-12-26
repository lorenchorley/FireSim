// The manifest of the phone application against the Capacitor application's, and the contents of a built package.
// The package tests need FS_APK (the .apk) and FS_AAPT2 (the aapt2 of the Android build tools); without they are inconclusive.
using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Fs.Shell.Tests;

[TestClass]
public sealed partial class PackageTests
{
    private const string Capacitor = "android/app/src/main/AndroidManifest.xml";
    private const string Shell = "dotnet/Fs.Shell/Platforms/Android/AndroidManifest.xml";
    private static readonly XNamespace Android = "http://schemas.android.com/apk/res/android";

    private static readonly XNamespace Tools = "http://schemas.android.com/tools";

    private static List<string> Asked(string manifest) =>
        [.. XDocument.Parse(Repo.Read(manifest)).Root!.Elements("uses-permission")
            .Where(e => e.Attribute(Tools + "node")?.Value != "remove").Select(e => e.Attribute(Android + "name")!.Value).Order()];

    private static string Apk() => Environment.GetEnvironmentVariable("FS_APK") is { Length: > 0 } apk && File.Exists(apk)
        ? apk
        : throw new AssertInconclusiveException("FS_APK does not name a package");

    private static string Aapt2(params string[] arguments)
    {
        if (Environment.GetEnvironmentVariable("FS_AAPT2") is not { Length: > 0 } tool) throw new AssertInconclusiveException("FS_AAPT2 does not name aapt2");
        using var run = Process.Start(new ProcessStartInfo(tool, arguments) { RedirectStandardOutput = true })!;
        var said = run.StandardOutput.ReadToEnd();
        run.WaitForExit();
        Assert.AreEqual(0, run.ExitCode, said);
        return said;
    }

    [GeneratedRegex("uses-permission: name='([^']+)'")]
    private static partial Regex Permission();

    [GeneratedRegex(@"package: name='([^']+)' versionCode='(\d+)'")]
    private static partial Regex Package();

    /// <summary>
    /// What:  the manifest asks for the permissions of the Capacitor application, and no other.
    /// Why:   an update would ask the user for more, without anybody deciding it.
    /// ELI18: The new program asks for the same permissions as the old program.
    /// </summary>
    [TestMethod]
    [TestCategory("Package")]
    public void Manifest_Permissions_AreThoseOfTheCapacitorApplication()
    {
        // Arrange
        var before = Asked(Capacitor);
        // Act
        var now = Asked(Shell);
        // Assert
        CollectionAssert.AreEqual(before, now);
    }

    /// <summary>
    /// What:  the built package asks for those permissions only, apart from the private one that AndroidX declares.
    /// Why:   a library can add a permission to the manifest at the build.
    /// ELI18: A part from another team must not ask for more.
    /// </summary>
    [TestMethod]
    [TestCategory("Package")]
    public void Apk_Permissions_AreThoseOfTheCapacitorApplication()
    {
        // Arrange
        var apk = Apk();
        // Act
        var asked = Permission().Matches(Aapt2("dump", "badging", apk)).Select(m => m.Groups[1].Value)
            .Where(p => !p.EndsWith(".DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION", StringComparison.Ordinal)).Order().ToList();
        // Assert
        CollectionAssert.AreEqual(Asked(Capacitor), asked);
    }

    /// <summary>
    /// What:  the package has the application id of the Capacitor application and a higher versionCode.
    /// Why:   Android would install it beside the old one, or refuse the update.
    /// ELI18: The new program can replace the old program.
    /// </summary>
    [TestMethod]
    [TestCategory("Package")]
    public void Apk_IdAndVersionCode_ReplaceTheCapacitorApplication()
    {
        // Arrange
        var gradle = Repo.Read("android/app/build.gradle");
        var before = int.Parse(Regex.Match(gradle, @"versionCode\s+(\d+)").Groups[1].Value);
        var apk = Apk();
        // Act
        var said = Package().Match(Aapt2("dump", "badging", apk));
        // Assert
        Assert.AreEqual("au.firesim.app", said.Groups[1].Value);
        Assert.IsGreaterThan(before, int.Parse(said.Groups[2].Value));
    }

    /// <summary>
    /// What:  the package targets the Android version that the Capacitor application targets.
    /// Why:   from Android 17 as a target, the desktop link would be blocked without a new permission.
    /// ELI18: The program follows the same Android rules as the old program.
    /// </summary>
    [TestMethod]
    [TestCategory("Package")]
    public void Apk_TargetSdk_IsThatOfTheCapacitorApplication()
    {
        // Arrange
        var target = Regex.Match(Repo.Read("android/variables.gradle"), @"targetSdkVersion\s*=\s*(\d+)").Groups[1].Value;
        var apk = Apk();
        // Act
        var said = Regex.Match(Aapt2("dump", "badging", apk), @"targetSdkVersion:'(\d+)'").Groups[1].Value;
        // Assert
        Assert.AreEqual(target, said);
    }

    /// <summary>
    /// What:  every file of public/ is in the package with its own size.
    /// Why:   a demo area or a historic day would be missing on the phone only.
    /// ELI18: All the data is in the program.
    /// </summary>
    [TestMethod]
    [TestCategory("Package")]
    public void Apk_BundledData_IsComplete()
    {
        // Arrange
        var root = Repo.Path("public");
        var files = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
        using var zip = ZipFile.OpenRead(Apk());
        // Act
        var missing = files.Select(f => (Name: "assets/" + BundledFiles.FOLDER + System.IO.Path.GetRelativePath(root, f).Replace('\\', '/'), new FileInfo(f).Length))
            .Where(f => zip.GetEntry(f.Name)?.Length != f.Length).Select(f => f.Name).ToList();
        // Assert
        Assert.IsEmpty(missing, string.Join('\n', missing.Take(10)));
    }

    /// <summary>
    /// What:  the package runs on 64-bit ARM phones and on x64.
    /// Why:   the application would not install on the phone, or on an emulator.
    /// ELI18: The program has code for the two processor types.
    /// </summary>
    [TestMethod]
    [TestCategory("Package")]
    [DataRow("lib/arm64-v8a/")]
    [DataRow("lib/x86_64/")]
    public void Apk_Abi_IsInThePackage(string folder)
    {
        // Arrange
        using var zip = ZipFile.OpenRead(Apk());
        // Act
        var libraries = zip.Entries.Count(e => e.FullName.StartsWith(folder, StringComparison.Ordinal));
        // Assert
        Assert.IsGreaterThan(0, libraries);
    }
}
