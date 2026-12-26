// The start of the application: the bundled data, the folder of the downloads, the services of the phone.
using Fs.App;
using Fs.App.Contracts;
using Fs.Scenario.Data;
using Microsoft.AspNetCore.Components.WebView.Maui;

namespace Fs.Shell;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var assets = Android.App.Application.Context.Assets!;
        Assets.SetAssetLoader(BundledFiles.Loader(assets.Open));
        // Saved areas are kept here too: the application's files, not the folder that Android empties when space is short.
        Cache.SetCacheFolder(Path.Combine(FileSystem.AppDataDirectory, "cache"));

        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        builder.Services.AddMauiBlazorWebView();
#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
#endif
        builder.Services.AddSingleton<INativeValues, SharedValues>();
        builder.Services.AddSingleton<IPhoneGps, AndroidGps>();
        builder.Services.AddSingleton<IScreenAwake, KeepScreenOn>();
        builder.Services.AddSingleton<IPhoneWarmth, AndroidWarmth>();
        builder.Services.AddScoped<IClipboard, PhoneClipboard>();
        builder.Services.AddScoped<IFileSave, ShareFileSave>();
        builder.Services.AddPhoneShell();
        builder.Services.AddFireSimApp();
        return builder.Build();
    }
}
