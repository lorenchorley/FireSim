// What a shell adds to use FireSimApp. A shell that registered its own seam first keeps it (TryAdd).
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fs.App;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddFireSimApp(this IServiceCollection services)
    {
        services.TryAddScoped<Page>();
        services.TryAddScoped<IPreferenceStore, BrowserPreferenceStore>();
        services.TryAddScoped<Prefs>();
        services.TryAddScoped<SettingsStore>();
        services.TryAddScoped<IBackHistory, PageHistory>();
        services.TryAddScoped<BackStack>();
        services.TryAddScoped<Dialogs>();
        services.TryAddScoped<SetupDraft>();
        services.TryAddScoped<ILocationProvider, BrowserLocation>();
        services.TryAddScoped<IClipboard, BrowserClipboard>();
        services.TryAddScoped<IFileSave, BrowserFileSave>();
        services.TryAddSingleton<IClock, SystemClock>();
        services.TryAddSingleton<IFrameEncoder, FrameEncoder>();
        services.TryAddScoped<IServiceSource, LocalServiceSource>();
        services.TryAddSingleton<ISetupData>(_ => new LocalData());
        services.TryAddSingleton<IPhoneStorage>(_ => new LocalData());
        services.TryAddScoped<RunReports>();
        services.TryAddScoped<OpenMap>();
        services.TryAddScoped<LookNeeds>();
        services.TryAddSingleton<IPhoneWarmth, UnknownWarmth>();
        services.TryAddScoped<EventLog>();
        // The desktop engine (lane U6). A shell that knows more of itself registers its own DesktopShell first.
        services.TryAddScoped(_ => new DesktopShell());
        services.TryAddScoped<DesktopSlot>();
        services.TryAddScoped<DesktopDetailChoice>();
        services.TryAddScoped<DesktopStarter>();
        services.TryAddScoped<OwnSpeeds>();
        services.TryAddScoped<ISetupDesktop, DesktopSetup>();
        return services;
    }
}
