// vitest setup file: replaces InsightEngine by a subclass that records every call (see record.ts).
import { expect, vi } from 'vitest';
import { basename } from 'node:path';
import { INSIGHT_KINDS, INSIGHT_RULES } from '../../../src/explain/registry';
import { ask, collect, openRecording, recording, write } from './record';

openRecording(basename(expect.getState().testPath ?? 'unknown', '.test.ts'));

// Every card a rule writes is also written again with its values moved, to reach the number formats.
let state = 0x1234567;
const rnd = (): number => {
  state = (state + 0x6d2b79f5) | 0;
  let t = Math.imul(state ^ (state >>> 15), 1 | state);
  t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
  return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
};
const move = (v: number): number => {
  const how = Math.floor(rnd() * 10);
  return how === 0 ? v : how === 1 ? 0 : how === 2 ? -v : how === 3 ? v * 1000 : how === 4 ? Math.round(v * 2) / 2 + 0.05 : how === 5 ? v + rnd() - 0.5 : how === 6 ? NaN : v * rnd() * 4;
};
for (const kind of INSIGHT_KINDS) {
  const rule = INSIGHT_RULES[kind] as { render: (c: any) => unknown };
  const real = rule.render;
  let left = 300;
  rule.render = (c: any) => {
    const out = real(c);
    if (recording() && left > 0) {
      write({ op: 'render', kind, candidate: c, out });
      for (let i = 0; i < 12 && left > 0; i++, left--) {
        const d = structuredClone(c) as { values: Record<string, number | string> };
        for (const [k, v] of Object.entries(d.values)) if (typeof v === 'number' && rnd() < 0.6) d.values[k] = move(v);
        const keys = Object.keys(d.values);
        if (keys.length && rnd() < 0.1) delete d.values[keys[Math.floor(rnd() * keys.length)]!];
        try {
          write({ op: 'render', kind, candidate: d, out: real(d) });
        } catch {
          // A template that refuses the moved values has nothing to compare.
        }
      }
    }
    return out;
  };
}

vi.mock('../../../src/explain/engine', async (importOriginal) => {
  const real = await importOriginal<typeof import('../../../src/explain/engine')>();
  type Args = ConstructorParameters<typeof real.InsightEngine>;
  let engines = 0;
  // Shared: a test restores one engine's checkpoint into another.
  const checkpoints: unknown[] = [];

  const wrapFeatures = (features: Args[3]): void => {
    if (!(features.crest as { recorded?: true }).recorded) features.crest = ask('crest', features.crest, (a) => [a[0] as number, a[1] as number]);
  };
  const wrapView = (s: { factorsAt: any; evaluateCell: any; features: Args[3] }): void => {
    wrapFeatures(s.features);
    if (!s.factorsAt.recorded) s.factorsAt = ask('factorsAt', s.factorsAt.bind(s), (a) => [a[0] as number]);
    if (!s.evaluateCell.recorded) s.evaluateCell = ask('evaluateCell', s.evaluateCell.bind(s), (a) => [a[0] as number]);
  };

  class Recorded extends real.InsightEngine {
    private readonly id: number;

    constructor(...args: Args) {
      const opts = { ...(args[4] ?? {}) };
      // Test rules and a test rate of spread are code of the test: those engines are not replayed.
      const skip = opts.rules !== undefined || opts.dmzRos !== undefined;
      wrapFeatures(args[3]);
      if (opts.fuelSummary) opts.fuelSummary = ask('fuelSummary', opts.fuelSummary, (a) => [a[1] as number]);
      if (opts.moistureBreakdown) opts.moistureBreakdown = ask('moistureBreakdown', opts.moistureBreakdown, (a) => [a[0] as number]);
      const built = collect(() => ({ args: [args[0], args[1], args[2], args[3], opts] as Args }));
      super(...built.out.args);
      this.id = skip ? -1 : engines++;
      this.rec('new', {
        terrain: args[0],
        derived: args[1],
        fuel: args[2],
        features: args[3],
        startTime: opts.startTime,
        fbiFuelType: opts.fbiFuelType,
        fbiOff: opts.afdrsFbi === null,
        customFbi: typeof opts.afdrsFbi === 'function',
        hasFuelSummary: opts.fuelSummary !== undefined,
        hasBreakdown: opts.moistureBreakdown !== undefined,
      });
    }

    private rec(op: string, data: Record<string, unknown>): void {
      if (this.id >= 0) write({ op, eng: this.id, ...data });
    }

    /** What the engine holds may have been edited by the test since the last call. */
    private held(): Record<string, unknown> {
      return { terrain: this.terrain, derived: this.derived, fuel: this.fuel, features: this.features };
    }

    override update(s: Parameters<InstanceType<typeof real.InsightEngine>['update']>[0]) {
      wrapView(s);
      const before = { held: this.held(), view: s };
      const r = collect(() => super.update(s));
      this.rec('update', { ...before, answers: r.answers, out: r.out, layers: Object.fromEntries(Object.entries(super.layers())) });
      return r.out;
    }

    override explainAt(x: number, y: number, s: Parameters<InstanceType<typeof real.InsightEngine>['update']>[0]) {
      wrapView(s);
      const r = collect(() => super.explainAt(x, y, s));
      this.rec('explainAt', { held: this.held(), view: s, x, y, answers: r.answers, out: r.out });
      return r.out;
    }

    override forecastInsights(...a: Parameters<InstanceType<typeof real.InsightEngine>['forecastInsights']>) {
      wrapFeatures(this.features);
      const r = collect(() => super.forecastInsights(...a));
      this.rec('forecast', { held: this.held(), series: a[0], start: a[1], duration: a[2], lon: a[3], answers: r.answers, out: r.out });
      return r.out;
    }

    override refreshFuel(): void {
      super.refreshFuel();
      this.rec('refreshFuel', { held: this.held() });
    }

    override checkpoint() {
      const c = super.checkpoint();
      // Only a checkpoint the replay can make again gets a number.
      if (this.id >= 0) {
        checkpoints.push(c);
        this.rec('checkpoint', { n: checkpoints.length - 1 });
      }
      return c;
    }

    override restore(c: Parameters<InstanceType<typeof real.InsightEngine>['restore']>[0]): void {
      super.restore(c);
      const n = checkpoints.indexOf(c);
      if (n >= 0) this.rec('restore', { held: this.held(), n });
      else if (this.id >= 0) this.rec('restore', { held: this.held(), n: -1 });
    }
  }

  return { ...real, InsightEngine: Recorded };
});
