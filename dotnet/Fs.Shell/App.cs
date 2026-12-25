// One window with one page: the web view that shows the screens.
using Microsoft.AspNetCore.Components.WebView.Maui;

namespace Fs.Shell;

public sealed class App : Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var view = new BlazorWebView { HostPage = "wwwroot/index.html" };
        view.RootComponents.Add(new RootComponent { Selector = "#app::after", ComponentType = typeof(Root) });
        view.BlazorWebViewInitialized += (_, e) => MainActivity.Page = new WeakReference<Android.Webkit.WebView>(e.WebView);
        return new Window(new ContentPage { Content = view });
    }
}
