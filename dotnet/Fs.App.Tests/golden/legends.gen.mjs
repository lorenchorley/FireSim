// Writes legends.json from the TypeScript legends, which the C# ones must copy word for word. From the repository root:
//   node_modules/.bin/esbuild src/ui/legends.ts --bundle --format=esm --outfile=/tmp/legends.mjs
//   node dotnet/Fs.App.Tests/golden/legends.gen.mjs /tmp/legends.mjs > dotnet/Fs.App.Tests/golden/legends.json
import { pathToFileURL } from 'node:url';

const L = await import(pathToFileURL(process.argv[2]).href);
const entry = (value, colour, label, words) => ({ value, colour, label, ...(words === undefined ? {} : { words }) });
const two = [entry(0, '#000000', 'low', 'little'), entry(1, '#ffffff', 'high', '')];
const external = [
  { overlay: 'ros', ext: { title: 'T', units: 'u', kind: 'continuous', entries: two, gradient: 'g', noData: { colour: '#111111', label: 'none' }, note: 'n' } },
  { overlay: 'slope', ext: { title: 'T', units: 'u', kind: 'continuous', entries: two } },
  { overlay: 'aspect', ext: { title: 'T', units: 'u', kind: 'cyclic', entries: two, noData: { colour: '#111111', label: 'none' } } },
  { overlay: 'intensity', ext: { title: 'T', units: 'u', kind: 'classes', entries: two } },
  { overlay: 'none', ext: { title: 'T', units: 'u', kind: 'categorical', entries: two, noData: { colour: '#111111', label: 'none' } } },
];
// The classes legend of an overlay keeps its meaning notes when the renderer has as many classes.
const intensity = L.legendFor('intensity');
external.push({ overlay: 'intensity', ext: { title: 'T', units: 'u', kind: 'classes', entries: intensity.classes.map((c, i) => entry(i, c.colour, c.label, i % 2 ? 'w' : undefined)) } });

const ids = L.OVERLAY_OPTIONS.map((o) => o.id).concat(['elevation', 'landform', 'canopyHeight', 'canopyCover', 'elevatedHazard', 'elevatedHeight', 'surfaceHazard', 'nearSurfaceHazard', 'barkHazard', 'grassCuring', 'fireHistoryKind', 'homeDensity', 'roadAccess', 'windSpeed']);
console.log(JSON.stringify({
  options: L.OVERLAY_OPTIONS,
  snapshot: [...L.SNAPSHOT_LAYER_OVERLAYS],
  legends: Object.fromEntries([...new Set(ids)].map((id) => [id, L.legendFor(id)])),
  fuel: Array.from({ length: 13 }, (_, i) => L.fuelColour(i)),
  driver: Array.from({ length: 12 }, (_, i) => L.driverColour(i)),
  gradient: L.rampGradient(L.legendFor('arrival').stops),
  external: external.map((e) => ({ ...e, legend: L.fromExternalLegend(e.ext, L.legendFor(e.overlay)) })),
}, null, 1));
