// The pairing code, the Host and Origin checks and the limits. From desktop/security.test.ts.
using Fs.Host;

namespace Fs.Host.Tests;

[TestClass]
public sealed class SecurityTests
{
    private const string Host = "192.168.1.20:4300";
    private static readonly string[] Apps = ["https://localhost", "capacitor://localhost", "http://192.168.1.50:4173"];
    private static readonly IReadOnlyList<string> Names = Security.AllowedHostNames("Desk-PC", ["Station.lan", "office.example.org"]);

    /// <summary>
    /// What:  codes made by the operating system's random source.
    /// Why:   a predictable or ambiguous code would let a stranger in, or make the owner type it wrong.
    /// ELI18: The code has 8 characters. It has no I, O, 0 or 1. Each code is different.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    public void GenerateCode_ManyTimes_GivesDistinctCodesOfTheAlphabet()
    {
        // Arrange
        var seen = new HashSet<string>();
        // Act
        for (var i = 0; i < 2000; i++) seen.Add(Security.GenerateCode());
        // Assert
        Assert.HasCount(2000, seen);
        Assert.IsTrue(seen.All(c => c.Length == 8 && c.All("ABCDEFGHJKLMNPQRSTUVWXYZ23456789".Contains)));
    }

    /// <summary>
    /// What:  what is taken as a code and what is not.
    /// Why:   a code typed in small letters would be refused, or junk would be compared as a code.
    /// ELI18: The host accepts the code in small letters. It refuses text that cannot be a code.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    [DataRow(" abcd2345 ", "ABCD2345")]
    [DataRow("", null)]
    [DataRow("ABC", null)]
    [DataRow("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", null)]
    [DataRow("ABCD 2345", null)]
    [DataRow("ABCD-2345", null)]
    [DataRow("ABCD2345\n2", null)]
    [DataRow(null, null)]
    public void NormaliseCode_Typed_GivesTheCodeOrNull(string? typed, string? expected)
    {
        // Arrange and Act
        var code = Security.NormaliseCode(typed);
        // Assert
        Assert.AreEqual(expected, code);
    }

    /// <summary>
    /// What:  the comparison of a given code with the code.
    /// Why:   a wrong code could pass.
    /// ELI18: Only the correct code passes.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    [DataRow("ABCD2345", true)]
    [DataRow("abcd2345", true)]
    [DataRow("ABCD2346", false)]
    [DataRow("ABCD234", false)]
    [DataRow("ABCD23456", false)]
    [DataRow("", false)]
    [DataRow(null, false)]
    public void CodesMatch_Given_SaysWhetherItIsTheCode(string? given, bool expected)
    {
        // Arrange and Act
        var matches = Security.CodesMatch(given, "ABCD2345");
        // Assert
        Assert.AreEqual(expected, matches);
    }

    /// <summary>
    /// What:  origins that are not listed and not the page the host served.
    /// Why:   a page of another site could drive the engine.
    /// ELI18: The host refuses pages of other sites.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    [DataRow("http://evil.example")]
    [DataRow("http://192.168.1.20:4301")]
    [DataRow("http://192.168.1.20")]
    [DataRow("null")]
    [DataRow("file://")]
    [DataRow("")]
    [DataRow("ws://192.168.1.20:4300")]
    [DataRow("http://192.168.1.20:4300.evil.example")]
    [DataRow("http://evil.example/192.168.1.20:4300")]
    [DataRow("http://user@192.168.1.20:4300")]
    [DataRow("https://localhost")]
    [DataRow("capacitor://localhost")]
    public void OriginAllowed_AnotherOrigin_IsFalse(string origin)
    {
        // Arrange and Act
        var allowed = Security.OriginAllowed(origin, Host);
        // Assert
        Assert.IsFalse(allowed);
    }

    /// <summary>
    /// What:  the host's own page, a listed app and a client with no Origin.
    /// Why:   the phone app or the page could not connect.
    /// ELI18: The host accepts its own page and the apps on the list.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    [DataRow("http://192.168.1.20:4300", "192.168.1.20:4300")]
    [DataRow("http://LOCALHOST:4300", "localhost:4300")]
    [DataRow("http://[::1]:4300", "[::1]:4300")]
    [DataRow("https://desktop.local", "desktop.local")]
    [DataRow(null, null)]
    [DataRow("HTTPS://LOCALHOST", "192.168.1.20:4300")]
    [DataRow("https://localhost:443", "192.168.1.20:4300")]
    [DataRow("capacitor://localhost", "192.168.1.20:4300")]
    public void OriginAllowed_OwnPageListedOrNone_IsTrue(string? origin, string? host)
    {
        // Arrange and Act
        var allowed = Security.OriginAllowed(origin, host, Apps);
        // Assert
        Assert.IsTrue(allowed);
    }

    /// <summary>
    /// What:  how an origin is written, as a browser writes it.
    /// Why:   a listed origin would not match the header of the browser.
    /// ELI18: The host writes each address in one way.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    [DataRow("HTTPS://LocalHost", "https://localhost")]
    [DataRow("http://192.168.1.20:80", "http://192.168.1.20")]
    [DataRow("https://desk.example:443", "https://desk.example")]
    [DataRow("https://desk.example:8443", "https://desk.example:8443")]
    [DataRow("http://[0:0:0:0:0:0:0:1]:4173", "http://[::1]:4173")]
    [DataRow("http://[FD00::5]", "http://[fd00::5]")]
    [DataRow("  https://localhost  ", "https://localhost")]
    [DataRow("*", null)]
    [DataRow("https://localhost/", null)]
    [DataRow("https://user:pw@localhost", null)]
    [DataRow("https://*.example", null)]
    [DataRow("https://localhost:0", null)]
    [DataRow("https://localhost:65536", null)]
    [DataRow("https://localhost:", null)]
    [DataRow("ftp://localhost", null)]
    [DataRow("http://[not:ipv6]", null)]
    [DataRow("http://-bad.example", null)]
    public void NormaliseOrigin_Written_GivesTheBrowserFormOrNull(string given, string? expected)
    {
        // Arrange and Act
        var written = Security.NormaliseOrigin(given);
        // Assert
        Assert.AreEqual(expected, written);
    }

    /// <summary>
    /// What:  Host headers that name this computer.
    /// Why:   the page could not be opened by its usual addresses.
    /// ELI18: The host accepts its own names and number addresses.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    [DataRow("127.0.0.1")]
    [DataRow("192.168.1.20:4300")]
    [DataRow("255.255.255.255:1")]
    [DataRow("[::1]:4300")]
    [DataRow("[::ffff:192.168.1.5]:4300")]
    [DataRow("LOCALHOST:4300")]
    [DataRow("Desk-PC:4300")]
    [DataRow("DESK-PC.LOCAL:4300")]
    [DataRow("Office.Example.Org:65535")]
    public void HostAllowed_OwnName_IsTrue(string header)
    {
        // Arrange and Act
        var allowed = Security.HostAllowed(header, Names);
        // Assert
        Assert.IsTrue(allowed);
    }

    /// <summary>
    /// What:  every other Host header.
    /// Why:   a DNS rebinding page would reach the host.
    /// ELI18: The host refuses names that are not its own.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    [DataRow("attacker.example:4300")]
    [DataRow("127.0.0.1.attacker.example:4300")]
    [DataRow("localhost.attacker.example")]
    [DataRow("localhost.")]
    [DataRow("sub.localhost")]
    [DataRow("2130706433")]
    [DataRow("0x7f.0.0.1")]
    [DataRow("127.1")]
    [DataRow("256.1.1.1")]
    [DataRow("[::1")]
    [DataRow("[attacker]")]
    [DataRow("[::1]:99999")]
    [DataRow("localhost:")]
    [DataRow("localhost:4300:1")]
    [DataRow("user@localhost")]
    [DataRow("localhost/x")]
    [DataRow("localhost\n")]
    [DataRow("")]
    [DataRow(null)]
    public void HostAllowed_OtherName_IsFalse(string? header)
    {
        // Arrange and Act
        var allowed = Security.HostAllowed(header, Names);
        // Assert
        Assert.IsFalse(allowed);
    }

    /// <summary>
    /// What:  the key of addresses of one IPv6 /64 and of a mapped IPv4 address.
    /// Why:   each new address of one computer would get five more guesses.
    /// ELI18: The host counts one computer one time.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    [DataRow("2001:db8:1:2::1", "2001:db8:1:2::/64")]
    [DataRow("2001:0db8:0001:0002:0:0:0:9", "2001:db8:1:2::/64")]
    [DataRow("2001:db8:1:3::1", "2001:db8:1:3::/64")]
    [DataRow("fe80::1%eth0", "fe80:0:0:0::/64")]
    [DataRow("192.168.1.20", "192.168.1.20")]
    [DataRow("unknown", "unknown")]
    public void LimitKey_Address_CountsAnIpv6Prefix(string address, string expected)
    {
        // Arrange and Act
        var key = Security.LimitKey(address);
        // Assert
        Assert.AreEqual(expected, key);
    }

    /// <summary>
    /// What:  five wrong codes, then the time that passes.
    /// Why:   the code could be guessed without end, or an address would stay refused for ever.
    /// ELI18: After five wrong codes the host waits one minute.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    public void RateLimiter_FifthWrongCode_RefusesTheAddressForAMinute()
    {
        // Arrange
        var limiter = new RateLimiter();
        for (var i = 1; i <= 4; i++) limiter.RecordFailure("a", 1000 * i);
        // Act
        var refused = limiter.RecordFailure("a", 5000);
        // Assert
        Assert.IsTrue(refused);
        Assert.IsTrue(limiter.IsBlocked("a", 64_999));
        Assert.IsFalse(limiter.IsBlocked("a", 65_000));
        Assert.IsFalse(limiter.IsBlocked("b", 5000));
    }

    /// <summary>
    /// What:  a flood of addresses against a small table.
    /// Why:   the table of wrong codes would grow without end.
    /// ELI18: The list of addresses has a maximum length.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    public void RateLimiter_ManyAddresses_StaysWithinItsCapacity()
    {
        // Arrange
        var limiter = new RateLimiter(new RateLimitOptions(Capacity: 50));
        // Act
        for (var i = 0; i < 1000; i++) limiter.RecordFailure($"10.0.{i >> 8}.{i & 255}", 1000 + i);
        // Assert
        Assert.IsTrue(limiter.Size <= 50);
    }

    /// <summary>
    /// What:  a right code after wrong ones.
    /// Why:   an owner who types the code wrong would be refused later.
    /// ELI18: The right code removes the count.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    public void RecordSuccess_BeforeTheRefusal_ClearsTheCount()
    {
        // Arrange
        var limiter = new RateLimiter();
        for (var i = 0; i < 4; i++) limiter.RecordFailure("a", 0);
        // Act
        limiter.RecordSuccess("a", 0);
        // Assert
        Assert.IsFalse(limiter.RecordFailure("a", 1));
    }

    /// <summary>
    /// What:  events within and after a window of one second.
    /// Why:   the limits on pings and messages would be wrong.
    /// ELI18: The counter starts again each second.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    public void Exceeded_MoreThanTheLimitInAWindow_IsTrueUntilTheNextWindow()
    {
        // Arrange
        var counter = new FixedWindowCounter(3);
        double[] times = [0, 10, 20, 30, 40, 999, 1000, 1001, 1002, 1003, 2500];
        // Act
        var exceeded = times.Select(counter.Exceeded).ToArray();
        // Assert
        CollectionAssert.AreEqual(new[] { false, false, false, true, true, true, false, false, false, true, false }, exceeded);
    }

    /// <summary>
    /// What:  four lines offered to a limiter of two, and the count of the others after the window.
    /// Why:   the log would grow without end, or say the same count again and again.
    /// ELI18: The limiter lets two lines pass. It tells the number of the other lines one time.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    public void LeftOut_AfterTheWindow_TellsTheNumberOnce()
    {
        // Arrange
        var limiter = new LogLimiter(2, 1000);
        var allowed = new[] { 0.0, 1, 2, 3 }.Select(limiter.Allow).ToArray();
        // Act
        var told = new[] { 999.0, 1000, 1000 }.Select(limiter.LeftOut).ToArray();
        // Assert
        CollectionAssert.AreEqual(new[] { true, true, false, false }, allowed);
        CollectionAssert.AreEqual(new[] { 0, 2, 0 }, told);
    }
}
