// The .NET end of the map (Fs.Map/SceneView.cs), against a page that only notes what it is asked.
using Fs.Map;
using Microsoft.JSInterop;

namespace Fs.App.Tests;

[TestClass]
public sealed class SceneViewTests
{
    /// <summary>
    /// What:  leaving the map gives the page's map and its bundle back although the page never answers the call that ends the map.
    /// Why:   the page would keep the whole map, its ground and its last picture until the application is closed.
    /// ELI18: The page is busy. It does not answer. The program must still tell the page to let go of the map.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public async Task DisposeAsync_PageDoesNotAnswer_GivesTheReferencesBack()
    {
        // Arrange
        var page = new Page();
        var view = await SceneView.Create(page, new object(), new MapOptions());

        // Act
        await view.DisposeAsync();

        // Assert
        CollectionAssert.AreEquivalent(new[] { "map", "module" }, page.GivenBack);
    }

    /// <summary>A page whose "dispose" ends as a call does that waited too long.</summary>
    private sealed class Page : IJSRuntime
    {
        public List<string> GivenBack { get; } = [];

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => ValueTask.FromResult((TValue)(object)new Reference(this, "module"));
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => InvokeAsync<TValue>(identifier, args);
    }

    private sealed class Reference(Page page, string name) : IJSObjectReference
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => identifier switch
        {
            "createMap" => ValueTask.FromResult((TValue)(object)new Reference(page, "map")),
            "dispose" => ValueTask.FromException<TValue>(new TaskCanceledException()),
            _ => ValueTask.FromResult<TValue>(default!),
        };

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => InvokeAsync<TValue>(identifier, args);

        public ValueTask DisposeAsync()
        {
            page.GivenBack.Add(name);
            return ValueTask.CompletedTask;
        }
    }
}
