// Which builder and engine a session gets. Until Fs.Scenario and Fs.Solver are wired in, the demo ones answer both
// with and without "?mock=1"; a shell registers its own IServiceSource to change that.
namespace Fs.App.Mock;

public sealed class MockControllerFactory : ISimControllerFactory
{
    public ISimController CreateController() => new MockSimController();
    public ISimController CreateLocalController() => new MockSimController();
}

public sealed class MockServiceSource(IClock clock) : IServiceSource
{
    public Services Resolve(bool mock) => new(new MockScenarioBuilder(clock), new MockControllerFactory(), "mock", "mock");
}
