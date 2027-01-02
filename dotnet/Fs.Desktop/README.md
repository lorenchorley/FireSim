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

A beta (`BETA=1 dotnet/Fs.Desktop/package.sh OUTPUT_FOLDER`, folder `FireSim-beta-1-win-x64`) keeps all this in `%LOCALAPPDATA%\FireSim-beta`.
It can stay beside the normal program and never reads or changes its data. Only the phone link uses the same port in both (4300):
switch it on in one of them at a time, or give one of them another `--phone-port`.

## Network

The program listens on no port. **Settings, Phone link** starts the host of `Fs.Host` in the same process: a phone on the same
network then opens the address on the screen, which holds the pairing code. It is off at every start. Windows asks once if
FireSim may use the network. `--phone-bind=IP` and `--phone-port=N` change where it listens.
Downloads (weather, terrain away from the demo areas) happen only as Setup says.

## The finer grids

Setup, under Run, has the row Desktop detail: Standard, Finer (20 m cells) and Finest (10 m cells). No other program is needed: the engine of this
program calculates them (`WindowsMemory.cs` registers `IOwnFinerGrids`; the phone and the web have none and keep their limits). Before a start the
program compares the free memory with what the run needs, says when there is not enough, and offers the next coarser grid. It also says the
expected calculation time: from the last run of the same kind on this computer (`ownSpeeds` in `preferences.json`), or before the first
one from the runs in `dotnet/reports/6-host-parity.md`. The High 3-D air is left out where it is too slow for the grid (`Fs.App/OwnDetail.cs`).

## Options

`FireSim.exe --help` shows them. `--query=debug=1` opens the developer tools of the web view (F12).

## Why Windows Forms

The window only holds the web view, so WPF gives nothing more. Windows Forms needs no XAML compiler, which keeps the build on Linux
simple, and its part of the runtime is smaller. Invariant globalization is on as everywhere; `PredefinedCulturesOnly` is off,
because Windows Forms makes a culture object when the user changes the keyboard layout.

## Checks on Windows

`Fs.Desktop.Check` is a console program, published with `-r win-x64 --self-contained`:
`speed PUBLIC KM LEVEL TIER THREADS HOURS` times each hour of fire at Katoomba for a level and a tier (PUBLIC is the folder `public` of the program),
`zones` writes civil times and days of Sydney for 1916 to 2100 (the text must be the same on Linux and Windows), and
`run FOLDER [THREADS] [TIMES]` calculates a recorded run again, compares its hashes and prints the time it took.
