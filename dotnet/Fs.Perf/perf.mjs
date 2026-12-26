#!/usr/bin/env node
// Speed and memory of Fs.Solver against the TypeScript in Node on recorded runs. Linux only (memory from /proc).
//   dotnet build dotnet/Fs.Perf -c Release
//   node dotnet/Fs.Perf/perf.mjs --fix FIXTURES --rec EXTRA_RECORDINGS --out results.jsonl [--pairs 5] [--only name,name]
// Each pair runs Node, C# on 1 thread and C# on 4 threads, one after the other in turning order, so that a change of
// the load of the machine touches all three. A ratio is C# / Node of the same pair.
import { spawnSync } from 'node:child_process';
import { appendFileSync, existsSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here, '..', '..');
const opt = (name, fallback) => {
  const i = process.argv.indexOf(`--${name}`);
  return i >= 0 ? process.argv[i + 1] : fallback;
};
const fix = opt('fix', process.env.FIX);
const rec = opt('rec', process.env.FS_SIM_REC);
const out = opt('out', join(here, '.build', 'results.jsonl'));
const pairs = Number(opt('pairs', '5'));
const only = opt('only', '');
const PIECES = [
  { name: 'katoomba3-fast', dir: join(fix, 'p-katoomba3-fast'), to: 900 },
  { name: 'katoomba3-standard', dir: join(fix, 'p-katoomba3-standard'), to: 900 },
  { name: 'katoomba3-high', dir: join(rec ?? '', 'p-katoomba3-high-900'), to: 900 },
  { name: 'katoomba6-fast', dir: join(fix, 'p-katoomba6-fast-4h'), to: 1800 },
].filter((p) => (!only || only.split(',').includes(p.name)) && existsSync(join(p.dir, 'init.bin')));

const { build } = await import('vite');
await build({
  configFile: false,
  logLevel: 'error',
  root,
  build: { ssr: true, outDir: join(here, '.build'), emptyOutDir: false, minify: false, rollupOptions: { input: join(here, 'bench.ts'), output: { entryFileNames: 'bench.mjs' } } },
});

const dll = join(here, 'bin', 'Release', 'net11.0', 'Fs.Perf.dll');
const load = () => Number(readFileSync('/proc/loadavg', 'utf8').split(' ')[0]);
const run = (cmd, args) => {
  const r = spawnSync(cmd, args, { encoding: 'utf8', stdio: ['ignore', 'pipe', 'inherit'], maxBuffer: 1 << 26 });
  if (r.status !== 0) throw new Error(`${cmd} ${args.join(' ')} exited with ${r.status}`);
  return JSON.parse(r.stdout.trim().split('\n').at(-1));
};
const VARIANTS = {
  node: (p) => run(process.execPath, [join(here, '.build', 'bench.mjs'), p.dir, String(p.to)]),
  cs1: (p) => run('dotnet', [dll, p.dir, String(p.to), '1']),
  cs4: (p) => run('dotnet', [dll, p.dir, String(p.to), '4']),
};

writeFileSync(out, '');
const rows = [];
for (let pair = 0; pair < pairs; pair++) {
  for (const piece of PIECES) {
    const names = Object.keys(VARIANTS);
    for (let k = 0; k < names.length; k++) {
      const variant = names[(k + pair) % names.length];
      const before = load();
      const result = VARIANTS[variant](piece);
      const row = { pair, piece: piece.name, to: piece.to, variant, load: before, ...result };
      rows.push(row);
      appendFileSync(out, `${JSON.stringify(row)}\n`);
    }
  }
}

const median = (a) => {
  const s = [...a].sort((x, y) => x - y);
  return s.length % 2 ? s[(s.length - 1) / 2] : (s[s.length / 2 - 1] + s[s.length / 2]) / 2;
};
const f = (x, d = 0) => x.toFixed(d);
const perMin = (row, pass) => (row.passes[pass].runMs / row.passes[pass].simS) * 60;
const of = (piece, variant) => rows.filter((r) => r.piece === piece && r.variant === variant).sort((a, b) => a.pair - b.pair);
const loads = rows.map((r) => r.load);
console.log(`load average (1 min) before each piece: median ${f(median(loads), 1)}, ${f(Math.min(...loads), 1)} to ${f(Math.max(...loads), 1)}; ${pairs} pairs`);
for (const pass of [0, 1]) {
  console.log(`\n${pass === 0 ? 'FIRST run of a process' : 'SECOND run of the same process'}: ms per simulated minute (median), C# / Node ratio of the pair (median, min to max)`);
  for (const p of PIECES) {
    const n = of(p.name, 'node');
    const line = [`${p.name} ${p.to} s | node ${f(median(n.map((r) => perMin(r, pass))))}`];
    for (const v of ['cs1', 'cs4']) {
      const c = of(p.name, v);
      const ratios = c.map((r, i) => perMin(r, pass) / perMin(n[i], pass));
      line.push(`${v} ${f(median(c.map((r) => perMin(r, pass))))} = ${f(median(ratios), 2)}x (${f(Math.min(...ratios), 2)} to ${f(Math.max(...ratios), 2)})`);
    }
    line.push(`start ms node/cs1/cs4 ${['node', 'cs1', 'cs4'].map((v) => f(median(of(p.name, v).map((r) => r.passes[pass].startMs)))).join('/')}`);
    console.log(line.join(' | '));
  }
}
console.log('\nMEMORY after the first run, MB (median): resident / peak / heap with arrays');
for (const p of PIECES)
  console.log(`${p.name} | ${['node', 'cs1', 'cs4'].map((v) => `${v} ${['rssMb', 'peakMb', 'heapMb'].map((k) => f(median(of(p.name, v).map((r) => r.memory[k])))).join('/')}`).join(' | ')}`);
console.log('\nSTEP PARTS of the second run, ms per simulated minute (median): node cs1 cs4');
for (const p of PIECES) {
  const keys = Object.keys(of(p.name, 'node')[0].passes[1].modules);
  const value = (v, k) => median(of(p.name, v).map((r) => ((r.passes[1].modules[k] ?? 0) / r.passes[1].simS) * 60));
  const rest = (v) => median(of(p.name, v).map((r) => ((r.passes[1].runMs - Object.values(r.passes[1].modules).reduce((a, b) => a + b, 0)) / r.passes[1].simS) * 60));
  console.log(`${p.name} | ${keys.map((k) => `${k} ${f(value('node', k), 1)} ${f(value('cs1', k), 1)} ${f(value('cs4', k), 1)}`).join(' ; ')} ; outside steps ${f(rest('node'), 1)} ${f(rest('cs1'), 1)} ${f(rest('cs4'), 1)}`);
}
