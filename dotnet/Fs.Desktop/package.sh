#!/bin/bash
# Makes the Windows program: one folder with FireSim.exe, and the same folder as a .zip. Runs on Linux or Windows (Git Bash) with
# the .NET 11 SDK, Node 22 and the repository's packages (npm ci at the root). Nothing is signed.
#   dotnet/Fs.Desktop/package.sh OUTPUT_FOLDER [more arguments for dotnet publish]
#   BETA=1 in front makes the first beta: its name, its title and Settings say so, and it keeps its data in a folder of its own.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd); repo=$(cd "$here/../.." && pwd); node=${NODE22:-node}
[ $# -ge 1 ] || { echo "usage: package.sh OUTPUT_FOLDER [more arguments for dotnet publish]"; exit 2; }
mkdir -p "$1"; out=$(cd "$1" && pwd); shift
version=$("$node" -p "require('$repo/package.json').version")
name=FireSim-$version-win-x64
[ -z "${BETA:-}" ] || { name=FireSim-beta-$BETA-win-x64; set -- -p:FireSimBeta="$BETA" -p:FireSimBetaDay="$(date +%F)" "$@"; }

# The page that the phone link serves: the web application, as `npm run build` makes it.
"$node" "$repo/node_modules/vite/bin/vite.js" build "$repo" --outDir "$out/phone-page" --emptyOutDir --sourcemap false --logLevel warn

rm -rf "${out:?}/$name" "$out/$name.zip"
dotnet publish "$here/Fs.Desktop.csproj" -c Release -o "$out/$name" -p:PhonePage="$out/phone-page" -m:2 "$@"
rm -rf "$out/phone-page"
[ -f "$out/$name/FireSim.exe" ] && [ -f "$out/$name/public/index.html" ] && [ -f "$out/$name/wwwroot/index.html" ] || { echo "The program is not complete."; exit 1; }

"$node" -e "
const fs = require('fs'), path = require('path'), { zipSync } = require('$repo/node_modules/fflate');
const [root, name] = process.argv.slice(1), files = {};
for (const e of fs.readdirSync(path.join(root, name), { recursive: true, withFileTypes: true }))
  if (e.isFile()) { const f = path.join(e.parentPath, e.name); files[path.relative(root, f).split(path.sep).join('/')] = [fs.readFileSync(f), { level: 6 }]; }
fs.writeFileSync(path.join(root, name + '.zip'), zipSync(files));
" "$out" "$name"
du -sh "$out/$name" "$out/$name.zip"
