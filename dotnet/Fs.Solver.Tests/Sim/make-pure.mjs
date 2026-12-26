// The golden of PureTests: the functions of windDirection.ts, sliceRecording.ts and engineInfo.ts that no recording
// reaches, on generated inputs, in Node 22. From the repository root:
//   node dotnet/Fs.Solver.Tests/Sim/make-pure.mjs dotnet/Fs.Solver.Tests/Sim/goldens/pure.bin.gz
import { writeFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { gzipSync } from 'node:zlib';
import { createServer } from 'vite';

const out = resolve(process.argv[2]);
const server = await createServer({ root: process.cwd(), configFile: false, logLevel: 'error', appType: 'custom', server: { middlewareMode: true, hmr: false } });
const load = (p) => server.ssrLoadModule(p);
const { encodeValue } = await load('/src/sim/remote/codec.ts');
const W = await load('/src/scenario/windDirection.ts');
const S = await load('/src/core/sliceRecording.ts');
const E = await load('/src/sim/engineInfo.ts');
const { weatherAt } = await load('/src/scenario/weather.ts');

let seed = 0x1f83d9ab;
const rnd = () => {
  seed = (seed + 0x6d2b79f5) >>> 0;
  let t = seed;
  t = Math.imul(t ^ (t >>> 15), t | 1);
  t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
  return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
};
const U = (lo, hi) => lo + (hi - lo) * rnd();
const int = (lo, hi) => lo + Math.floor(rnd() * (hi - lo + 1));
const pick = (a) => a[Math.floor(rnd() * a.length)];
const start = Date.UTC(2025, 11, 20, 2);
const HOUR = 3.6e6;

// --- wind direction ----------------------------------------------------------------------------------------------
const series = (i) => {
  const hours = [];
  let dir = U(0, 360);
  const n = i === 0 ? 1 : int(3, 9);
  for (let h = -1; h < n - 1; h++) {
    dir = (dir + U(-60, 60) + 360) % 360;
    const hour = { time: start + h * HOUR, temperature: U(10, 45), relativeHumidity: U(5, 90), windSpeed10: U(0, 20), windDir10: dir, cloudCover: U(0, 100), precipitation: 0 };
    if (i % 3 === 1) hour.windProfile = [{ heightAGL: 80, speed: U(0, 25), dir: (dir + U(-20, 20) + 360) % 360 }, { heightAGL: 180, speed: U(0, 30), dir: (dir + U(-40, 40) + 360) % 360 }];
    if (i % 4 === 2) hour.pressureLevels = [{ hPa: 850, height: 1500, temperature: U(5, 30), relativeHumidity: U(5, 90), windSpeed: U(0, 30), windDir: (dir + U(-40, 40) + 360) % 360 }];
    hours.push(hour);
  }
  return { kind: 'manual', source: 'generated', location: { lat: -33.7, lon: 150.3 }, timezone: 'Australia/Sydney', hours };
};
const edit = (k) => ({
  kind: 'windDirection',
  id: `w${int(0, 3)}`,
  dir: rnd() < 0.05 ? NaN : pick([0, 90, 180, 270, U(-90, 450)]),
  time: rnd() < 0.05 ? NaN : pick([0, 600, 900, 1800, 60 * int(0, 240), k * 300]),
  ...(rnd() < 0.3 ? { madeAt: 60 * int(0, 240) } : {}),
});
const wind = [];
for (let i = 0; i < 30; i++) {
  const s = series(i % 12);
  const edits = Array.from({ length: i % 7 === 0 ? 0 : int(1, 4) }, (_, k) => edit(k));
  const changes = [1, 2, 3, 4].map((h) => ({ time: start + h * HOUR * U(0.2, 1), name: `h${h}` })).sort((a, b) => a.time - b.time);
  const now = start + U(-1, 6) * HOUR;
  const times = Array.from({ length: 6 }, () => start + U(-2, 8) * HOUR);
  const speedAt = (t) => weatherAt(s, t).windSpeed10;
  wind.push({
    series: s,
    edits,
    changes,
    now,
    times,
    from: W.windOverrideFrom(edits),
    rerun: edits.map((e) => W.windRerunFrom(e)),
    sorted: W.windDirectionEdits(edits.map((e) => ({ edit: e }))),
    kept: W.forecastSwingsKept(changes, start, edits),
    notice: W.forecastSwingNotice(changes, start, edits, now),
    swings: W.planSwings(s, start, edits),
    user: W.userWindChanges(s, start, edits, speedAt),
    at: times.map((t) => W.windDirectionAt(s, start, edits, t)),
    applied: W.applyWindDirection(s, start, edits),
  });
}
const small = [];
for (let i = 0; i < 150; i++) {
  const seconds = pick([NaN, -1, 0, U(0, 90), U(0, 20000), 60 * int(0, 300)]);
  const duration = pick([30, 60, 90, 3600, U(0, 20000)]);
  const elapsed = pick([-1, 0, 900, U(0, 1200)]);
  const from = U(-360, 720);
  const to = pick([from + 180, U(-360, 720)]);
  const f = pick([0, 0.5, 1, U(0, 1)]);
  const time = 60 * int(0, 100);
  const nowS = pick([time - 0.1, time, time + 899.9, time + 900, U(0, 8000)]);
  small.push({ seconds, duration, elapsed, from, to, f, time, nowS, t: W.windDirectionTime(seconds, duration), fraction: W.turnFraction(elapsed), turned: W.turnDirection(from, to, f), phase: W.windChangePhase({ time }, nowS) });
}

// --- slice recording ----------------------------------------------------------------------------------------------
const packs = [];
for (let i = 0; i < 120; i++) {
  const n = int(0, 40);
  const offset = int(0, 5);
  const amp = pick([0, 1e-6, 1, 30, 1000, 1e30]);
  const src = Float32Array.from({ length: n }, () => (rnd() < 0.05 ? pick([NaN, Infinity, -Infinity, 0, -0]) : U(-amp, amp)));
  const dst = new Int16Array(n + offset);
  const scale = S.packField(src, n, dst, offset);
  const unpacked = new Float32Array(n);
  S.unpackField(dst, offset, n, scale, unpacked);
  const smoke = Float32Array.from({ length: n }, () => (rnd() < 0.1 ? pick([NaN, Infinity, 0, -1, 1e-7, 1e-6, 1e3, 1e4]) : 10 ** U(-8, 4)));
  const q = new Int16Array(n + offset);
  S.packSmoke(smoke, n, q, offset);
  const back = new Float32Array(n);
  S.unpackSmoke(q, offset, n, back);
  packs.push({ n, offset, src, dst, scale, unpacked, smoke, q, back, codes: Float64Array.from(smoke, (x) => S.smokeCode(x)) });
}
const budgets = Array.from({ length: 100 }, () => {
  const history = pick([0, U(0, 1e9), 12 * 1048576 * 8, -1]);
  const points = int(0, 100000);
  const scale = U(0, 1);
  const kind = pick(['prognostic', 'diagnosed']);
  return { history, points, scale, kind, budget: S.sliceRecorderBudgetBytes(history), bytes: S.sliceSampleBytes(points, kind), fields: S.sliceFieldsOf(kind), bound: S.sliceFieldErrorBound(scale) };
});

// --- engine info --------------------------------------------------------------------------------------------------
const tune = [];
for (let i = 0; i < 150; i++) {
  const n = pick([0, 5, 10, 11, 30]);
  const base = 10 ** U(-1, 3.5);
  const times = Array.from({ length: n }, () => base * U(0.5, 2));
  const duration = pick([0, 600, 3600, 4 * 3600, 12 * 3600, U(0, 100000)]);
  const d = E.autoTuneDecision(times, duration);
  const s = pick([NaN, -1, 0, 0.4, U(0, 1), U(1, 59.6), U(60, 3599.6), U(3600, 1e6), 59.5, 3599.5]);
  const cause = pick(['auto-default', 'auto-pending', 'auto-tune', 'requested', 'changed']);
  const tier = pick(['fast', 'standard', 'high']);
  const autoTune = rnd() < 0.8 ? { stepMs: d.stepMs, predictedS: d.predictedS, budgetS: d.budgetS, chosen: d.chosen, steps: 30, warmupSteps: 10, warmupMeanMs: d.warmupMeanMs } : null;
  const changedAt = rnd() < 0.5 ? null : 60 * int(0, 1000);
  tune.push({
    times: Float64Array.from(times), duration, decision: d, text: E.autoTuneEventText(d), s, wall: E.formatWallDuration(s), sim: E.formatSimTime(s),
    cause, tier, autoTune, changedAt, reason: E.tierReasonText({ tier, cause, autoTune, changedAt, durationS: duration }),
  });
}
const stamps = Array.from({ length: 40 }, (_, i) => {
  let t = start;
  const hours = Array.from({ length: i % 8 }, () => ({ time: (t += pick([HOUR, HOUR, 600000, 3 * HOUR, 0])) }));
  return { times: Float64Array.from(hours, (h) => h.time), median: E.medianStampS({ hours }) };
});
const names = [];
for (const family of ['vesta2', 'grass', 'heath', 'pine', 'none']) for (const heath of ['refit2024', 'v1']) names.push({ family, heath, name: E.spreadModelName(family, heath) });

const uses = Array.from({ length: 80 }, (_, i) => {
  const n = int(0, 60);
  const type = Uint8Array.from({ length: n }, () => (i % 3 === 0 ? int(0, 3) : int(0, 14)));
  const cls = i % 4 === 0 ? null : Uint8Array.from({ length: n }, (_, k) => (rnd() < 0.5 ? type[k] : int(0, 40)));
  const heath = pick(['refit2024', 'v1']);
  return { type, cls, heath, use: E.spreadModelUse(cls ? { type, fuelClass: cls } : { type }, heath) };
});
const PARTS = ['scenario', 'fire', 'explain', 'moisture', 'fuel', 'atmosphere', 'embers', 'checkpoints', 'rasters'];
const memory = Array.from({ length: 30 }, () => {
  const parts = {};
  for (const p of PARTS) if (rnd() < 0.8) parts[p] = int(0, 100000000);
  const report = { tier: pick(['fast', 'standard']), parts, totalBytes: int(0, 500000000), checkpoints: int(0, 9), checkpointBytes: int(0, 100000000) };
  const at = int(0, 100000);
  return { report, at, info: E.engineMemory(report, at) };
});

await server.close();
writeFileSync(out, gzipSync(encodeValue({ start, wind, small, packs, budgets, tune, stamps, names, uses, memory }), { level: 9 }));
