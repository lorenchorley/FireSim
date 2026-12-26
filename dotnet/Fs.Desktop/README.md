# The Windows program

`FireSim.exe`: a window with the screens of `Fs.App`, the map in WebView2, and the C# engine in the same process, on its own thread.
It needs Windows 10 or 11 (x64) and the WebView2 Runtime, which is part of Windows 11. .NET does not have to be installed.

## Make it

```
dotnet/Fs.Desktop/package.sh OUTPUT_FOLDER
```

It runs on Linux or in Git Bash, with the .NET 11 SDK, Node 22 and the repository's packages (`npm ci`). It writes a folder
`FireSim-VERSION-win-x64` and the same folder as a `.zip`. To install, unpack it anywhere; to start, double-click `FireSim.exe`.
The folders `public` (demo areas, historic days, the page for phones) and `wwwroot` (screens, map) must stay beside it.
It is not signed: Windows may warn at the first start of a copy that was downloaded.

The program is compiled ahead (ReadyToRun): the folder is about 50 MB larger, and the first run does not wait
for the compiler. A .NET memory limit of 3 GB was enough for this step; with 1.75 GB it stops with "Insufficient memory".

## What it writes, and where

Everything is in `%LOCALAPPDATA%\FireSim`, or in the folder given with `--data=FOLDER`:

| File or folder | What |
|---|---|
| `preferences.json` | settings, last choices of Setup |
| `window.json` | place and size of the window |
| `cache` | downloaded copies and saved areas |
| `webview` | files of WebView2 |
| `log.txt` | errors of the last start |
| `cliffs` | for an area, the detail read from a photo and the photo's credit, after **Save beside this area** |
| `models` | the depth model, only after a yes |

To remove the program, delete its folder and this one.

## Network

The program listens on no port. **Settings, Phone link** starts the host of `Fs.Host` in the same process: a phone on the same
network then opens the address on the screen, which holds the pairing code. It is off at every start. Windows asks once if
FireSim may use the network. `--phone-bind=IP` and `--phone-port=N` change where it listens.
Downloads (weather, terrain away from the demo areas) happen only as Setup says.

## Options

`FireSim.exe --help` shows them. `--query=debug=1` opens the developer tools of the web view (F12).

## Why Windows Forms

The window only holds the web view, so WPF gives nothing more. Windows Forms needs no XAML compiler, which keeps the build on Linux
simple, and its part of the runtime is smaller. Invariant globalization is on as everywhere; `PredefinedCulturesOnly` is off,
because Windows Forms makes a culture object when the user changes the keyboard layout.

## Checks on Windows

`Fs.Desktop.Check` is a console program, published with `-r win-x64 --self-contained`:
`zones` writes civil times and days of Sydney for 1916 to 2100 (the text must be the same on Linux and Windows), and
`run FOLDER [THREADS] [TIMES]` calculates a recorded run again, compares its hashes and prints the time it took.
