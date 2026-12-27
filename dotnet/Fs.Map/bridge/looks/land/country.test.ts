import { describe, expect, it } from 'vitest';
import { FuelType, type FuelMap } from '../../../../../src/core/types';
import { VegGroup } from '../../../../../src/render/vegetationPlacement';
import { fingerprint } from '../testRun';
import { Country, dampOf, modelOf } from './country';
import { landLeaves, LAND_TILES } from './landLeaves';
import { MODELS } from './plantModels';
import { fernClump, grassPatch, strapClump, twigClump } from './smallPlants';
import { REACH, Under, undergrowthAt, type UnderRoom } from './undergrowth';

/** A flat map of one kind of vegetation, 20 x 20 cells of 30 m around the origin. */
function land(type: FuelType): FuelMap {
  const n = 400;
  const all = (v: number): Float32Array => new Float32Array(n).fill(v);
  return {
    grid: { nx: 20, ny: 20, cellSize: 30, x0: -285, y0: -285 }, type: new Uint8Array(n).fill(type), nearSurfaceHazard: all(3), nearSurfaceHeight: all(0.3), elevatedHeight: all(1.5), curing: all(90), timeSinceFire: all(NaN),
  } as unknown as FuelMap; // prettier-ignore
}
const room = (n = 6000): UnderRoom => ({ places: new Float32Array(n * 4), shapes: new Float32Array(n * 4), colours: new Uint8Array(n * 4), facts: new Uint8Array(n * 4), kinds: new Uint8Array(n) });
const ask = (fuel: FuelMap, eye: [number, number, number] = [0, 0, 2]): Parameters<typeof undergrowthAt>[0] => ({ eye, fuel, damp: null, all: true, height: () => 0, far: 1 });
const kindsOf = (out: UnderRoom, n: number): number[] => [...new Set(out.kinds.subarray(0, n))].sort();
const name = (model: number): string => MODELS[model]!.id;

describe('dampOf', () => {
  /** What:  a dry forest whose dead leaves are dry is not damp.
   *  Why:   the picture would show a green creek where the simulated fire finds dry fuel.
   *  ELI18: The simulation says that the leaves on the ground are dry. The picture must not show a wet place. */
  it('dampOf gives nothing when the forest is dry and its dead leaves are dry (rule 2)', () => {
    // Arrange
    const fuel = land(FuelType.DryForestShrubby);
    // Act
    const damp = dampOf(fuel, 0, [5]);
    // Assert
    expect(damp).toBe(0);
  });

  /** What:  rainforest is less green on a day when its dead leaves are dry.
   *  Why:   the picture would promise that a creek stops the fire on a day when the simulation burns it.
   *  ELI18: The same place looks damp after rain and less damp in a drought. */
  it('dampOf gives less when the dead leaves of a rainforest are dry (rule 2)', () => {
    // Arrange
    const fuel = land(FuelType.Rainforest);
    // Act
    const [dry, wet] = [dampOf(fuel, 0, [5]), dampOf(fuel, 0, [30])];
    // Assert
    expect(dry).toBeLessThan(0.6 * wet);
  });
});

describe('modelOf', () => {
  /** What:  each tree of today's placement keeps the model of its own group.
   *  Why:   J11 would change what kind of forest the data of the vegetation shows.
   *  ELI18: The data says which tree stands here. The look must show that tree. */
  it.each([VegGroup.Stringybark, VegGroup.SmoothGum, VegGroup.TallWetGum, VegGroup.Rainforest, VegGroup.SnowGum, VegGroup.Conifer])('modelOf keeps the model of the group when a tree stands in dry country (kind %i, J11)', (group) => {
    // Arrange
    const chances = [0, 0.5, 0.99];
    // Act
    const models = chances.map((c) => modelOf(group, Country.Dry, 0, c));
    // Assert
    expect(models).toEqual([group, group, group]);
  });

  /** What:  tree ferns stand in wet forest and not in dry forest.
   *  Why:   the kinds of country would look alike, and a dry ridge would look like a gully.
   *  ELI18: Ferns need water. The program puts them only into wet forest. */
  it('modelOf gives tree ferns only when the forest is wet (J11)', () => {
    // Arrange
    const chances = Array.from({ length: 50 }, (_, k) => k / 50);
    // Act
    const ferns = [Country.Wet, Country.Dry].map((c) => chances.some((x) => name(modelOf(VegGroup.Understorey, c, 0, x)) === 'treeFern'));
    // Assert
    expect(ferns).toEqual([true, false]);
  });
});

describe('undergrowthAt', () => {
  /** What:  each kind of country has its own low plants.
   *  Why:   heath, meadow and wet forest would have the same ground near the eye.
   *  ELI18: The program puts grass on a meadow, ferns in a wet forest and twigs in a heath. */
  it.each([
    [FuelType.Grassland, [Under.Meadow]],
    [FuelType.WetForest, [Under.Fern, Under.Twigs, Under.Straps]],
    [FuelType.DryForestShrubby, [Under.Tussock, Under.Twigs]],
  ])('undergrowthAt gives the low plants of the country when the fuel type is %i (J11)', (type, expected) => {
    // Arrange
    const out = room();
    // Act
    const n = undergrowthAt(ask(land(type)), out);
    // Assert
    expect(kindsOf(out, n)).toEqual(expected);
  });

  /** What:  no plant grows on rock, water or in a town.
   *  Why:   the picture would show fuel where the simulation has none.
   *  ELI18: The fire cannot burn on bare rock. The picture must not show grass there. */
  it.each([FuelType.NonFuel, FuelType.Water, FuelType.Urban])('undergrowthAt gives no plant when the cell has no wild plants (kind %i, rule 2)', (type) => {
    // Arrange
    const out = room();
    // Act
    const n = undergrowthAt(ask(land(type)), out);
    // Assert
    expect(n).toBe(0);
  });

  /** What:  a plant is at the same place, with the same height, when the eye has moved on a little.
   *  Why:   the grass would jump around while the user moves.
   *  ELI18: You take two steps. The grass in front of you must stay where it is. */
  it('undergrowthAt keeps the plants near the eye when the eye moves (J11)', () => {
    // Arrange
    const fuel = land(FuelType.Grassland);
    const near = (eye: [number, number, number]): string[] => {
      const out = room();
      const n = undergrowthAt(ask(fuel, eye), out);
      return Array.from({ length: n }, (_, i) => [...out.places.subarray(i * 4, i * 4 + 4), out.kinds[i]]).filter(([x, y]) => Math.hypot(x!, y!) < REACH[0] - 6).map(String).sort(); // prettier-ignore
    };
    // Act
    const [before, after] = [near([0, 0, 2]), near([3, -2, 2])];
    // Assert
    expect(after).toEqual(before);
  });

  /** What:  nothing is made when the eye is higher above the ground than the net reaches.
   *  Why:   the normal view of the map would pay for plants that nobody can see.
   *  ELI18: From high above, small plants are not visible. The program does not make them. */
  it('undergrowthAt gives no plant when the eye is far above the ground (rule 5)', () => {
    // Arrange
    const out = room();
    // Act
    const n = undergrowthAt(ask(land(FuelType.Grassland), [0, 0, REACH[2] + 1]), out);
    // Assert
    expect(n).toBe(0);
  });

  /** What:  the fuel map is the same after the plants were made from it.
   *  Why:   a look would change the fuel of the simulation.
   *  ELI18: The program only reads the map of the plants. */
  it('undergrowthAt leaves the fuel map as it was when it reads it (rule 1)', () => {
    // Arrange
    const fuel = land(FuelType.Heath);
    const before = fingerprint(fuel);
    // Act
    undergrowthAt(ask(fuel), room());
    // Assert
    expect(fingerprint(fuel)).toBe(before);
  });
});

describe('plant meshes of J11', () => {
  const made = [...MODELS.filter((m) => m.extra).map((m) => [m.id, m.mesh] as const), ['fernClump', fernClump], ['grassPatch', grassPatch], ['twigClump', twigClump], ['strapClump', strapClump]] as const;

  /** What:  every new plant, in both details, stays in its own box.
   *  Why:   a plant would be higher or wider than the data of the vegetation says.
   *  ELI18: The data says how high a shrub is. The drawn shrub must have the same height. */
  it.each(made.flatMap(([id, mesh]) => [[id, mesh, 0], [id, mesh, 1]] as const))('the mesh of %s stays in its height and width when it is made (J11)', (_id, mesh, detail) => {
    // Arrange
    const edge = { up: 1.15, out: 0.72 };
    // Act
    const m = mesh(detail);
    // Assert
    const over = m.pos.filter((v, k) => (k % 3 === 1 ? v > edge.up || v < -0.12 : Math.abs(v) > edge.out));
    expect(over).toEqual([]);
  });
});

describe('landLeaves', () => {
  /** What:  the leaves cover the same share of the tile at every size.
   *  Why:   ferns and grass would get thin and disappear a few metres from the eye.
   *  ELI18: A small picture of a leaf must cover as much as the large one. */
  it('landLeaves keeps the share of the leaf when the picture gets smaller (J11)', () => {
    // Arrange
    const work = landLeaves();
    let step = work.next();
    while (!step.done) step = work.next();
    const share = (level: number, tile: number): number => {
      const { data, width, height } = step.done ? step.value.mips[level]! : (undefined as never);
      const wide = width / LAND_TILES;
      let n = 0;
      for (let y = 0; y < height; y++) for (let x = 0; x < wide; x++) if (data[(y * width + tile * wide + x) * 4 + 3]! > 127) n++;
      return n / (wide * height);
    };
    // Act
    const change = [0, 1, 2, 3, 4].map((tile) => share(3, tile) / share(0, tile));
    // Assert
    expect(change.filter((c) => c < 0.85 || c > 1.15)).toEqual([]);
  });
});
