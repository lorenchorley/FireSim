// The Android application object, which makes the MAUI application.
using Android.App;
using Android.Runtime;

namespace Fs.Shell;

[Application]
public sealed class MainApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
