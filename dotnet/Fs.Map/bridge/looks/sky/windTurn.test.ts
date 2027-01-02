import { describe, expect, it } from 'vitest';
import { FuelType, type FuelMap, type SimSnapshot, type WeatherSeries } from '../../../../../src/core/types';
import { fingerprint } from '../testRun';
import { dustOf, turnOf, WindBefore } from './windTurn';

const N = 10;
const grid = { nx: N, ny: N, cellSize: 60, x0: 0, y0: 0, origin: { lat: -33.7, lon: 150.3 } };
/** The wind before the change: from the north-west. */
const OLD = { speed: 11, from: 310 };
const uv = (speed: number, from: number): [number, number] => [-speed * Math.sin((from * Math.PI) / 180), -speed * Math.cos((from * Math.PI) / 180)];

/** A run in which the whole wind comes from `from`; `here` gives the wind at one cell when it is another one. */
function run(more: { from?: number; speed?: number; gust?: number; rain?: number; here?: (cell: number) => number; arrival?: number; type?: FuelType; moisture?: number; time?: number } = {}): { snap: SimSnapshot; fuel: FuelMap } {
  const { from = 230, speed = 12, gust = 21.6, rain = 0, here = () => from, arrival = Infinity, type = FuelType.Grassland, moisture = 5, time = 9000 } = more;
  const u = new Int16Array(N * N);
  const v = new Int16Array(N * N);
  for (let c = 0; c < N * N; c++) {
    const [a, b] = uv(speed, here(c));
    u[c] = Math.round(a * 100);
    v[c] = Math.round(b * 100);
  }
  const snap = {
    time, moisture: new Float32Array(N * N).fill(moisture), fire: { grid, arrivalTime: new Float32Array(N * N).fill(arrival) }, fireWind: { grid, u, v, block: 2, time },
    stats: { weather: { windSpeed10: speed, windDir10: from, windGust10: gust, precipitation: rain } },
  } as unknown as SimSnapshot; // prettier-ignore
  const fuel = { grid, type: new Uint8Array(N * N).fill(type), canopyCover: new Float32Array(N * N) } as unknown as FuelMap;
  return { snap, fuel };
}
const most = (r: { snap: SimSnapshot; fuel: FuelMap }): number => dustOf(r.snap, r.fuel, OLD)?.most ?? 0;

describe('dustOf', () => {
  /** What:  a strong wind that has not turned gives no dust at all.
   *  Why:   dust before the change would tell a trainee that the change is there when the simulation does not have it.
   *  ELI18: The wind blows from the same side as before. Then the look shows nothing. */
  it('dustOf gives nothing when the simulated wind has not turned (rule 2)', () => {
    // Arrange
    const r = run({ from: 312 });
    // Act
    const dust = dustOf(r.snap, r.fuel, OLD);
    // Assert
    expect(dust).toBeNull();
  });

  /** What:  a place whose own wind still blows from the old side has no dust, while the wind of the rest has turned.
   *  Why:   the dust would show the change at a place where it has not come in the simulation.
   *  ELI18: Each place has its own wind. A place gets dust only when its own wind has turned. */
  it('dustOf leaves a place clear when the wind of that place has not turned yet (rule 2)', () => {
    // Arrange
    const west = (c: number): boolean => c % N < 5;
    const r = run({ here: (c) => (west(c) ? 230 : 310) });
    // Act
    const dust = dustOf(r.snap, r.fuel, OLD)!;
    // Assert
    const late = [...Array(N * N).keys()].filter((c) => !west(c)).map((c) => dust.data[c * 2]);
    expect(Math.max(...(late as number[]))).toBe(0);
  });

  /** What:  open dry ground gets dust when its wind has turned.
   *  Why:   the look would be on and never show anything.
   *  ELI18: The wind has turned and the ground is dry. Now there is dust. */
  it('dustOf lifts dust when the wind has turned over open dry ground', () => {
    // Arrange
    const r = run();
    // Act
    const amount = most(r);
    // Assert
    expect(amount).toBeGreaterThan(0.5);
  });

  /** What:  rain, damp fuel, weak gusts and water each leave the air clear after a change.
   *  Why:   dust would appear on days when the simulated ground cannot give any.
   *  ELI18: Wet ground, weak wind and water give no dust. */
  it.each([
    ['rain falls', { rain: 1 }],
    ['the ground is damp', { moisture: 25 }],
    ['the gusts are weak', { speed: 6, gust: 9 }],
    ['the ground is water', { type: FuelType.Water }],
  ])('dustOf gives nothing when %s', (_when, more) => {
    // Arrange
    const r = run(more);
    // Act
    const amount = most(r);
    // Assert
    expect(amount).toBe(0);
  });

  /** What:  forest floor that has burnt gives more dust than the same forest before the fire.
   *  Why:   the ash of the burnt side is the main source; without it the look shows the wrong places.
   *  ELI18: Ash is loose. The wind lifts it more easily than the ground under trees. */
  it('dustOf lifts more when the fire has passed', () => {
    // Arrange
    const before = run({ type: FuelType.DryForestShrubby });
    const after = run({ type: FuelType.DryForestShrubby, arrival: 1000 });
    // Act
    const amounts = [most(before), most(after)];
    // Assert
    expect(amounts[1]).toBeGreaterThan(3 * amounts[0]!);
  });

  /** What:  the snapshot has the same bytes before and after (GRAPHICS.md rule 1).
   *  Why:   a look could change the run that it only has to show.
   *  ELI18: The look reads the simulation. It must never write to it. */
  it('dustOf leaves the snapshot as it was when it reads it (rule 1)', () => {
    // Arrange
    const r = run();
    const before = fingerprint([r.snap, r.fuel]);
    // Act
    dustOf(r.snap, r.fuel, OLD);
    // Assert
    expect(fingerprint([r.snap, r.fuel])).toBe(before);
  });
});

describe('turnOf', () => {
  /** What:  the turn over north takes the short way.
   *  Why:   a small turn from 350 to 10 degrees would count as a change of 340 degrees.
   *  ELI18: From 350 to 10 degrees is a small step of 20 degrees. */
  it('turnOf takes the short way when the wind turns over north', () => {
    // Arrange
    const ways: [number, number][] = [[350, 10], [10, 350]]; // prettier-ignore
    // Act
    const turns = ways.map(([a, b]) => turnOf(a, b));
    // Assert
    expect(turns).toEqual([20, -20]);
  });
});

describe('WindBefore', () => {
  const at = (time: number, from: number): SimSnapshot => ({ time, stats: { weather: { windSpeed10: 11, windDir10: from } } }) as unknown as SimSnapshot;
  const series = { hours: [{ time: 0, windSpeed10: 11, windDir10: 310 }, { time: 7200e3, windSpeed10: 11, windDir10: 310 }] } as unknown as WeatherSeries; // prettier-ignore

  /** What:  after a jump into the middle of a run, the wind before comes from the weather of the scenario.
   *  Why:   the change would only be seen by a person who has watched the hour before it.
   *  ELI18: You can jump to any time. The look still knows how the wind was. */
  it('WindBefore reads the weather of the scenario when that time was not shown', () => {
    // Arrange
    const before = new WindBefore(() => ({ series, start: 0 }));
    before.note(at(7200, 230));
    // Act
    const wind = before.at(3600);
    // Assert
    expect(wind?.from).toBeCloseTo(310);
  });

  /** What:  a wind that was shown counts more than the weather of the scenario.
   *  Why:   a change that the trainer has added is not in the weather of the scenario, and would be missed.
   *  ELI18: The trainer can turn the wind. The look then believes what the run showed. */
  it('WindBefore gives the wind that was shown when it differs from the scenario', () => {
    // Arrange
    const before = new WindBefore(() => ({ series, start: 0 }));
    for (const t of [3300, 3600, 3900]) before.note(at(t, 180));
    // Act
    const wind = before.at(3700);
    // Assert
    expect(wind?.from).toBeCloseTo(180);
  });

  /** What:  another wind at a time already shown removes everything seen after it.
   *  Why:   the look would compare the changed run with the run before the change of the trainer.
   *  ELI18: The trainer goes back and changes the run. The old end of the run is then forgotten. */
  it('WindBefore forgets what came later when the run is changed', () => {
    // Arrange
    const before = new WindBefore(() => ({ series, start: 0 }));
    for (const t of [600, 1200, 1800]) before.note(at(t, 180));
    // Act
    before.note(at(600, 90));
    // Assert
    expect(before.at(1500)?.from).toBeCloseTo(310);
  });
});
