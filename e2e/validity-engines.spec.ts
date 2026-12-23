/**
 * Reproducibility across engines (plan 15d idea 19; contract 0.10.0, 4.3 item 7): the golden scenarios (src/sim/validation/golden/specs.ts) are built
 * in Node and run there with the real `Simulation`; the same scenarios, as bytes, are handed to the production build's own SimClient, which runs the engine
 * in a Web Worker of Chromium. The snapshot fingerprint (the golden hash: every typed array and value of the snapshot but the wall-clock field, the insights since
 * the last picture and the ember landing layer) is taken at every golden mark in both places, with the very same code (the source text of engines.ts).
 * The spec always says by how much they differ: which marks, which parts of the snapshot, the burnt area and head rate, the arrival-time percentiles and the
 * largest difference of the arrival-time raster, the spot fires, the moisture, the 3-D air.
 * What it fails on (passMarks.json `crossEngine`, with its revision): a synthetic golden whose hash is not identical in the two places (the first measurement found all four
 * identical), or a real-terrain golden whose summary numbers (burnt area and head rate at the marks, arrival-time percentiles) differ by more than the stated cross-engine
 * tolerance of its file (`tolerance.crossEngine` in src/sim/validation/golden/*.json; before the first recording, the one of passMarks.json). The first measurement found the Katoomba hashes
 * differing at the last mark: that is the recorded finding. src/sim/validation/golden/golden.test.ts holds the control: the same worker message loop in Node gives
 * the hashes of a direct run, so a difference here is the JavaScript engine's or the worker's, not the host's.
 * With FIRESIM_WRITE_CROSS_ENGINE=1 the outcome is written to src/sim/validation/results/cross-engine.json (the card and the register read it).
 * One Node, one Chromium, one machine; no phone engine. A second, short test opens the validation card on the running app.
 */
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import type { Page } from '@playwright/test';
// Only engines.ts: it imports nothing, and Playwright's own loader refuses the JSON imports of the rest of the kit.
import { GOLDEN_HASH_SKIP, PAGE_HASH_SOURCE, REVIVE_SOURCE } from '../src/sim/validation/golden/engines';
import { expect, test } from './fixtures';
import { acceptNotice } from './helpers';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');

interface MarkRow {
  hash: number;
  parts: Record<string, number>;
  burntAreaHa: number;
  headRosKmh: number;
}
interface Final {
  spotFires: Record<string, unknown>[];
  moisture: string | null;
  atm: { u: string | null; v: string | null; w: string | null } | null;
  fireWind: { u: string | null; v: string | null } | null;
}
interface IndexEntry {
  id: string;
  tier: string;
  until: number;
  marks: number[];
  node: { at: Record<string, MarkRow>; final: Final | null; arrivalB64: string };
}
interface BrowserOut {
  at: Record<string, MarkRow>;
  final: Final | null;
  arrivalB64: string;
  workerKind: string;
}

/** Build any scenario through the UI so that the page holds the debug handle (the app's real services, the real worker). */
async function openWithHandle(page: Page): Promise<void> {
  await page.goto('/?debug=1');
  await page.getByTestId('setup').waitFor();
  await page.waitForTimeout(1200);
  if (await page.getByTestId('notice').count()) await acceptNotice(page);
  await page.getByTestId('site-katoomba').click();
  await page.getByTestId('weather-source').getByRole('radio', { name: 'Preset' }).check();
  await page.getByTestId('preset-hot-nw-sw-change').click();
  const online = page.getByTestId('online').getByRole('switch');
  if (await online.isChecked()) await page.getByTestId('online').click();
  await page.getByTestId('detail').getByRole('radio', { name: /Fast/ }).check({ force: true });
  await page.getByTestId('duration').getByRole('radio', { name: /^1 h/ }).check({ force: true });
  await page.getByTestId('build').click();
  await expect(page.getByTestId('sim')).toBeVisible({ timeout: 180_000 });
}

const bytes = (b64: string): Buffer => Buffer.from(b64, 'base64');
const f32 = (b64: string): Float32Array => {
  const b = bytes(b64);
  return new Float32Array(b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength));
};
const i16 = (b64: string): Int16Array => {
  const b = bytes(b64);
  return new Int16Array(b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength));
};
/** Largest absolute difference of two decoded arrays (Infinity entries must agree). */
const maxAbs = (a: ArrayLike<number>, b: ArrayLike<number>): number => {
  let m = 0;
  for (let k = 0; k < Math.max(a.length, b.length); k++) {
    const x = a[k]!;
    const y = b[k]!;
    if (Object.is(x, y)) continue;
    m = Math.max(m, Number.isFinite(x) && Number.isFinite(y) ? Math.abs(x - y) : Infinity);
  }
  return m;
};
const rel = (a: number, b: number): number => (a === b ? 0 : Math.abs(a - b) / Math.max(Math.abs(a), 1e-12));
/** The percentile rule of the golden summaries (harness `quantile`). */
const quantile = (v: number[], q: number): number => {
  const s = [...v].sort((a, b) => a - b);
  return s[Math.min(s.length - 1, Math.max(0, Math.floor(q * (s.length - 1))))]!;
};
const roundUp1 = (x: number): number => (x <= 0 ? 0 : Number(`1e${Math.floor(Math.log10(x))}`) * Math.ceil(x / Number(`1e${Math.floor(Math.log10(x))}`)));

/**
 * What:  the snapshot hashes and summary numbers of the six fixed scenarios, run in Node and in the page's own Web Worker.
 * Why:   the app promises the same result for the same choices, and every other test runs in Node only.
 * ELI18: We run the same fire in two programs. The two fires must agree.
 */
test('the golden scenarios give the same snapshot hashes when they run in Node and in a browser worker', async ({ page }, testInfo) => {
  // Arrange
  test.setTimeout(1_800_000);
  const dir = testInfo.outputPath('validity');
  mkdirSync(dir, { recursive: true });
  // Node: build, serialise and run every golden scenario (about a minute).
  execFileSync('node', ['scripts/validity-engines-export.mjs', dir], { cwd: root, stdio: 'inherit', timeout: 900_000 });
  const index = JSON.parse(readFileSync(resolve(dir, 'index.json'), 'utf8')) as { skip: string[]; scenarios: IndexEntry[] };
  expect(index.skip).toEqual([...GOLDEN_HASH_SKIP]);
  await page.route('**/__validity/*', async (route) => {
    const name = route.request().url().split('/__validity/')[1]!.split('?')[0]!;
    const body = readFileSync(resolve(dir, name));
    await route.fulfill({ body, contentType: name.endsWith('.json') ? 'application/json' : 'application/octet-stream' });
  });
  await openWithHandle(page);
  const browser = `Chromium ${page.context().browser()?.version() ?? '?'}`;

  // Act
  const failures: string[] = [];
  const perScenario: Record<string, unknown>[] = [];
  const notes: string[] = [];
  let marksCompared = 0;
  let identicalScenarios = 0;
  let worstRelative = 0;
  for (const sc of index.scenarios) {
    const out = (await page.evaluate(
      async ({ id, marks, hashSrc, reviveSrc, skip }) => {
        const fs = (window as unknown as { __firesim: { services: { createLocalController(): { init(s: unknown): Promise<unknown>; run(t: number): void; on(e: string, cb: (s: any) => void): () => void; dispose(): void } } } }).__firesim;
        const hasher = (0, eval)(hashSrc) as { hash(s: unknown, k: string[]): number; parts(s: unknown, k: string[]): Record<string, number> };
        const revive = (0, eval)(reviveSrc) as (v: unknown, buf: ArrayBuffer) => unknown;
        const json = await (await fetch(`__validity/${id}.json`)).json();
        const buf = await (await fetch(`__validity/${id}.bin`)).arrayBuffer();
        const scenario = revive(json, buf);
        const c = fs.services.createLocalController();
        const b64 = (a: ArrayBufferView | undefined | null): string | null => {
          if (!a) return null;
          const u = new Uint8Array(a.buffer, a.byteOffset, a.byteLength);
          let bin = '';
          for (let i = 0; i < u.length; i += 8192) bin += String.fromCharCode(...u.subarray(i, i + 8192));
          return btoa(bin);
        };
        const res: { at: Record<string, unknown>; final: unknown; arrivalB64: string; workerKind: string } = { at: {}, final: null, arrivalB64: '', workerKind: typeof Worker === 'function' ? 'Web Worker' : 'in-thread' };
        const last = marks[marks.length - 1]!;
        c.on('snapshot', (s: any) => {
          if (!marks.includes(s.time) || String(s.time) in res.at) return;
          res.at[String(s.time)] = { hash: hasher.hash(s, skip), parts: hasher.parts(s, skip), burntAreaHa: s.stats.burntAreaHa, headRosKmh: s.stats.headRos * 3.6 };
          if (s.time === last) {
            res.arrivalB64 = b64(s.fire.arrivalTime)!;
            res.final = {
              spotFires: JSON.parse(JSON.stringify(s.spotFires)),
              moisture: b64(s.moisture),
              atm: s.atmosphere ? { u: b64(s.atmosphere.u), v: b64(s.atmosphere.v), w: b64(s.atmosphere.w) } : null,
              fireWind: s.fireWind ? { u: b64(s.fireWind.u), v: b64(s.fireWind.v) } : null,
            };
          }
        });
        await c.init(scenario);
        for (const m of marks) {
          await new Promise<void>((done) => {
            const off = c.on('snapshot', (s: any) => {
              if (s.time >= m - 1e-6) {
                off();
                done();
              }
            });
            c.run(m);
          });
        }
        c.dispose();
        return res;
      },
      { id: sc.id, marks: sc.marks, hashSrc: PAGE_HASH_SOURCE, reviveSrc: REVIVE_SOURCE, skip: index.skip },
    )) as BrowserOut;
    expect(out.workerKind, 'the engine ran in a Web Worker').toBe('Web Worker');

    // 1. The hashes, mark by mark.
    const diffs: string[] = [];
    const differingMarks: number[] = [];
    for (const m of sc.marks) {
      marksCompared++;
      const n = sc.node.at[String(m)]!;
      const b = out.at[String(m)];
      if (!b) {
        diffs.push(`no snapshot at ${m} s in the browser`);
        continue;
      }
      if (n.hash === b.hash) continue;
      differingMarks.push(m);
      const parts = Object.keys(n.parts).filter((k) => n.parts[k] !== b.parts[k]);
      diffs.push(`at ${m} s the hashes differ (Node ${n.hash}, browser ${b.hash}); parts that differ: ${parts.join(', ') || 'none found'}`);
    }
    // 2. By how much: the golden summary numbers, then the parts of the last mark.
    const nodeArr = f32(sc.node.arrivalB64);
    const brArr = f32(out.arrivalB64);
    const burnt = (a: Float32Array): number[] => Array.from(a).filter((t) => t <= sc.until);
    const rels: Record<string, number> = {};
    for (const m of sc.marks) {
      const n = sc.node.at[String(m)]!;
      const b = out.at[String(m)]!;
      rels[`burntAreaHa@${m}s`] = rel(n.burntAreaHa, b.burntAreaHa);
      rels[`headRosKmh@${m}s`] = rel(n.headRosKmh, b.headRosKmh);
    }
    for (const [name, q] of [['p10', 0.1], ['p25', 0.25], ['p50', 0.5], ['p75', 0.75], ['p90', 0.9]] as const) rels[`arrival.${name}`] = rel(quantile(burnt(nodeArr), q), quantile(burnt(brArr), q));
    const maxRelative = Math.max(...Object.values(rels));
    let cellsOnlyOne = 0;
    for (let k = 0; k < nodeArr.length; k++) if (Number.isFinite(nodeArr[k]!) !== Number.isFinite(brArr[k]!)) cellsOnlyOne++;
    const detail: Record<string, unknown> = { arrivalMaxDifferenceS: maxAbs(nodeArr, brArr), cellsBurntInOneOnly: cellsOnlyOne, cellsBurnt: burnt(nodeArr).length, maxRelativeSummary: maxRelative };
    const nf = sc.node.final;
    const bf = out.final;
    if (nf && bf) {
      const sa = nf.spotFires;
      const sb = bf.spotFires;
      let spotAbs = 0;
      let spotRel = 0;
      let spotFields = 0;
      for (let i = 0; i < Math.min(sa.length, sb.length); i++)
        for (const key of Object.keys(sa[i]!)) {
          const x = sa[i]![key];
          const y = sb[i]![key];
          if (typeof x === 'number' && typeof y === 'number' && x !== y) {
            spotFields++;
            spotAbs = Math.max(spotAbs, Math.abs(x - y));
            spotRel = Math.max(spotRel, rel(x, y));
          }
        }
      Object.assign(detail, {
        spotFires: { node: sa.length, browser: sb.length, fieldsDifferent: spotFields, largestAbsoluteDifference: spotAbs, largestRelativeDifference: spotRel },
        moistureMaxAbsDifferencePct: nf.moisture && bf.moisture ? maxAbs(f32(nf.moisture), f32(bf.moisture)) : null,
        airMaxAbsDifferenceMs: nf.atm?.u && bf.atm?.u ? Math.max(maxAbs(f32(nf.atm.u), f32(bf.atm.u)), maxAbs(f32(nf.atm.v!), f32(bf.atm.v!)), maxAbs(f32(nf.atm.w!), f32(bf.atm.w!))) : null,
        fireWindMaxAbsDifference001Ms: nf.fireWind?.u && bf.fireWind?.u ? Math.max(maxAbs(i16(nf.fireWind.u), i16(bf.fireWind.u)), maxAbs(i16(nf.fireWind.v!), i16(bf.fireWind.v!))) : null,
      });
    }
    if (!diffs.length) identicalScenarios++;
    worstRelative = Math.max(worstRelative, maxRelative);

    // 3. The verdict: a synthetic golden must be identical; a real-terrain one within the tolerance its file states.
    const file = resolve(root, `src/sim/validation/golden/${sc.id}.json`);
    const stated = existsSync(file)
      ? (JSON.parse(readFileSync(file, 'utf8')) as { tolerance: { crossEngine: number } }).tolerance.crossEngine
      : (JSON.parse(readFileSync(resolve(root, 'src/sim/validation/passMarks.json'), 'utf8')) as { marks: { golden: { toleranceCrossEngine: number } } }).marks.golden.toleranceCrossEngine;
    const realTerrain = sc.id.startsWith('katoomba');
    if (diffs.length && !realTerrain) failures.push(`${sc.id}: ${diffs.join('; ')}`);
    if (diffs.length && realTerrain && maxRelative > stated) failures.push(`${sc.id}: ${diffs.join('; ')}; the summary numbers differ by up to ${maxRelative} (relative) against a stated cross-engine tolerance of ${stated}`);
    perScenario.push({ id: sc.id, tier: sc.tier, marks: sc.marks, identical: diffs.length === 0, differingMarks, ...detail, largestRelativeByNumber: rels });
    const line = `${sc.id}: ${diffs.length ? `${diffs.join(' | ')} | by how much: ${JSON.stringify(detail)}` : `identical at all ${sc.marks.length} marks (arrival raster difference ${detail['arrivalMaxDifferenceS']} s)`}`;
    notes.push(line);
    console.log(`[validity-engines] ${line}`);
  }
  const same = identicalScenarios === index.scenarios.length;
  const summary = same
    ? `The ${index.scenarios.length} golden scenarios gave the same snapshot hash at all ${marksCompared} marks in Node (${process.version}) and in a Web Worker of ${browser}.`
    : `${identicalScenarios} of the ${index.scenarios.length} golden scenarios gave the same snapshot hash at every mark in Node (${process.version}) and in a Web Worker of ${browser}; the others differed at ${perScenario.filter((p) => !p['identical']).map((p) => `${p['id']} (mark${(p['differingMarks'] as number[]).length === 1 ? '' : 's'} ${(p['differingMarks'] as number[]).join(', ')} s)`).join(' and ')}. ${
        worstRelative === 0 ? 'The burnt area, the head rate and the arrival-time percentiles were still equal' : `The burnt area, the head rate and the arrival-time percentiles differed by up to ${worstRelative} in relative terms`
      }.`;
  const result = {
    same,
    scenarios: index.scenarios.length,
    scenariosIdentical: identicalScenarios,
    marks: marksCompared,
    maxRelative: worstRelative,
    suggestedTolerance: roundUp1(worstRelative),
    browser,
    node: process.version,
    ranAt: new Date().toISOString(),
    summary,
    perScenario,
  };
  if (process.env['FIRESIM_WRITE_CROSS_ENGINE']) {
    mkdirSync(resolve(root, 'src/sim/validation/results'), { recursive: true });
    writeFileSync(resolve(root, 'src/sim/validation/results/cross-engine.json'), `${JSON.stringify(result, null, 2)}\n`);
  }

  // Assert
  expect(failures, `Node and the browser worker disagree beyond what is stated (a finding: see passMarks.json crossEngine):\n${failures.join('\n')}`).toEqual([]);
});

/**
 * What:  the validation card on the running app: it opens in "How sure are we?" with the figures of card.json.
 * Why:   the card lives in a chunk that loads on demand; if that failed, no other test would see the empty section.
 * ELI18: We open the page in a real browser. The card must be there with its numbers.
 */
test('the validation card shows the figures of card.json when "How sure are we?" is opened on a run', async ({ page }) => {
  // Arrange
  test.setTimeout(300_000);
  const data = JSON.parse(readFileSync(resolve(root, 'src/sim/validation/card.json'), 'utf8')) as { properties: { hold: number; total: number } | null; claims: { checked: number; partly: number } };
  await openWithHandle(page);
  // Act
  await page.getByTestId('tab-stats').click();
  await page.getByTestId('stats-model-card').click();
  await expect(page.getByTestId('model-card')).toBeVisible();
  const sure = page.getByTestId('model-section-sure');
  if ((await sure.getAttribute('aria-expanded')) !== 'true') await sure.click();
  const text = (await page.getByTestId('model-section-sure-body').innerText()).replace(/[\u00a0\u2009\u202f]/g, ' ').replace(/\s+/g, ' ');
  // Assert
  expect(text).toContain('Checked for each release');
  expect(text).toContain(`${data.claims.checked} checked, ${data.claims.partly} partly`);
  expect(text).toContain(data.properties ? `${data.properties.hold} of ${data.properties.total} hold` : 'Not recorded yet for this release');
  expect(text).toContain('How far a finer grid changes the answer');
  expect(text).not.toMatch(/\b(undefined|NaN|Infinity)\b|\[object/);
});
