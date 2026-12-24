// vitest setup file: replaces InsightEngine by a subclass that records every call (see record.ts).
import { expect, vi } from 'vitest';
import { basename } from 'node:path';
import { ask, collect, openRecording, write } from './record';

openRecording(basename(expect.getState().testPath ?? 'unknown', '.test.ts'));

vi.mock('../../../src/explain/engine', async (importOriginal) => {
  const real = await importOriginal<typeof import('../../../src/explain/engine')>();
  type Args = ConstructorParameters<typeof real.InsightEngine>;
  let engines = 0;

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
    private readonly checkpoints: unknown[] = [];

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
      this.checkpoints.push(c);
      this.rec('checkpoint', { n: this.checkpoints.length - 1 });
      return c;
    }

    override restore(c: Parameters<InstanceType<typeof real.InsightEngine>['restore']>[0]): void {
      super.restore(c);
      const n = this.checkpoints.indexOf(c);
      if (n >= 0) this.rec('restore', { held: this.held(), n });
    }
  }

  return { ...real, InsightEngine: Recorded };
});
