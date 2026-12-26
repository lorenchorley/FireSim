// "Use my location" on the phone (Fs.Shell/Shared/PhoneLocation.cs), with a stand-in for the location service.
namespace Fs.Shell.Tests;

[TestClass]
public sealed class LocationTests
{
    private static readonly DateTimeOffset Now = new(2025, 12, 20, 3, 0, 0, TimeSpan.Zero);

    private sealed class Gps : IPhoneGps
    {
        public bool Allowed { get; init; } = true;
        public GpsReading? Last { get; init; }
        public Func<GpsReading?> Answer { get; init; } = () => new GpsReading(-33.7, 150.3, 8, null, Now);
        public Task<bool> Allow() => Task.FromResult(Allowed);
        public Task<GpsReading?> LastKnown() => Task.FromResult(Last);
        public Task<GpsReading?> Current(TimeSpan timeout, CancellationToken cancel) => Task.FromResult(Answer());
    }

    private static PhoneLocation Make(Gps gps) => new(gps, new FixedClock(Now));

    private static async Task<LocationError> Failure(Gps gps) => await Assert.ThrowsExactlyAsync<LocationError>(() => Make(gps).GetFix());

    /// <summary>
    /// What:  a refused permission gives the words that point to the phone settings.
    /// Why:   the person would not know how to allow the location.
    /// ELI18: The user says no. The program tells the user how to change this.
    /// </summary>
    [TestMethod]
    [TestCategory("Location")]
    public async Task GetFix_PermissionRefused_SaysPhoneSettings()
    {
        // Arrange
        var gps = new Gps { Allowed = false };
        // Act
        var error = await Failure(gps);
        // Assert
        Assert.AreEqual(Fs.App.Location.DENIED_ON_PHONE, error.Message);
    }

    /// <summary>
    /// What:  a fix up to 30 s old is used; an older one is not.
    /// Why:   the model would be built where the person was some time ago.
    /// ELI18: The program uses a new position, not an old position.
    /// </summary>
    [TestMethod]
    [TestCategory("Location")]
    [DataRow(30, -34.0, DisplayName = "30 s old: used")]
    [DataRow(31, -33.7, DisplayName = "31 s old: a new one is asked")]
    public async Task GetFix_LastKnownPlace_IsUsedOnlyWhenFresh(int age, double latitude)
    {
        // Arrange
        var gps = new Gps { Last = new GpsReading(-34.0, 150.0, 20, null, Now.AddSeconds(-age)) };
        // Act
        var fix = await Make(gps).GetFix();
        // Assert
        Assert.AreEqual(latitude, fix.Position.Lat);
    }

    /// <summary>
    /// What:  no fix in time gives the words about gorges.
    /// Why:   the person would think that the button does nothing.
    /// ELI18: The phone finds no position. The program says why.
    /// </summary>
    [TestMethod]
    [TestCategory("Location")]
    public async Task GetFix_NoFixInTime_IsATimeout()
    {
        // Arrange
        var gps = new Gps { Answer = () => null };
        // Act
        var error = await Failure(gps);
        // Assert
        Assert.AreEqual(LocationFailure.Timeout, error.Reason);
    }

    /// <summary>
    /// What:  any other fault of the location service is "unavailable".
    /// Why:   an error of Android would reach the screen, or close the program.
    /// ELI18: A fault of the phone gives a clear message.
    /// </summary>
    [TestMethod]
    [TestCategory("Location")]
    public async Task GetFix_ServiceFails_IsUnavailable()
    {
        // Arrange
        var gps = new Gps { Answer = () => throw new InvalidOperationException("no provider") };
        // Act
        var error = await Failure(gps);
        // Assert
        Assert.AreEqual(LocationFailure.Unavailable, error.Reason);
    }
}
