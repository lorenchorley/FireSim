/**
 * Goldens of the scenario builder's parity test (InitParityTests.cs): builds every request of requests.json with the app's own TypeScript, offline,
 * with fixed clocks, and writes for each the length of the start message, its SHA-256 with the keys sorted and one SHA-256 per part of the scenario and of the data plan.
 * It reads the app's code and never edits it. Run by make-goldens.mjs.
 */
import { createHash } from 'node:crypto';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { setNodePublicDir } from '../../../src/data/assets';
import { loadBundleManifest } from '../../../src/data';
import { buildScenario } from '../../../src/scenario/build';
import { planScenarioData } from '../../../src/scenario/estimate';
import { civilToUtc } from '../../../src/scenario/time';
import { withoutContext } from '../../../src/sim/client';
import { decodeValue, encodeMessage } from '../../../src/sim/remote/codec';

const repoRoot = process.env.FS_REPO_ROOT ?? process.cwd();
const outDir = process.argv[2]!;
setNodePublicDir(join(repoRoot, 'public') + '/');
const FIXED_NOW = Date.UTC(2026, 9, 1, 0, 0, 0);
Date.now = () => FIXED_NOW;
performance.now = () => 0;
globalThis.fetch = async (input) => {
  throw new Error(`the goldens are built offline, a request went to ${String(input)}`);
};

/** The canonical text of a decoded tree: keys sorted, numbers as the bits of the double, typed arrays as their bytes' hash. */
function canonical(v: unknown): string {
  if (v === null) return 'n';
  if (v === undefined) return 'u';
  if (typeof v === 'boolean') return v ? 't' : 'f';
  if (typeof v === 'number') {
    const b = Buffer.alloc(8);
    b.writeDoubleBE(Number.isNaN(v) ? NaN : v);
    return `d${b.toString('hex')};`;
  }
  if (typeof v === 'string') return `s${v.length}:${v}`;
  if (ArrayBuffer.isView(v)) return `T${v.byteLength}:${createHash('sha256').update(new Uint8Array(v.buffer, v.byteOffset, v.byteLength)).digest('hex')}`;
  if (Array.isArray(v)) return `[${v.map(canonical).join('')}]`;
  const o = v as Record<string, unknown>;
  return `{${Object.keys(o)
    .filter((k) => o[k] !== undefined)
    .sort()
    .map((k) => `${canonical(k)}${canonical(o[k])}`)
    .join('')}}`;
}

const isPlain = (v: unknown): v is Record<string, unknown> => typeof v === 'object' && v !== null && !Array.isArray(v) && !ArrayBuffer.isView(v);

// The C# codec writes an object's fields in the order of the class, the TypeScript in the order each literal was built.
// The frame is therefore also compared with every object's keys sorted: same codec, same values, same tags.
const sortKeys = (v: unknown): unknown => {
  if (Array.isArray(v)) return v.map(sortKeys);
  if (!isPlain(v)) return v;
  return Object.fromEntries(
    Object.keys(v)
      .sort()
      .map((k) => [k, sortKeys(v[k])]),
  );
};

mkdirSync(outDir, { recursive: true });
const hash = (parts: Record<string, string>, dump: string[], name: string, v: unknown): void => {
  const text = canonical(v);
  parts[name] = createHash('sha256').update(text, 'utf8').digest('hex').slice(0, 16);
  dump.push(`${name}\t${text}`);
};

const manifest = await loadBundleManifest();
const goldens: Record<string, unknown> = {};
for (const r of JSON.parse(readFileSync(join(repoRoot, 'dotnet/Fs.Scenario.Tests/Parity/requests.json'), 'utf8'))) {
  const w = r.weather;
  const start = Array.isArray(w.start) ? civilToUtc(w.start[0], w.start[1], w.start[2], w.start[3]) : undefined;
  const req = {
    centre: { lat: r.centre[0], lon: r.centre[1] },
    extent: r.extent,
    ...(r.demoSiteId ? { demoSiteId: r.demoSiteId } : {}),
    weather: { ...w, ...(start !== undefined ? { start } : {}) },
    duration: r.duration,
    online: false,
    now: FIXED_NOW,
    ...(r.tier ? { options: { tier: r.tier } } : {}),
    ...(r.beltKit ? { beltKit: r.beltKit } : {}),
  };
  const scenario = await buildScenario(req as never);
  const bytes = encodeMessage({ type: 'init', scenario: withoutContext(scenario) });
  writeFileSync(join(outDir, `${r.name}.init.bin`), bytes);
  const tree = (decodeValue(bytes) as { scenario: Record<string, unknown> }).scenario;
  const parts: Record<string, string> = {};
  const dump: string[] = [];
  for (const [k, v] of Object.entries(tree)) {
    if (k === 'datasets') for (const d of v as { id: string }[]) hash(parts, dump, `datasets/${d.id}`, d);
    else if (isPlain(v)) for (const [k2, v2] of Object.entries(v)) hash(parts, dump, `${k}/${k2}`, v2);
    else hash(parts, dump, k, v);
  }
  if (tree.datasets) hash(parts, dump, 'datasetOrder', (tree.datasets as { id: string }[]).map((d) => d.id));
  // The places are kept out of the message; they are compared as a part of their own.
  hash(parts, dump, 'context', scenario.context);
  const plan = planScenarioData(req as never, { manifest, packs: [], cachedKeys: new Set(), storedWeather: false });
  for (const d of decodeValue(encodeMessage({ type: 'init', scenario: { datasets: plan } as never })).scenario.datasets as { id: string }[]) hash(parts, dump, `plan/${d.id}`, d);
  writeFileSync(join(outDir, `${r.name}.parts.txt`), dump.join('\n') + '\n');
  const sorted = encodeMessage(sortKeys(decodeValue(bytes)) as never);
  goldens[r.name] = { bytes: bytes.byteLength, sortedSha256: createHash('sha256').update(sorted).digest('hex'), parts };
  console.log(`${r.name}: ${bytes.byteLength} bytes`);
}
writeFileSync(join(outDir, 'goldens.json'), JSON.stringify(goldens, null, 1) + '\n');
