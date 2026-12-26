// The ground and the weather that the TypeScript builder makes of some places, without the network: one JSON line on
// standard output. Used by areas.spec.ts, which starts it with Node 22 (the reference of the port).
//   node areas-reference.mjs '[{"name":"grose","centre":{"lat":-33.62,"lon":150.33},"demoSiteId":"grose","replayId":"grose-2019-12-19"}]'
import { createHash } from 'node:crypto';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { build, OUT, ROOT } from '../conformance/build.mjs';

await build();
const { setNodePublicDir } = await import(pathToFileURL(join(OUT, 'assets.mjs')).href);
setNodePublicDir(join(ROOT, 'public')); // a bundle looks for it beside itself, and without it the ground is made up
const { buildScenario } = await import(pathToFileURL(join(OUT, 'builder.mjs')).href);

const out = {};
for (const { name, centre, demoSiteId, replayId } of JSON.parse(process.argv[2])) {
  const s = await buildScenario({
    name,
    centre,
    extent: 6000,
    ...(demoSiteId ? { demoSiteId } : {}),
    weather: replayId ? { kind: 'replay', replayId } : { kind: 'preset', presetId: 'hot-nw-sw-change', start: Date.UTC(2025, 11, 20, 1) },
    duration: 6 * 3600,
    online: false,
    options: { fireCellSize: 30 },
  });
  const e = s.terrain.elevation;
  out[name] = {
    source: s.terrain.source,
    cells: e.length,
    sha256: createHash('sha256').update(new Uint8Array(e.buffer, e.byteOffset, e.byteLength)).digest('hex'),
    weatherKind: s.weather.kind,
    ...(replayId ? { startTime: s.startTime, weather: createHash('sha256').update(JSON.stringify(s.weather.hours.map((h) => [h.time, h.temperature, h.relativeHumidity, h.windSpeed10, h.windDir10]))).digest('hex') } : {}),
  };
}
process.stdout.write(`${JSON.stringify(out)}\n`);
