#!/bin/bash
# Publish the check trimmed and run it. From dotnet/.
set -e
out=$(mktemp -d)
dotnet publish Fs.Shell.TrimCheck -c Release -r linux-x64 -o "$out" -m:2
"$out/Fs.Shell.TrimCheck" "$(cd .. && pwd)/public"
