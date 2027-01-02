// The start of the Windows program: options, data folder, services, window.
// The data folder holds: preferences.json, window.json, log.txt (this start only), cache (downloads), webview (files of WebView2).
using Fs.App;
using Fs.App.Contracts;
using Fs.Cliffs.App;
using Fs.Scenario.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;

namespace Fs.Desktop;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        BuildInfo.Beta = BuildInfo.BetaText(Written("FireSimBeta"), Written("FireSimBetaDay")); // before any text is made
        Options options;
        try
        {
            options = Options.Parse(args, BuildInfo.Beta is not null);
        }
        catch (ArgumentException e)
        {
            Say($"{e.Message}\n\n{Options.Usage}", MessageBoxIcon.Error);
            return 2;
        }

        if (options.Help)
        {
            Say(Options.Usage, MessageBoxIcon.Information);
            return 0;
        }

        if (!HasWebView())
        {
            Say("FireSim needs the Microsoft Edge WebView2 Runtime, which is not on this computer. It is part of Windows 11. "
                + "On another Windows, install the \"Evergreen\" runtime from Microsoft, then start FireSim again.", MessageBoxIcon.Error);
            return 3;
        }

        try
        {
            Directory.CreateDirectory(options.DataFolder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Say($"FireSim cannot use its data folder {options.DataFolder}: {e.Message}", MessageBoxIcon.Error);
            return 4;
        }

        StartLog(Path.Combine(options.DataFolder, "log.txt"));
        Application.ThreadException += (_, e) => Failed(e.Exception, options);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Console.Error.WriteLine($"The program ends: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) => Console.Error.WriteLine($"A task failed: {e.Exception}");

        var bundled = Path.Combine(AppContext.BaseDirectory, "public"); // the demo areas, the historic days and the page for phones
        Assets.SetNodePublicDir(bundled);
        Cache.SetCacheFolder(Path.Combine(options.DataFolder, "cache"));

        var preferences = new FilePreferences(Path.Combine(options.DataFolder, "preferences.json"));
        var settings = new SettingsStore(new Prefs(preferences));
        settings.Init();

        ThisDevice.Noun = "computer"; // before any text is made
        using var window = new MainWindow(options);
        var services = new ServiceCollection();
        services.AddWindowsFormsBlazorWebView();
        if (AppParams.Parse("?" + options.Query).Debug) services.AddBlazorWebViewDeveloperTools();
        services.AddLogging(log => log.SetMinimumLevel(LogLevel.Warning).AddProvider(new LogToError()));
        services.AddSingleton(window);
        services.AddScoped<IPreferenceStore>(s => preferences.With(s.GetRequiredService<Page>()));
        services.AddScoped<IClipboard, WindowsClipboard>();
        services.AddScoped<IFileSave, WindowsFileSave>();
        services.AddSingleton<IShortLinkTransport>(_ => new NativeShortLinkTransport());
        var link = new PhoneLink(bundled, options.PhoneBind, options.PhonePort);
        services.AddSingleton<IPhoneLink>(link);
        services.AddSingleton<IOwnFinerGrids, WindowsMemory>();
        services.AddFireSimApp();
        services.AddDesktopCliffs(options.DataFolder); // cliffs from a photo: only this shell has it
        window.ShowScreens(services.BuildServiceProvider(), settings.Get());
        Application.Run(window);
        Task.Run(link.TurnOff).Wait(6000); // tells the phones that this computer goes away
        return 0;
    }

    /// <summary>What the build wrote into this program under that name (Fs.Desktop.csproj).</summary>
    private static string? Written(string name) =>
        System.Reflection.CustomAttributeExtensions.GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>(typeof(Program).Assembly).FirstOrDefault(a => a.Key == name)?.Value;

    private static bool HasWebView()
    {
        try
        {
            return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
        }
        catch (WebView2RuntimeNotFoundException)
        {
            return false;
        }
    }

    private static void StartLog(string file)
    {
        try
        {
            var log = TextWriter.Synchronized(new StreamWriter(new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true });
            Console.SetOut(log);
            Console.SetError(log);
            log.WriteLine($"FireSim {BuildInfo.VersionText(BuildInfo.Beta)} ({BuildInfo.BuildId()}), started {DateTime.Now:yyyy-MM-dd HH:mm:ss}, WebView2 {CoreWebView2Environment.GetAvailableBrowserVersionString()}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Another FireSim that runs holds the file: this one keeps no log.
        }
    }

    private static void Failed(Exception e, Options options)
    {
        Console.Error.WriteLine(e);
        Say($"Something went wrong: {e.Message}\n\nThe details are in {Path.Combine(options.DataFolder, "log.txt")}.", MessageBoxIcon.Error);
    }

    private static void Say(string text, MessageBoxIcon icon) => MessageBox.Show(text, "FireSim", MessageBoxButtons.OK, icon);

    private sealed class LogToError : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string category) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => level >= LogLevel.Warning;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? e, Func<TState, Exception?, string> text) => Console.Error.WriteLine($"{level}: {text(state, e)} {e}");
    }
}
