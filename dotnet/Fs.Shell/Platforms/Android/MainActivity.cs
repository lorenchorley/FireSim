// The one activity: the Back button, the system bars, the age of the web view (android/.../MainActivity.java and
// capacitor.config.ts).
using Android.App;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using AndroidX.Activity;
using AndroidX.Core.View;

namespace Fs.Shell;

// The name is that of the Capacitor application, so that its icon on a home screen stays after the update.
[Activity(Name = "au.firesim.app.MainActivity", Theme = "@style/FireSim.Launch", MainLauncher = true, Exported = true,
    LaunchMode = LaunchMode.SingleTask, WindowSoftInputMode = SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.KeyboardHidden | ConfigChanges.Keyboard | ConfigChanges.ScreenSize
        | ConfigChanges.Locale | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.UiMode
        | ConfigChanges.Navigation | ConfigChanges.Density)]
public sealed class MainActivity : MauiAppCompatActivity
{
    private static MainActivity? _current;
    private static BarColours? _colours;
    private readonly BarsDrawable _bars = new();

    /// <summary>The web view of the screens, for the Back button.</summary>
    public static WeakReference<Android.Webkit.WebView>? Page { get; set; }

    public static void ShowBars(BarColours colours)
    {
        _colours = colours;
        _current?.RunOnUiThread(() => _current?.Paint());
    }

    public static void KeepLit(bool on) => _current?.RunOnUiThread(() =>
    {
        if (on) _current?.Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
        else _current?.Window?.ClearFlags(WindowManagerFlags.KeepScreenOn);
    });

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        _current = this;

        // The page stays between the bars, on every version of Android; the strips behind them take the theme's colours.
        WindowCompat.SetDecorFitsSystemWindows(Window!, false);
        var content = FindViewById(Android.Resource.Id.Content)!;
        content.Background = _bars;
        ViewCompat.SetOnApplyWindowInsetsListener(content, new Insets(_bars));
        Paint();

        OnBackPressedDispatcher.AddCallback(this, new BackToPage(this));
        WarnAboutAnOldWebView();
    }

    protected override void OnDestroy()
    {
        if (_current == this) _current = null;
        base.OnDestroy();
    }

    private void Paint()
    {
        var c = _colours ?? BarColours.Of(new Fs.App.Settings(), (Resources!.Configuration!.UiMode & Android.Content.Res.UiMode.NightMask) == Android.Content.Res.UiMode.NightYes);
        _bars.Colours = c;
        _bars.InvalidateSelf();
        var icons = WindowCompat.GetInsetsController(Window!, Window!.DecorView)!;
        icons.AppearanceLightStatusBars = c.DarkStatusIcons;
        icons.AppearanceLightNavigationBars = c.DarkNavigationIcons;
        if (!OperatingSystem.IsAndroidVersionAtLeast(35))
        {
            // Before Android 15 the system paints the bars itself.
            Window.SetStatusBarColor(new Color(c.StatusBar));
            Window.SetNavigationBarColor(new Color(c.NavigationBar));
        }
    }

    private void WarnAboutAnOldWebView()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return; // older Android does not say which web view it has
        if (!WebViewVersion.IsTooOld(Android.Webkit.WebView.CurrentWebViewPackage?.VersionName)) return;
        new Android.App.AlertDialog.Builder(this).SetMessage(WebViewVersion.TOO_OLD)!.SetPositiveButton("OK", (_, _) => { })!.Show();
    }

    // Back goes to the screens first: they keep one history entry while a dialog, a screen, a menu or the run can be closed
    // (BackStack.cs). With no entry left, Back leaves the application as usual.
    private sealed class BackToPage(MainActivity activity) : OnBackPressedCallback(true)
    {
        public override void HandleOnBackPressed()
        {
            if (Page is { } page && page.TryGetTarget(out var web) && web.CanGoBack())
            {
                web.GoBack();
                return;
            }

            Enabled = false;
            activity.OnBackPressedDispatcher.OnBackPressed();
            Enabled = true;
        }
    }

    private sealed class Insets(BarsDrawable bars) : Java.Lang.Object, IOnApplyWindowInsetsListener
    {
        public WindowInsetsCompat OnApplyWindowInsets(Android.Views.View? view, WindowInsetsCompat? insets)
        {
            var s = insets!.GetInsets(WindowInsetsCompat.Type.SystemBars() | WindowInsetsCompat.Type.DisplayCutout())!;
            var keyboard = insets.GetInsets(WindowInsetsCompat.Type.Ime())!;
            view!.SetPadding(s.Left, s.Top, s.Right, Math.Max(s.Bottom, keyboard.Bottom));
            (bars.Top, bars.Bottom) = (s.Top, s.Bottom);
            bars.InvalidateSelf();
            return WindowInsetsCompat.Consumed!;
        }
    }

    private sealed class BarsDrawable : Drawable
    {
        private readonly Android.Graphics.Paint _paint = new();

        public BarColours? Colours { get; set; }
        public int Top { get; set; }
        public int Bottom { get; set; }
        public override int Opacity => (int)Format.Opaque;

        public override void Draw(Canvas canvas)
        {
            if (Colours is not { } c) return;
            var b = Bounds;
            Fill(canvas, c.Background, b.Top, b.Bottom);
            Fill(canvas, c.StatusBar, b.Top, b.Top + Top);
            Fill(canvas, c.NavigationBar, b.Bottom - Bottom, b.Bottom);
        }

        private void Fill(Canvas canvas, int colour, int top, int bottom)
        {
            _paint.Color = new Color(colour);
            canvas.DrawRect(Bounds.Left, top, Bounds.Right, bottom, _paint);
        }

        public override void SetAlpha(int alpha) { }
        public override void SetColorFilter(ColorFilter? colorFilter) { }
    }
}
