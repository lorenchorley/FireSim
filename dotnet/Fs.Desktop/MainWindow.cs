// The window: a Windows Forms frame around the web view that shows the screens.
using System.Runtime.InteropServices;
using System.Text.Json;
using Fs.App;
using Fs.App.Contracts;
using Microsoft.AspNetCore.Components.WebView.WindowsForms;
using Microsoft.Extensions.FileProviders;
using Microsoft.Web.WebView2.Core;
using Appearance = Fs.App.Appearance;

namespace Fs.Desktop;

public sealed partial class MainWindow : Form
{
    private readonly Options _options;
    private readonly string _placeFile;
    private Settings _theme = new();

    public MainWindow(Options options)
    {
        _options = options;
        _placeFile = Path.Combine(options.DataFolder, "window.json");
        Text = BuildInfo.Beta is null ? "FireSim" : "FireSim beta";
        if (Environment.ProcessPath is { } program) Icon = Icon.ExtractAssociatedIcon(program);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(420, 480);
        ClientSize = LogicalToDeviceUnits(new Size(1280, 800));
        if (options.Size is { } size) ClientSize = size;
        else RestorePlace();
    }

    /// <summary>Puts the web view in the window. The services need the window, so it comes second.</summary>
    public void ShowScreens(IServiceProvider services, Settings saved)
    {
        _theme = saved;
        var view = new AppView(Path.Combine(AppContext.BaseDirectory, "public")) { Dock = DockStyle.Fill, StartPath = _options.Query.Length > 0 ? "/?" + _options.Query : "/" };
        view.WebView.DefaultBackgroundColor = BackColor = Background(Look(saved));
        view.BlazorWebViewInitializing += (_, e) => e.UserDataFolder = Path.Combine(_options.DataFolder, "webview");
        view.BlazorWebViewInitialized += (_, e) => Prepare(e.WebView.CoreWebView2);
        view.HostPage = Path.Combine("wwwroot", "index.html");
        view.Services = services;
        view.RootComponents.Add(new RootComponent("#app::after", typeof(Root), null));
        Controls.Add(view);
    }

    private CoreWebView2? _core;

    /// <summary>Private memory (bytes) of this program and of the processes of its web view. On the thread of the window.</summary>
    public long MemoryHeld()
    {
        long sum = 0;
        int[] web = _core is null ? [] : [.. _core.Environment.GetProcessInfos().Select(p => p.ProcessId)];
        foreach (var id in web.Append(Environment.ProcessId))
        {
            try
            {
                using var process = System.Diagnostics.Process.GetProcessById(id);
                sum += process.PrivateMemorySize64;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // It ended in between.
            }
        }

        return sum;
    }

    private void Prepare(CoreWebView2 core)
    {
        _core = core;
        var s = core.Settings;
        s.AreDevToolsEnabled = AppParams.Parse("?" + _options.Query).Debug;
        s.AreDefaultContextMenusEnabled = s.AreDevToolsEnabled; // its menu has "Reload", which would end the run
        s.AreBrowserAcceleratorKeysEnabled = s.AreDevToolsEnabled; // F5 too
        s.IsStatusBarEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        // The page asks for the position only when the user presses the button for it. Windows has its own switch behind this.
        core.PermissionRequested += (_, e) =>
        {
            e.State = e.PermissionKind == CoreWebView2PermissionKind.Geolocation ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
            e.SavesInProfile = false;
        };
        core.ProcessFailed += (_, e) => Console.Error.WriteLine($"The web view failed: {e.ProcessFailedKind}, {e.Reason}, exit code {e.ExitCode}");
    }

    /// <summary>Runs on the thread of the window, after the event of the web view in progress: a dialog inside such an event would block it.</summary>
    public Task<T> Later<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        BeginInvoke(() =>
        {
            try
            {
                done.SetResult(work());
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });
        return done.Task;
    }

    // ── the colours of the frame ──

    public void ShowTheme(Settings settings)
    {
        _theme = settings;
        var look = Look(settings);
        BackColor = Background(look);
        if (!IsHandleCreated) return;
        var dark = look.Theme == "dark" ? 1 : 0;
        _ = DwmSetWindowAttribute(Handle, UseImmersiveDarkMode, ref dark, sizeof(int));
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ShowTheme(_theme);
    }

    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        ShowTheme(_theme); // "same as the system" follows the system
    }

    private static Appearance Look(Settings s) => SettingsModel.ResolveAppearance(s, Application.SystemColorMode == SystemColorMode.Dark);

    /// <summary>--bg of styles/tokens.css.</summary>
    private static Color Background(Appearance a) => (a.Theme == "dark", a.HighContrast) switch
    {
        (false, false) => Color.FromArgb(0xf1, 0xf3, 0xf4),
        (true, false) => Color.FromArgb(0x20, 0x21, 0x24),
        (false, true) => Color.White,
        (true, true) => Color.Black,
    };

    private const int UseImmersiveDarkMode = 20;

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    // ── the place of the window, from one start to the next ──

    private sealed record Place(int X, int Y, int Width, int Height, bool Maximized);

    private void RestorePlace()
    {
        try
        {
            if (!File.Exists(_placeFile) || JsonSerializer.Deserialize<Place>(File.ReadAllText(_placeFile)) is not { } p) return;
            var bounds = new Rectangle(p.X, p.Y, p.Width, p.Height);
            // A screen that is no longer there would hide the window.
            if (!Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(Rectangle.Inflate(bounds, -60, -60)))) return;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            if (p.Maximized) WindowState = FormWindowState.Maximized;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // the default place
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (_options.Size is null)
        {
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            try
            {
                File.WriteAllText(_placeFile, JsonSerializer.Serialize(new Place(b.X, b.Y, b.Width, b.Height, WindowState == FormWindowState.Maximized)));
            }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException)
            {
                // the default place next time
            }
        }

        base.OnFormClosed(e);
    }

    /// <summary>The page also gets the bundled files under their own paths (demo/SITE/imagery.jpg).</summary>
    private sealed class AppView(string publicFolder) : BlazorWebView
    {
        public override IFileProvider CreateFileProvider(string contentRootDir) => new CompositeFileProvider(base.CreateFileProvider(contentRootDir), new PhysicalFileProvider(publicFolder));
    }
}
