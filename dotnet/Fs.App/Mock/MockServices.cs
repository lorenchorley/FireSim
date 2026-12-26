// The demo builder and engine, for "?mock=1" (LocalServiceSource in LocalEngine.cs chooses).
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
