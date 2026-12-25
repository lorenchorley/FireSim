#!/bin/bash
# publish-win.sh STANDARD_RECORDING HIGH_RECORDING OUT_FOLDER [dotnet publish options, e.g. -p:PublishReadyToRun=true]
# Makes a folder that runs on a 64-bit Windows computer with nothing installed: OUT_FOLDER\run.cmd (at most two minutes).
# The two recordings are folders with an init.bin (node dotnet/ts-export/run.mjs export ..., see reports/WIRING.md).
set -e
std=$(realpath "$1") high=$(realpath "$2") out=$(realpath -m "$3")
shift 3
cd "$(dirname "$0")"
# The lock file of the runtime packs stays in obj/: the committed ones keep their content.
dotnet publish Fs.Perf.csproj -c Release -r win-x64 --self-contained -m:2 -p:NuGetLockFilePath=obj/win-x64.lock.json -o "$out" "$@"
mkdir -p "$out/standard" "$out/high"
cp "$std/init.bin" "$out/standard/"
cp "$high/init.bin" "$out/high/"
printf '@echo off\r\n"%%~dp0Fs.Perf.exe" --matrix "%%~dp0." %%*\r\n' > "$out/run.cmd"
echo "made $out"
