// The addresses the host prints and its flags. From desktop/lan.test.ts, openToken.test.ts and cli.test.ts.
using Fs.Host;

namespace Fs.Host.Tests;

[TestClass]
public sealed class LanCliTests
{
    private static NetworkAddress V4(string a) => new(a, false, false);
    private static NetworkAddress V6(string a) => new(a, true, false);

    private static readonly Dictionary<string, IReadOnlyList<NetworkAddress>> Interfaces = new()
    {
        ["lo"] = [new("127.0.0.1", false, true), new("::1", true, true)],
        ["wlan0"] = [V4("192.168.1.20"), V6("fe80::1"), V6("FD00::20"), V6("2001:db8::7")],
        ["eth0"] = [V4("10.0.0.12"), V4("10.0.0.5"), V6("fe91::2")],
        ["docker0"] = [V4("172.17.0.1")],
        ["old"] = [V4("192.168.56.1"), V6("fd00:1::9")],
    };

    private static CliOptions Parse(params string[] argv) => Cli.ParseArgs(argv, 8, "workstation");

    /// <summary>
    /// What:  the addresses printed for each way of listening.
    /// Why:   the owner would get an address that no other device can open.
    /// ELI18: The host prints the addresses that work.
    /// </summary>
    [TestMethod]
    [TestCategory("HostCli")]
    [DataRow("0.0.0.0", "172.17.0.1 10.0.0.5 10.0.0.12 192.168.56.1 192.168.1.20")]
    [DataRow("::", "172.17.0.1 10.0.0.5 10.0.0.12 192.168.56.1 192.168.1.20 [fd00:1::9] [2001:db8::7] [fd00::20]")]
    [DataRow("127.0.0.1", "127.0.0.1")]
    [DataRow("::1", "[::1]")]
    [DataRow("192.168.1.20", "192.168.1.20")]
    public void PageUrls_Bind_ListsItsAddresses(string bind, string hosts)
    {
        // Arrange
        var expected = hosts.Split(' ').Select(h => $"http://{h}:4300/#code=ABCD2345").ToArray();
        // Act
        var urls = Lan.PageUrls(bind, 4300, "ABCD2345", Interfaces);
        // Assert
        CollectionAssert.AreEqual(expected, urls.ToArray());
    }

    /// <summary>
    /// What:  the address the host listens on.
    /// Why:   the host could listen to the network without being asked.
    /// ELI18: Without a flag, only this computer can connect.
    /// </summary>
    [TestMethod]
    [TestCategory("HostCli")]
    [DataRow(false, false, null, "127.0.0.1")]
    [DataRow(true, false, null, "0.0.0.0")]
    [DataRow(false, true, null, "::")]
    [DataRow(false, false, "::1", "::1")]
    public void BindAddress_Flags_GivesOneAddress(bool lan, bool lan6, string? bind, string expected)
    {
        // Arrange and Act
        var address = Lan.BindAddress(lan, lan6, bind);
        // Assert
        Assert.AreEqual(expected, address);
    }

    /// <summary>
    /// What:  the defaults of the flags.
    /// Why:   the host would start with another port or more sessions than said.
    /// ELI18: Without flags the host uses the usual values.
    /// </summary>
    [TestMethod]
    [TestCategory("HostCli")]
    public void ParseArgs_NoFlags_GivesTheDefaults()
    {
        // Arrange and Act
        var o = Parse();
        // Assert
        Assert.AreEqual((4300, false, false, (string?)null, (string?)null, 4, false, "workstation", false, 128, (int?)null, 4096, false),
            (o.Port, o.Lan, o.Lan6, o.Bind, o.Code, o.MaxSessions, o.Open, o.Name, o.AllowApp, o.MaxFrameMib, o.MaxSessionMib, o.WorkerHeapMib, o.Help));
    }

    /// <summary>
    /// What:  flags with the value after them or after an =.
    /// Why:   a flag would be read wrong or ignored.
    /// ELI18: The two ways to write a flag give the same result.
    /// </summary>
    [TestMethod]
    [TestCategory("HostCli")]
    public void ParseArgs_Values_AreReadWithASpaceOrAnEquals()
    {
        // Arrange and Act
        var o = Parse("--port=4301", "--code", "abcd2345", "--name=A=B", "--allow-host", "Station.LAN", "--allow-origin=HTTP://192.168.1.50:4173", "--allow-origin", "http://192.168.1.50:4173", "--bind", "[FD00::5]");
        // Assert
        Assert.AreEqual((4301, "ABCD2345", "A=B", "station.lan", "http://192.168.1.50:4173", "fd00::5"),
            (o.Port, o.Code, o.Name, o.AllowHosts.Single(), o.AllowOrigins.Single(), o.Bind));
    }

    /// <summary>
    /// What:  command lines that are wrong.
    /// Why:   a typing error would start a host that the owner did not ask for.
    /// ELI18: A wrong flag stops the program with a sentence.
    /// </summary>
    [TestMethod]
    [TestCategory("HostCli")]
    [DataRow("--port")]
    [DataRow("--port -1")]
    [DataRow("--port 1.5")]
    [DataRow("--max-sessions 0")]
    [DataRow("--max-sessions 257")]
    [DataRow("--code short")]
    [DataRow("--allow-host a:4300")]
    [DataRow("--max-frame-mib 1025")]
    [DataRow("--max-session-mib 63")]
    [DataRow("--worker-heap-mib 63")]
    [DataRow("--allow-origin null")]
    [DataRow("--bind localhost")]
    [DataRow("--bind 192.168.1")]
    [DataRow("--bind 999.1.1.1")]
    [DataRow("--lan --bind 127.0.0.1")]
    [DataRow("--name")]
    [DataRow("port 1")]
    public void ParseArgs_Wrong_ThrowsUsage(string line)
    {
        // Arrange
        var argv = line.Split(' ');
        // Act and Assert
        Assert.ThrowsExactly<UsageException>(() => Parse(argv));
    }

    /// <summary>
    /// What:  the default number of sessions for a number of cores.
    /// Why:   the sessions would take every core.
    /// ELI18: One core stays free. There are four sessions at most.
    /// </summary>
    [TestMethod]
    [TestCategory("HostCli")]
    [DataRow(1, 1)]
    [DataRow(3, 2)]
    [DataRow(5, 4)]
    [DataRow(64, 4)]
    public void DefaultMaxSessions_Cores_LeavesOne(int cores, int expected)
    {
        // Arrange and Act
        var sessions = Cli.DefaultMaxSessions(cores);
        // Assert
        Assert.AreEqual(expected, sessions);
    }

    /// <summary>
    /// What:  a one-use token used twice.
    /// Why:   a link read from the list of programs would give the code to another user.
    /// ELI18: The link works one time.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    public void Redeem_SecondTime_IsFalse()
    {
        // Arrange
        var tokens = new OpenTokens();
        var token = tokens.Issue();
        // Act
        var both = new[] { tokens.Redeem(token), tokens.Redeem(token) };
        // Assert
        CollectionAssert.AreEqual(new[] { true, false }, both);
    }

    /// <summary>
    /// What:  a token at the end of its time and after it.
    /// Why:   an old link would still give the code.
    /// ELI18: The link works for 60 seconds.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    [DataRow(60_000, true)]
    [DataRow(60_001, false)]
    public void Redeem_AfterSomeTime_WorksForSixtySeconds(int later, bool expected)
    {
        // Arrange
        double now = 1_000_000;
        var tokens = new OpenTokens(now: () => now);
        var token = tokens.Issue();
        now += later;
        // Act
        var redeemed = tokens.Redeem(token);
        // Assert
        Assert.AreEqual(expected, redeemed);
    }

    /// <summary>
    /// What:  more tokens than the host keeps.
    /// Why:   the list of tokens would grow.
    /// ELI18: The host keeps only the newest links.
    /// </summary>
    [TestMethod]
    [TestCategory("HostSecurity")]
    public void Issue_AboveTheCapacity_DropsTheOldest()
    {
        // Arrange
        var tokens = new OpenTokens(capacity: 3);
        var issued = Enumerable.Range(0, 5).Select(_ => tokens.Issue()).ToArray();
        // Act
        var redeemed = issued.Select(tokens.Redeem).ToArray();
        // Assert
        CollectionAssert.AreEqual(new[] { false, false, true, true, true }, redeemed);
    }
}
