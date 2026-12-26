import { describe, expect, it } from 'vitest';
import { fingerprint, smokyAir } from '../testRun';
import { amountOf, calmColumns, carryOver, LEVELS, lightSmoke, smokeFromAir, smokeFromPuffs } from './smokeField';

const TRACE = 0.02;

/** Column of the block of smoke in smokyAir. */
const SMOKY = 4 * 12 + 5;

describe('calmColumns', () => {
  /** What:  smoke in air that stands still counts as still.
   *  Why:   smoke in a valley and under a warm layer would be drawn in rising billows (H7, J7).
   *  ELI18: The air does not move. The smoke must lie flat. */
  it('calmColumns gives 1 when the air around the smoke stands still (H7, J7)', () => {
    // Arrange
    const air = smokyAir();
    // Act
    const calm = calmColumns(air);
    // Assert
    expect(calm[SMOKY]).toBe(1);
  });

  /** What:  smoke in a strong wind does not count as still.
   *  Why:   the plume of a windy day would be drawn as flat sheets.
   *  ELI18: The wind blows hard. The smoke must keep its billows. */
  it('calmColumns gives 0 when a strong wind carries the smoke (H7, J7)', () => {
    // Arrange
    const air = smokyAir();
    air.u.fill(10);
    // Act
    const calm = calmColumns(air);
    // Assert
    expect(calm[SMOKY]).toBe(0);
  });

  /** What:  a column with rising air does not count as still while the smoke beside it does.
   *  Why:   the place where the fire breaks through the flat smoke would not show.
   *  ELI18: The hot air goes up in one place only. There the smoke must look like a column. */
  it('calmColumns gives 0 only for the column where the air rises when the rest stands still (J7)', () => {
    // Arrange
    const air = smokyAir();
    for (let l = 0; l < air.nz; l++) air.w[l * 120 + SMOKY] = 3;
    // Act
    const calm = calmColumns(air);
    // Assert
    expect([calm[SMOKY], calm[SMOKY + 1]]).toEqual([0, 1]);
  });
});

describe('smokeField', () => {
  /** What:  smoke stands only in columns where the simulated air has smoke.
   *  Why:   the picture could show smoke where the model has clean air.
   *  ELI18: The air model has smoke in four columns. The picture must have smoke in the same four columns. */
  it('smokeFromAir puts smoke only over columns with simulated smoke when a block of air is smoky (rule 2)', () => {
    // Arrange
    const air = smokyAir();
    // Act
    const f = smokeFromAir(air, 600)!;
    // Assert
    const columns = new Set<number>();
    for (let o = 0; o < f.nx * f.ny * LEVELS; o++) if (amountOf(f.data[o * 4 + 1]!) > TRACE) columns.add(o % (f.nx * f.ny));
    expect([...columns].sort((a, b) => a - b)).toEqual([4 * 12 + 5, 4 * 12 + 6, 5 * 12 + 5, 5 * 12 + 6]);
  });

  /** What:  air without smoke gives no smoke picture.
   *  Why:   the smoke of an earlier moment would stay on the screen.
   *  ELI18: Clean air in the model means clean air in the picture. */
  it('smokeFromAir gives nothing when the air is clean (rule 2)', () => {
    // Arrange
    const air = smokyAir(0);
    // Act
    const f = smokeFromAir(air, 600);
    // Assert
    expect(f).toBeNull();
  });

  /** What:  the height of the smoke above the ground is the height in the model.
   *  Why:   smoke that sinks into a valley could be drawn high above it, or the other way round.
   *  ELI18: The model has smoke from 100 to 400 metres up. The picture must have its smoke there too. */
  it('smokeFromAir keeps the height of the smoke when the levels are flat', () => {
    // Arrange
    const air = smokyAir();
    // Act
    const f = smokeFromAir(air, 600)!;
    // Assert
    const c = 4 * 12 + 5;
    const high = Array.from({ length: LEVELS }, (_, k) => k).filter((k) => amountOf(f.data[(k * f.nx * f.ny + c) * 4 + 1]!) > 0.5).map((k) => f.top * ((k + 0.5) / LEVELS) ** 2);
    expect([high[0]! > 60 && high[0]! < 160, high.at(-1)! > 300 && high.at(-1)! < 450]).toEqual([true, true]);
  });

  /** What:  the air has the same bytes before and after.
   *  Why:   drawing could change the air that the slices and the records read.
   *  ELI18: The drawing reads the air. It must not write to the air. */
  it('smokeFromAir leaves the air as it was when it reads it (rule 1)', () => {
    // Arrange
    const air = smokyAir();
    const before = fingerprint(air);
    // Act
    smokeFromAir(air, 600);
    // Assert
    expect(fingerprint(air)).toBe(before);
  });

  /** What:  with the sun straight above, the ground under the smoke gets less light than the ground beside it.
   *  Why:   the shade of the smoke on the ground would disappear without a word.
   *  ELI18: Smoke stands between the sun and the ground. So the ground below is darker. */
  it('lightSmoke darkens the ground under the smoke when the sun is high', () => {
    // Arrange
    const f = smokeFromAir(smokyAir(), 600)!;
    // Act
    lightSmoke(f, [0, 0, 1]);
    // Assert
    const under = f.data[(4 * 12 + 5) * 4 + 3]!;
    const beside = f.data[(1 * 12 + 1) * 4 + 3]!;
    expect(under).toBeLessThan(beside * 0.7);
  });

  /** What:  with a low sun in the west the shade falls to the east.
   *  Why:   a sign fault would put every shade on the wrong side.
   *  ELI18: The sun stands in the west. So the shadow lies in the east. */
  it('lightSmoke throws the shade to the east when the sun stands in the west', () => {
    // Arrange
    const f = smokeFromAir(smokyAir(), 600)!;
    // Act
    lightSmoke(f, [-0.8, 0, 0.6]);
    // Assert
    const light = (i: number): number => f.data[(4 * 12 + i) * 4 + 3]!;
    expect(light(8)).toBeLessThan(light(3));
  });

  /** What:  the old smoke of a new picture is what the old picture showed.
   *  Why:   the smoke would jump at each new moment of the simulation.
   *  ELI18: The new picture starts with the old smoke. Then it changes slowly. */
  it('carryOver starts from the old smoke when the grid is the same', () => {
    // Arrange
    const old = smokeFromAir(smokyAir(3e-4), 600)!;
    const next = smokeFromAir(smokyAir(6e-4), 600)!;
    const o = (12 * 12 * 10 + 4 * 12 + 5) * 4;
    // Act
    carryOver(next, old, 1);
    // Assert
    expect(amountOf(next.data[o]!) * next.reference).toBeCloseTo(amountOf(old.data[o + 1]!) * old.reference, 5);
  });

  /** What:  without simulated smoke the picture says that its column is an estimate.
   *  Why:   the application could present an estimate as a result of the model.
   *  ELI18: The fast air has no smoke. The picture then uses a guess, and says that it is a guess. */
  it('smokeFromPuffs marks the smoke as estimated when the air has none', () => {
    // Arrange
    const puffs = [{ x: 0, y: 0, z: 800, radius: 120, alpha: 0.38, heat: 0.5, rand: 0.5 }];
    // Act
    const f = smokeFromPuffs(puffs, () => 600)!;
    // Assert
    expect(f.estimated).toBe(true);
  });
});
