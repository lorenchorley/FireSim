/**
 * Golden scenarios (plan 15d idea 3; contract 0.10.0, 4.3 item 2): each scenario of specs.ts is run and compared with its stored summary
 * (burnt area at set times, head rate of spread, arrival-time and ember landing percentiles, the snapshot hash). A file names the engine that
 * recorded it (Node major version, V8, platform, processor). On that engine the hash and every number are identical (tolerance 0, passMarks.json
 * `golden`); on another engine the numbers are compared within the file's cross-engine tolerance and the hash is not compared. A failure here is
 * a change in results (decision D23): read the diff that `npm run golden:update` prints, and the commit that rewrites a golden file says why.
 * The Standard-tier scenario runs under SLOW=1.
 *
 * NOT RECORDED YET on the 0.10.0 tree: until the first `npm run golden:update` there is no file, and the comparisons with a file are skipped. They
 * cannot stay so: the test "every scenario has a stored file" fails once package.json says 0.10.0 or as soon as one file exists.
 */
import { spawnSync } from 'node:child_process';
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import { version } from '../../../../package.json';
import { LocalSimController } from '../../client';
import { SLOW, log } from '../harness';
import marksFile from '../passMarks.json';
import { GOLDEN_SPECS, type GoldenSpec } from './specs';
import { pageHasher } from './engines';
import { GOLDEN_HASH_SKIP, differences, engineKey, runGolden, sameEngine, type GoldenRecord } from './run';

const dir = dirname(fileURLToPath(import.meta.url));
const root = resolve(dir, '../../../..');
const load = (id: string): GoldenRecord => JSON.parse(readFileSync(resolve(dir, `${id}.json`), 'utf8')) as GoldenRecord;
const files = readdirSync(dir).filter((f) => f.endsWith('.json')).map((f) => f.replace(/\.json$/, '')).sort();
const stored = GOLDEN_SPECS.filter((s) => existsSync(resolve(dir, `${s.id}.json`)));
/** Before the first recording: no file at all, and the release that needs them is not out. */
const PENDING = files.length === 0 && /^0\.[0-9]\./.test(version);

/** One direct run of each scenario in this process, shared by the tests that need it. */
const runs = new Map<string, Promise<GoldenRecord>>();
const fresh = (spec: GoldenSpec): Promise<GoldenRecord> => {
  let r = runs.get(spec.id);
  if (!r) runs.set(spec.id, (r = runGolden(spec)));
  return r;
};
const flat = (): Promise<GoldenRecord> => fresh(GOLDEN_SPECS.find((s) => s.id === 'flat-uniform')!);

describe('golden scenarios: the stored files and the recipes agree', () => {
  /**
   * What:  the stored files are the scenarios of specs.ts, one for one.
   * Why:   a scenario without a file is never compared, and a release could go out without its reference.
   * ELI18: Each test fire must have its saved result.
   */
  it.skipIf(PENDING)('every scenario has a stored file when the results have been recorded, and must have one from version 0.10.0 on', () => {
    // Arrange
    const ids = GOLDEN_SPECS.map((s) => s.id).sort();
    // Act
    const found = files;
    // Assert
    expect(found, 'run npm run golden:update to record the missing ones').toEqual(ids);
  });

  for (const spec of stored) {
    /**
     * What:  the header of a stored file: its marks, tier, engine and tolerances, one hash for each mark, and a fire that burnt something.
     * Why:   a file with a wrong header is compared with the wrong thing, and an empty fire always matches.
     * ELI18: The saved result must say what it is and which program made it.
     */
    it(`${spec.id}: the stored file describes the scenario when it is read back`, () => {
      // Arrange
      const golden = marksFile.marks.golden;
      // Act
      const g = load(spec.id);
      // Assert
      expect({ id: g.id, tier: g.tier, marks: g.marks, until: g.until }).toEqual({ id: spec.id, tier: spec.tier, marks: spec.marks, until: spec.until });
      expect([g.hashes.length, g.burntAreaHa.length, g.headRosKmh.length]).toEqual([g.marks.length, g.marks.length, g.marks.length]);
      expect(g.hash).toBe(g.hashes[g.hashes.length - 1]);
      expect(g.recordedWith.key).toBe(engineKey(g.recordedWith));
      expect(g.tolerance.sameEngine).toBe(golden.toleranceSameEngine);
      expect(g.tolerance.crossEngine).toBeLessThanOrEqual(golden.toleranceCrossEngine);
      expect(g.burntAreaHa[g.burntAreaHa.length - 1]!).toBeGreaterThan(0);
    });
  }
});

describe('golden scenarios: the comparison notices a change (the test of the test)', () => {
  const otherNode = (r: GoldenRecord): GoldenRecord => ({ ...r, recordedWith: { ...r.recordedWith, node: 'v18.0.0' } });

  /**
   * What:  a second run of the same scenario in the same process against the first.
   * Why:   without it a difference could be the run's own noise, and not a change.
   * ELI18: The same fire, two times. The results must be the same.
   */
  it('differences finds nothing when the same scenario runs twice', async () => {
    // Arrange
    const first = await flat();
    // Act
    const second = await runGolden(GOLDEN_SPECS.find((s) => s.id === first.id)!);
    // Assert
    expect(differences(first, second)).toEqual([]);
  }, 120000);

  const changes: { name: string; says: RegExp; change: (r: GoldenRecord) => GoldenRecord }[] = [
    { name: 'a summary number moves by a millionth', says: /burntAreaHa@1800s/, change: (r) => ({ ...r, burntAreaHa: r.burntAreaHa.map((a, i) => (i === 1 ? a * (1 + 1e-6) : a)) }) },
    { name: 'one hash differs', says: /snapshot hash at 600 s/, change: (r) => ({ ...r, hashes: r.hashes.map((h, i) => (i === 0 ? h + 1 : h)) }) },
    { name: 'an ember percentile is missing', says: /emberLanding\.p99/, change: (r) => ({ ...r, emberLanding: { ...r.emberLanding, p99: null } }) },
  ];
  for (const c of changes) {
    /**
     * What:  one changed value in a record from the same engine is reported by name.
     * Why:   the comparison could pass whatever the fire does.
     * ELI18: We change one saved number. The check must see it.
     */
    it(`differences names the number when ${c.name} on the same engine`, async () => {
      // Arrange
      const r = await flat();
      // Act
      const out = differences(r, c.change(r));
      // Assert
      expect(out.join(' ')).toMatch(c.says);
    }, 120000);
  }

  /**
   * What:  a record that names another Node version, with other hashes and numbers inside the cross-engine tolerance.
   * Why:   every computer but one would fail on the last digit of a rounding.
   * ELI18: Another program can round a little differently. That is not a change of the fire.
   */
  it('differences ignores the hashes when the file was recorded by another engine', async () => {
    // Arrange
    const r = await flat();
    const other = otherNode({ ...r, hashes: r.hashes.map((h) => h + 1), burntAreaHa: r.burntAreaHa.map((a) => a * (1 + r.tolerance.crossEngine / 2)) });
    // Act
    const out = differences(other, r);
    // Assert
    expect(out).toEqual([]);
  }, 120000);

  /**
   * What:  a record that names another Node version, with a burnt area outside the cross-engine tolerance.
   * Why:   on every computer but one a real change of results would pass.
   * ELI18: Another program can round a little differently. A larger difference is a change.
   */
  it('differences reports a number outside the cross-engine tolerance when the file was recorded by another engine', async () => {
    // Arrange
    const r = await flat();
    const other = otherNode({ ...r, burntAreaHa: r.burntAreaHa.map((a) => a * (1 + 3 * r.tolerance.crossEngine)) });
    // Act
    const out = differences(other, r);
    // Assert
    expect(out.join(' ')).toMatch(/burntAreaHa@600s/);
  }, 120000);

  const engines: { name: string; e: Partial<GoldenRecord['recordedWith']>; same: boolean }[] = [
    { name: 'only the minor Node version and the V8 build differ', e: { node: 'v24.99.0', v8: '13.6.999.1-node.1' }, same: true },
    { name: 'the Node major version differs', e: { node: 'v22.22.0' }, same: false },
    { name: 'the V8 version differs', e: { v8: '12.4.254.21-node.33' }, same: false },
    { name: 'the platform differs', e: { platform: 'win32' }, same: false },
    { name: 'the processor differs', e: { arch: 'arm64' }, same: false },
  ];
  for (const c of engines) {
    /**
     * What:  which part of the engine's name decides whether hashes are compared.
     * Why:   hashes compared across engines fail for nothing, and hashes never compared protect nothing.
     * ELI18: We compare the exact mark only when the same program made both.
     */
    it(`sameEngine says ${c.same ? 'yes' : 'no'} when ${c.name}`, async () => {
      // Arrange
      const linux24 = { key: '', node: 'v24.1.0', v8: '13.6.233.17-node.44', platform: 'linux', arch: 'x64' };
      const r = await flat();
      // Act
      const same = sameEngine({ ...r, recordedWith: linux24 }, { ...r, recordedWith: { ...linux24, ...c.e } });
      // Assert
      expect(same).toBe(c.same);
    }, 120000);
  }
});

describe('golden scenarios: a run gives the stored summary and snapshot hash', () => {
  for (const spec of GOLDEN_SPECS) {
    /**
     * What:  the scenario, run now, against its stored summary and, on the engine that recorded it, its snapshot hashes.
     * Why:   a change in results would be discovered by a person, after the release.
     * ELI18: We run the same fire again. It must give the saved result.
     */
    it.skipIf(!stored.includes(spec) || (spec.slow && !SLOW))(`${spec.id}: the run is the stored one when nothing has changed the results (${spec.title})`, async () => {
      // Arrange
      const file = load(spec.id);
      // Act
      const now = await fresh(spec);
      const diff = differences(file, now);
      log(`golden ${spec.id}: ${sameEngine(file, now) ? 'the engine of the file' : 'another engine than the file'} (file: ${file.recordedWith.key}; now: ${now.recordedWith.key}); burnt ${now.burntAreaHa.map((a) => a.toFixed(1)).join(' / ')} ha at ${now.marks.join(' / ')} s; hash ${now.hash}; ${diff.length ? `${diff.length} differences` : 'no difference'}`);
      // Assert
      expect(diff, `${spec.id}: a change in results (decision D23). Run npm run golden:update, read the diff, and say in the commit why it changed:\n${diff.join('\n')}`).toEqual([]);
    }, 900000);
  }
});

// The control of the cross-engine check (e2e/validity-engines.spec.ts): the browser runs the engine through the worker's message loop (SimHost), run to each
// mark in turn, not through one direct `advance`. Here the same loop runs in Node (LocalSimController, the in-thread host) and must give the hashes of the
// direct run in this same process. Then a difference in the browser is the engine's (the JavaScript engine or the worker), not the host's chunking.
describe("golden scenarios: the worker's message loop gives the hashes of a direct run in Node (the control of the cross-engine check)", () => {
  const hasher = pageHasher();
  for (const spec of GOLDEN_SPECS) {
    /**
     * What:  the snapshot hashes of a run driven mark by mark through the host, against one direct run.
     * Why:   the cross-engine check could blame the browser for what the message loop does.
     * ELI18: We run the fire in one go and in parts. The results must be the same.
     */
    it.skipIf(spec.slow && !SLOW)(`${spec.id}: the hashes are those of a direct run when the host runs to each mark in turn`, async () => {
      // Arrange
      const direct = await fresh(spec);
      const scenario = await spec.build();
      const c = new LocalSimController();
      const seen = new Map<number, number>();
      c.on('snapshot', (s) => {
        if (spec.marks.includes(s.time) && !seen.has(s.time)) seen.set(s.time, hasher.hash(s, GOLDEN_HASH_SKIP));
      });
      // Act
      await c.init(scenario);
      for (const m of spec.marks) {
        await new Promise<void>((done) => {
          const off = c.on('snapshot', (s) => {
            if (s.time >= m - 1e-6) {
              off();
              done();
            }
          });
          c.run(m);
        });
      }
      c.dispose();
      const got = spec.marks.map((m) => seen.get(m));
      log(`golden ${spec.id} through the host: ${got.every((h, i) => h === direct.hashes[i]) ? 'the hashes of the direct run' : `DIFFERENT: ${got.join(' ')} against ${direct.hashes.join(' ')}`}`);
      // Assert
      expect(got).toEqual(direct.hashes);
    }, 900000);
  }
});

describe('npm run golden:update', () => {
  /**
   * What:  the script stops with an error, before it runs anything, when the variable CI is set.
   * Why:   a build could rewrite its own reference, and the check would pass for ever.
   * ELI18: The automatic build must not change the saved results.
   */
  it('golden:update refuses to run when CI is set', () => {
    // Arrange
    const env = { ...process.env, CI: 'true' };
    // Act
    const r = spawnSync(process.execPath, [resolve(root, 'scripts/golden-update.mjs'), '--dry'], { cwd: root, env, encoding: 'utf8' });
    // Assert
    expect({ status: r.status, says: /refuses to run in CI mode/.test(r.stderr) }).toEqual({ status: 2, says: true });
  }, 60000);
});
