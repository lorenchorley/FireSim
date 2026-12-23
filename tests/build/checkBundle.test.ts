/**
 * scripts/check-bundle.mjs, run as `npm run check:bundle` runs it, on small folders laid out as a build is. It must find the entry
 * script on every system (Windows writes its paths with backslashes), and it must never pass on something that it did not measure.
 */
import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { afterEach, describe, expect, it } from 'vitest';

const SCRIPT = fileURLToPath(new URL('../../scripts/check-bundle.mjs', import.meta.url));
/** The smallest folder that passes: the page, the entry script, another script with the TIFF stub's message, a stylesheet, one file of a demo site. */
const GOOD: Record<string, string> = {
  'index.html': '<!doctype html><title>FireSim</title>',
  'assets/index-AbC_12-x.js': `console.log(${JSON.stringify('entry '.repeat(400))});`,
  'assets/data-Zz9.js': 'throw new Error("This build has no decoder for this TIFF compression");',
  'assets/index-Q1.css': 'body { margin: 0; }',
  'demo/katoomba/site.json': JSON.stringify({ id: 'katoomba', text: 'x'.repeat(2000) }),
};
const folders: string[] = [];

function check(files: Record<string, string>): { code: number | null; out: string; err: string } {
  const dist = mkdtempSync(join(tmpdir(), 'firesim-bundle-'));
  folders.push(dist);
  for (const [name, text] of Object.entries(files)) {
    mkdirSync(dirname(join(dist, name)), { recursive: true });
    writeFileSync(join(dist, name), text);
  }
  const r = spawnSync(process.execPath, [SCRIPT, '--dist', dist], { encoding: 'utf8' });
  return { code: r.status, out: r.stdout, err: r.stderr };
}

afterEach(() => {
  for (const d of folders.splice(0)) rmSync(d, { recursive: true, force: true });
});

describe('scripts/check-bundle.mjs', () => {
  /**
   * What:  the line of the entry script, for a build that has one.
   * Why:   on Windows the script was looked for with forward slashes only, and its size was printed as NaN.
   * ELI18: The check finds the first script of the app and prints its size.
   */
  it('check-bundle prints the size of the entry script when the build has one', () => {
    // Arrange
    const files = GOOD;
    // Act
    const r = check(files);
    // Assert
    expect(r.out).toMatch(/^ok {3}entry gzip kB +\d+\.\d {2}\(budget \d+\)$/m);
  });

  /**
   * What:  the exit code for a build that is inside every budget.
   * Why:   a check that fails on a good build is soon ignored.
   * ELI18: The build is good. The check says so.
   */
  it('check-bundle exits with 0 when every part is there and inside its budget', () => {
    // Arrange
    const files = GOOD;
    // Act
    const r = check(files);
    // Assert
    expect({ code: r.code, err: r.err }).toEqual({ code: 0, err: '' });
  });

  /**
   * What:  the exit code and the reason, for a build from which one measured part is missing.
   * Why:   a size that was not measured (NaN, or 0 for no file) would be printed as a pass, and the budget would guard nothing.
   * ELI18: One file is missing. The check cannot measure it. The check fails and says which one.
   */
  it.each([
    ['the entry script', 'assets/index-AbC_12-x.js', 'entry gzip kB'],
    ['the stylesheet', 'assets/index-Q1.css', 'css kB'],
    ['the demo data', 'demo/katoomba/site.json', 'demo data MB'],
  ])('check-bundle exits with 1 and names the part when %s is not in the build', (_what, file, part) => {
    // Arrange
    const files = Object.fromEntries(Object.entries(GOOD).filter(([name]) => name !== file));
    // Act
    const r = check(files);
    // Assert
    expect({ code: r.code, said: r.err.includes(`FAIL ${part} was not measured`), nan: /NaN/.test(r.out + r.err) }).toEqual({ code: 1, said: true, nan: false });
  });
});
