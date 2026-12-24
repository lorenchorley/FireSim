// What the browser engine of the screens says of its device (the words of navigator that src/ui/desktopDetail.ts reads).
using Microsoft.JSInterop;

namespace Fs.App;

public static class DesktopNavigator
{
    private const string Script = "./_content/Fs.App/js/desktop.js";

    public static async Task<NavigatorLike?> Read(IJSRuntime js)
    {
        try
        {
            await using var module = await js.InvokeAsync<IJSObjectReference>("import", Script);
            return await module.InvokeAsync<NavigatorLike>("navigatorLike");
        }
        catch (JSException)
        {
            return null; // judged as a device that says nothing
        }
        catch (JSDisconnectedException)
        {
            return null;
        }
    }
}
