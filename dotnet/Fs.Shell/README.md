# The Android application (`Fs.Shell`)

The screens of `Fs.App` in a .NET MAUI Blazor web view. The engine runs in the program, not in the web view. The demo
areas and historic days are in the package, so a run needs no network. It takes the place of the Capacitor application:
same application id (`au.firesim.app`), a higher versionCode (its own + 100), the same permissions, icons, activity name
and preference file, so that settings stay after an update.

| What the screens ask of the phone | Where |
|---|---|
| Settings, safety notice, last setup, address of the desktop | SharedPreferences `CapacitorStorage` |
| Saved areas and downloads | the application's files, folder `cache` |
| "Use my location" | the location service; asked only when the button is pressed |
| Data and short links, desktop link | .NET's own network stack. The link sends the origin `https://localhost`, so a desktop lets the phone in only with "allow the app" |
| Back button | `WebView.goBack()` while the screens have something to close |
| Screen kept lit | while a run plays or computes |
| How warm the phone is | the thermal status of `PowerManager` (Android 10 and later; before that it is not known). Moderate counts as warm, severe and above as hot |
| Status and navigation bars | the colours of the theme (`ThemeChrome`); the page lies between them |
| A file for the user | the share sheet |

The plain C# is in `Shared/` and is tested in `Fs.Shell.Tests` on any computer.

## Build

Linux with the .NET SDK of `global.json`, `dotnet workload install maui-android`, a JDK 21, the Android SDK, and Node 22
with the packages of the repository (`npm ci`), for the map. From `dotnet/`:

```sh
dotnet publish Fs.Shell -c Release -p:AndroidSdkDirectory=$ANDROID_HOME -p:JavaSdkDirectory=$JAVA_HOME
```

The package is signed with the debug key that the build makes on that computer. That is for testing only: Android
installs an update only over a package signed with the same key, so the release needs the owner's key, which is never in
this repository.

Trimming keeps every `Fs.*` assembly whole. `bash Fs.Shell.TrimCheck/run.sh` writes a scenario and a picture with those
settings and reads them back.

`FS_APK=<package> FS_AAPT2=<aapt2> dotnet test --project Fs.Shell.Tests` also looks inside a built package.

## What does not come over from the Capacitor application

Areas saved for offline use and downloaded tiles were in the storage of the web view (IndexedDB). This application
cannot read them: they are downloaded again.
