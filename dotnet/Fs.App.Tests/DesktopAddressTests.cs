// The typed address of a desktop host. Carried over from src/ui/desktopAddress.test.ts.
namespace Fs.App.Tests;

[TestClass]
public sealed class DesktopAddressTests
{
    /// <summary>The base of an address that parses, else the problem's name in lower case.</summary>
    private static string Base(string text)
    {
        var r = DesktopAddress.ParseDesktopAddress(text);
        return r.Ok ? r.Base : r.Problem!.Value.ToString().ToLowerInvariant();
    }

    /// <summary>
    /// What:  the addresses a person may type, with the base the app connects to.
    /// Why:   a correct address could be refused or changed.
    /// ELI18: The app accepts numbers, names and bracketed addresses, with or without a port.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("192.168.1.20", "http://192.168.1.20:4300")]
    [DataRow("192.168.1.20:4300", "http://192.168.1.20:4300")]
    [DataRow("192.168.1.20:8080", "http://192.168.1.20:8080")]
    [DataRow("10.0.0.1", "http://10.0.0.1:4300")]
    [DataRow("  192.168.1.20  ", "http://192.168.1.20:4300")]
    [DataRow("desk", "http://desk:4300")]
    [DataRow("Desk.Local", "http://desk.local:4300")]
    [DataRow("studio-pc.lan:4301", "http://studio-pc.lan:4301")]
    [DataRow("localhost", "http://localhost:4300")]
    [DataRow("http://192.168.1.20", "http://192.168.1.20:4300")]
    [DataRow("http://192.168.1.20:4300/", "http://192.168.1.20:4300")]
    [DataRow("HTTP://Desk.local:4300", "http://desk.local:4300")]
    [DataRow("[fd00::20]", "http://[fd00::20]:4300")]
    [DataRow("[::1]:4300", "http://[::1]:4300")]
    [DataRow("http://[2001:DB8::7]:4310/", "http://[2001:db8::7]:4310")]
    [DataRow("[::ffff:192.168.1.20]", "http://[::ffff:192.168.1.20]:4300")]
    public void ParseDesktopAddress_GoodAddress_GivesTheBase(string typed, string expected)
    {
        // Arrange
        // Act
        var parsed = Base(typed);
        // Assert
        Assert.AreEqual(expected, parsed);
    }

    /// <summary>
    /// What:  each wrong address is refused for its own reason.
    /// Why:   the app would connect to another computer than the one typed, or give a wrong advice.
    /// ELI18: The app says which part of the address is wrong.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("", "empty")]
    [DataRow("   ", "empty")]
    [DataRow("https://desk.example.com", "https")]
    [DataRow("HTTPS://192.168.1.20:8443/", "https")]
    [DataRow("[fe80::1]", "linklocal")]
    [DataRow("[FE80::20]:4300", "linklocal")]
    [DataRow("[febf::1]", "linklocal")]
    [DataRow("example.1", "host")]
    [DataRow("0x7f.1", "host")]
    [DataRow("0x7f000001", "host")]
    [DataRow("desk.0x1", "host")]
    [DataRow("xn--a", "host")]
    [DataRow("xn--a.example", "host")]
    [DataRow("192.168.1.20/app", "path")]
    [DataRow("http://192.168.1.20:4300/__firesim/host", "path")]
    [DataRow("http://192.168.1.20:4300//", "path")]
    [DataRow("192.168.1.20:4300?x=1", "path")]
    [DataRow("192.168.1.20#code=ABCD2345", "path")]
    [DataRow("[::1]/x", "path")]
    [DataRow("user:pass@192.168.1.20", "credentials")]
    [DataRow("http://user@192.168.1.20:4300", "credentials")]
    [DataRow("http://192.168.1.20@evil.example", "credentials")]
    [DataRow("desk@evil.example/x", "credentials")]
    [DataRow("ws://192.168.1.20:4300", "scheme")]
    [DataRow("wss://192.168.1.20:4300", "scheme")]
    [DataRow("ftp://192.168.1.20:4300", "scheme")]
    [DataRow("file://192.168.1.20:4300", "scheme")]
    [DataRow("javascript://192.168.1.20:4300", "scheme")]
    [DataRow("data://192.168.1.20:4300", "scheme")]
    [DataRow("capacitor://192.168.1.20:4300", "scheme")]
    [DataRow("192.168.1.20:0", "port")]
    [DataRow("192.168.1.20:65536", "port")]
    [DataRow("192.168.1.20:99999", "port")]
    [DataRow("192.168.1.20:-1", "port")]
    [DataRow("192.168.1.20:abc", "port")]
    [DataRow("192.168.1.20:", "port")]
    [DataRow("192.168.1.20:43 00", "host")]
    [DataRow("192.168.1.20:4300.5", "port")]
    [DataRow("192.168.1.20:١٢٣", "port")]
    [DataRow("desk:70000", "port")]
    [DataRow("[::1]:0", "port")]
    [DataRow("[::1]:x", "port")]
    [DataRow("65535.1.1.1", "host")]
    [DataRow("300.1.1.1", "host")]
    [DataRow("1.2.3", "host")]
    [DataRow("1.2.3.4.5", "host")]
    [DataRow("192.168.001.20", "host")]
    [DataRow("-bad.example", "host")]
    [DataRow("bad-.example", "host")]
    [DataRow("under_score", "host")]
    [DataRow("a..b", "host")]
    [DataRow(".desk", "host")]
    [DataRow("desk.", "host")]
    [DataRow("sp ace", "host")]
    [DataRow("münchen.example", "host")]
    [DataRow("http://", "host")]
    [DataRow("[::1", "host")]
    [DataRow("[not-an-address]", "host")]
    [DataRow("[1:2]", "host")]
    [DataRow("[fe80::1%en0]", "host")]
    [DataRow("[::1]x", "host")]
    [DataRow(":4300", "host")]
    [DataRow("fe80::1", "ipv6")]
    [DataRow("::1", "ipv6")]
    [DataRow("2001:db8::7:4300", "ipv6")]
    public void ParseDesktopAddress_WrongAddress_SaysWhy(string typed, string expected)
    {
        // Arrange
        // Act
        var parsed = Base(typed);
        // Assert
        Assert.AreEqual(expected, parsed);
    }

    /// <summary>
    /// What:  odd text is refused and never throws.
    /// Why:   a pasted text could stop the screen.
    /// ELI18: Any text is safe to type. The app only refuses it.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("\u0000")]
    [DataRow("%00")]
    [DataRow("////")]
    [DataRow("[")]
    [DataRow("]")]
    [DataRow("[]")]
    [DataRow("@")]
    [DataRow(":")]
    [DataRow("::")]
    [DataRow("http:")]
    [DataRow("http:/x")]
    [DataRow("\u202e192.168.1.20")]
    [DataRow("http://http://x")]
    [DataRow("🙂")]
    public void ParseDesktopAddress_OddText_IsRefused(string typed)
    {
        // Arrange
        // Act
        var parsed = DesktopAddress.ParseDesktopAddress(typed);
        // Assert
        Assert.IsFalse(parsed.Ok);
    }

    /// <summary>
    /// What:  a name of 253 characters is the longest, and a label has at most 63.
    /// Why:   a name no network can resolve would be tried, or a long real name refused.
    /// ELI18: A very long name is not accepted.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow(63, 61, true)]
    [DataRow(63, 62, false)]
    [DataRow(64, 1, false)]
    public void ParseDesktopAddress_LongName_HasALimit(int label, int last, bool ok)
    {
        // Arrange
        var a = new string('a', label);
        var typed = last == 1 ? $"{a}.b" : $"{a}.{a}.{a}.{new string('a', last)}";
        // Act
        var parsed = DesktopAddress.ParseDesktopAddress(typed);
        // Assert
        Assert.AreEqual(ok, parsed.Ok);
    }

    /// <summary>
    /// What:  a parsed address says where it connects.
    /// Why:   the screen could show another host or port than the link uses.
    /// ELI18: The app knows the computer name and the port.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void ParseDesktopAddress_Name_GivesHostPortAndShownText()
    {
        // Arrange
        // Act
        var r = DesktopAddress.ParseDesktopAddress("Desk.local");
        // Assert
        Assert.IsTrue(r is { Ok: true, Host: "desk.local", Port: 4300, Scheme: "http", Shown: "desk.local:4300" });
    }

    /// <summary>
    /// What:  only an address that parses is stored, trimmed, and it is read back.
    /// Why:   a password in an address would be written to the preferences.
    /// ELI18: The app stores a good address. It does not store a bad one.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("http://user:pw@192.168.1.20")]
    [DataRow("")]
    public void SaveAddress_BadAddress_ChangesNothing(string bad)
    {
        // Arrange
        var prefs = new Prefs(new MemoryPreferenceStore());
        DesktopAddress.SaveAddress(prefs, "  192.168.1.20  ");
        // Act
        DesktopAddress.SaveAddress(prefs, bad);
        // Assert
        Assert.AreEqual("192.168.1.20", DesktopAddress.LoadAddress(prefs));
    }

    /// <summary>
    /// What:  a stored value that is no address any more is not offered.
    /// Why:   the box would be filled with text that cannot work.
    /// ELI18: The app does not show a bad old address.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void LoadAddress_StoredValueNoLongerAnAddress_GivesNothing()
    {
        // Arrange
        var prefs = new Prefs(new MemoryPreferenceStore());
        prefs.SetPref(DesktopAddress.ADDRESS_PREF, "ws://x");
        // Act
        var loaded = DesktopAddress.LoadAddress(prefs);
        // Assert
        Assert.AreEqual("", loaded);
    }
}
