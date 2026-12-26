// What the phone application knows of itself for the desktop link, and the registration of its services.
using Fs.App;
using Fs.App.Contracts;
using Fs.Solver.Sim.Remote;
using Microsoft.Extensions.DependencyInjection;

namespace Fs.Shell;

public static class PhoneShell
{
    /// <summary>The origin of the Capacitor application. A desktop host lets the phone in only when it allows that origin
    /// ("allow the app"), so the link keeps sending it.</summary>
    public const string APP_ORIGIN = "https://localhost";

    /// <summary>No host serves this application: the person types the address of the desktop and the code, as today.</summary>
    public static DesktopShell Desktop() => new() { Native = true, Phone = true };

    /// <summary>The services of a phone. The platform registers INativeValues, IPhoneGps, IScreenAwake, IClipboard and
    /// IFileSave. Call before AddFireSimApp.</summary>
    public static IServiceCollection AddPhoneShell(this IServiceCollection services)
    {
        RemoteSimController.Origin = APP_ORIGIN;
        services.AddSingleton(Desktop());
        services.AddScoped<IPreferenceStore>(s =>
        {
            var page = s.GetRequiredService<Page>();
            return new PhonePreferenceStore(s.GetRequiredService<INativeValues>(), (key, value) => page.Invoke("setPref", key, value));
        });
        services.AddSingleton<ILocationProvider>(s => new PhoneLocation(s.GetRequiredService<IPhoneGps>(), s.GetService<IClock>() ?? new SystemClock()));
        services.AddSingleton<IShortLinkTransport>(_ => new NativeShortLinkTransport());
        return services;
    }
}
