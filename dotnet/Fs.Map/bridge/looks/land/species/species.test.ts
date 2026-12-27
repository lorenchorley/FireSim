import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { PlantPart, plantMesh, type PlantMesh } from '../treeMaker';
import { VegGroup } from '../../../../../../src/render/vegetationPlacement';
import { BARK_COUNT, barkPicture, type Bark } from './barkSheet';
import { leafSheet, SHEET_SIDE } from './leafSheet';
import { formOf, limitOf, SPECIES, speciesMesh, speciesOf, TODAY, wideOf, type PlantState } from './speciesModels';

interface Facts { id: string; name: string; height: { usual: [number, number] }; crownWidth: [number | null, number | null] | null; ownEstimate?: { crownWidth?: [number, number] } } // prettier-ignore
const facts = (JSON.parse(readFileSync(new URL('../../../../../../studies/plants/species.json', import.meta.url), 'utf8')) as { species: Facts[] }).species;
const ids = SPECIES.map((s) => s.id);
const STATES: PlantState[] = ['green', 'burnt', 'brown', 'later'];
const DETAILS = [0, 1] as const;
/** Every mesh of a species: three shapes, four states, two details. */
const all = (id: string): PlantMesh[] => [0, 1, 2].flatMap((shape) => STATES.flatMap((state) => DETAILS.map((detail) => speciesMesh(id, { shape, state, detail }))));
const parts = (m: PlantMesh): Set<number> => new Set(m.mat.filter((_, k) => k % 4 === 0));

describe('SPECIES', () => {
  /** What:  each of the 20 species of the facts has one model, and no model is without facts.
   *  Why:   a card of the page would have no picture, or a plant would have invented words.
   *  ELI18: There is a list of plants and a list of models. Both lists must have the same names. */
  it('SPECIES has the same ids as the facts when both lists are read (every id has data)', () => {
    // Arrange
    const want = facts.map((f) => f.id);
    // Act
    const have = [...ids].sort((a, b) => Number(a.slice(1)) - Number(b.slice(1)));
    // Assert
    expect(have).toEqual(want);
  });

  /** What:  the height of a model is inside the usual height of its species.
   *  Why:   a tree would stand too high or too low beside the person and the other trees.
   *  ELI18: A book says how high the tree is. The model must have a height from the book. The spear of the grass tree is not in that number. */
  it.each(facts.filter((f) => f.id !== 'T17').map((f) => [f.id, f] as const))('SPECIES gives %s a height inside the usual one when the facts have it', (id, f) => {
    // Arrange
    const [low, high] = f.height.usual;
    // Act
    const { metres } = SPECIES.find((s) => s.id === id)!;
    // Assert
    expect(metres >= low && metres <= high).toBe(true);
  });
});

describe('speciesMesh', () => {
  /** What:  every point of every mesh of a species is inside the unit box.
   *  Why:   the map stretches the box to the size of the plant: a point outside would make it too big, or put it into the ground.
   *  ELI18: Each plant fits in a box that is one high and one wide. No part looks out of the box. */
  it.each(ids)('speciesMesh keeps %s in its box when all shapes, states and details are made', (id) => {
    // Arrange
    const meshes = all(id);
    // Act
    const out = meshes.map((m) => m.pos.filter((v, i) => (i % 3 === 1 ? v < 0 || v > 1 : Math.abs(v) > 0.5) || !Number.isFinite(v)).length);
    // Assert
    expect(out.every((n) => n === 0)).toBe(true);
  });

  /** What:  the wood of every mesh starts at height 0.
   *  Why:   the plant would float over the ground.
   *  ELI18: The foot of the plant is on the ground. There is no air between them. */
  it.each(ids)('speciesMesh puts the foot of %s at 0 when all shapes, states and details are made', (id) => {
    // Arrange
    const meshes = all(id);
    // Act
    const low = meshes.map((m) => m.pos.reduce((a, v, i) => (i % 3 === 1 && m.mat[((i - 1) / 3) * 4] === PlantPart.Wood ? Math.min(a, v) : a), 9));
    // Assert
    expect(Math.max(...low)).toBeLessThan(0.02);
  });

  /** What:  two calls with the same question give the same numbers.
   *  Why:   a forest would look different each time the program starts.
   *  ELI18: The program makes the plant two times. Both plants are equal. */
  it.each(ids)('speciesMesh gives the same mesh of %s when it is asked twice', (id) => {
    // Arrange
    const ask = { shape: 1, state: 'later' } as const;
    // Act
    const [a, b] = [speciesMesh(id, ask), speciesMesh(id, ask)];
    // Assert
    expect(a).toEqual(b);
  });

  /** What:  the three shapes of a species are not the same.
   *  Why:   all trees of a forest would be copies of one tree.
   *  ELI18: There are three forms of each plant. They must not be equal. */
  it.each(ids)('speciesMesh gives three different shapes of %s when the shape is 0, 1 and 2', (id) => {
    // Arrange
    const shapes = [0, 1, 2];
    // Act
    const texts = new Set(shapes.map((shape) => JSON.stringify(speciesMesh(id, { shape }).pos.slice(0, 900))));
    // Assert
    expect(texts.size).toBe(3);
  });

  /** What:  no mesh has more triangles than its limit.
   *  Why:   the land is over its time budget already; heavier plants would make the picture slower.
   *  ELI18: Each plant has a highest number of small pieces. More pieces make the computer slow. */
  it.each(ids)('speciesMesh stays under the limit of triangles of %s when all shapes, states and details are made', (id) => {
    // Arrange
    const s = SPECIES.find((x) => x.id === id)!;
    // Act
    const over = [0, 1, 2].flatMap((shape) => STATES.flatMap((state) => DETAILS.map((detail) => speciesMesh(id, { shape, state, detail }).idx.length / 3 - limitOf(s, detail))));
    // Assert
    expect(Math.max(...over)).toBeLessThanOrEqual(0);
  });

  /** What:  a plant that is just burnt has only wood.
   *  Why:   green or brown leaves would hang in a crown that the fire took.
   *  ELI18: The fire took all leaves. Only black wood is there now. */
  it.each(ids)('speciesMesh has no leaf and no loose bark on %s when it is just burnt', (id) => {
    // Arrange
    const ask = [0, 1, 2].flatMap((shape) => DETAILS.map((detail) => ({ shape, detail, state: 'burnt' as const })));
    // Act
    const found = ask.map((a) => [...parts(speciesMesh(id, a))]);
    // Assert
    expect(found.every((p) => p.length === 1 && p[0] === PlantPart.Wood)).toBe(true);
  });

  /** What:  the wood of a burnt plant is at the same place as in the green plant.
   *  Why:   a tree would jump to another form at the moment when it burns.
   *  ELI18: The fire takes the leaves. The branches stay where they were. */
  it.each(ids.filter((id) => !['T16', 'T17'].includes(id)))('speciesMesh keeps the wood of %s when the leaves have burnt', (id) => {
    // Arrange
    const green = speciesMesh(id);
    // Act
    const burnt = speciesMesh(id, { state: 'burnt' });
    // Assert
    expect(burnt.pos).toEqual(green.pos.slice(0, burnt.pos.length));
  });

  /** What:  the four numbers of `mat` have the meaning of PlantMesh: a known part, and light and order from 0 to 1.
   *  Why:   the look G15 reads them to burn a plant; other values would burn it at a wrong moment or never.
   *  ELI18: Each point has notes for the fire. The notes must use the agreed values. */
  it.each(ids)('speciesMesh writes the agreed notes for the fire on %s when it is green', (id) => {
    // Arrange
    const m = speciesMesh(id);
    // Act
    const bad = m.mat.filter((v, i) => (i % 4 === 0 ? ![0, 1, 2].includes(v) : i % 4 < 3 ? !(v >= 0 && v <= 1) : v < 0));
    // Assert
    expect(bad).toEqual([]);
  });
});

describe('speciesMesh one year after a fire', () => {
  const leavesAt = (id: string, test: (high: number) => boolean): number => {
    const m = speciesMesh(id, { state: 'later' });
    return m.mat.filter((v, i) => i % 4 === 0 && v === PlantPart.Leaf && test(m.pos[(i / 4) * 3 + 1]!)).length;
  };

  /** What:  the ribbon gum has leaves at its foot one year after a fire.
   *  Why:   it would look dead, but this tree comes back from the foot.
   *  ELI18: Some trees make new leaves at the ground after a fire. The model of this tree must have them. */
  it('speciesMesh gives the ribbon gum leaves at the foot when one year has passed', () => {
    // Arrange
    const id = 'T8';
    // Act
    const low = leavesAt(id, (y) => y < 0.06);
    // Assert
    expect(low).toBeGreaterThan(200);
  });

  /** What:  the Blue Mountains ash has young plants on the ground and no leaf on the tree one year after a fire.
   *  Why:   the carpet of seedlings under dead poles is what makes this species known after a fire.
   *  ELI18: Fire kills this tree. New small trees grow on the ground. The old tree has no leaves. */
  it('speciesMesh keeps all leaves of the Blue Mountains ash near the ground when one year has passed', () => {
    // Arrange
    const id = 'T1';
    // Act
    const high = leavesAt(id, (y) => y > 0.05);
    // Assert
    expect(high).toBe(0);
  });
});

describe('the simple mesh', () => {
  /** What:  the simple mesh of a woody plant has leaves in the lower part of its crown too.
   *  Why:   with few leaf pieces they would all go to the first branches: a tuft on top and bare limbs below, for every tree far away.
   *  ELI18: The simple model has few leaves. They must be on all branches, not only on the top ones. */
  it.each(['T1', 'T4', 'T6', 'T8', 'T12', 'T14', 'T19', 'T20'])('speciesMesh spreads the leaves of %s over the whole crown when the mesh is simple', (id) => {
    // Arrange
    const lowest = (detail: 0 | 1): number => {
      const m = speciesMesh(id, { detail });
      const y = m.pos.filter((_, i) => i % 3 === 1).filter((_, i) => m.mat[i * 4] === PlantPart.Leaf).sort((a, b) => a - b);
      return y[Math.floor(y.length * 0.1)]!;
    };
    // Act
    const [close, simple] = [lowest(0), lowest(1)];
    // Assert
    expect(simple).toBeLessThan(close + 0.12);
  });
});

describe('wideOf', () => {
  /** What:  the wood of a tree has the same width in metres before a fire and one year after it.
   *  Why:   the box of a tree with seedlings is wider: with the old width the dead tree would be drawn too thin.
   *  ELI18: Young plants stand far from the old tree. The box is larger then. The old tree must keep its size. */
  it('wideOf keeps the trunk of the Blue Mountains ash as thick as before when seedlings make its box wider', () => {
    // Arrange
    const s = speciesOf('T1');
    const foot = (state: PlantState): number => Math.abs(speciesMesh('T1', { state }).pos[0]!) * wideOf(s, 0, state);
    // Act
    const [before, after] = [foot('green'), foot('later')];
    // Assert
    expect(after).toBeCloseTo(before, 6);
  });

  /** What:  the seedlings of the four species that come back from seed stand in patches, not in an even disc.
   *  Why:   an even disc looks like a mat that somebody put under the tree.
   *  ELI18: The ground is divided into equal pieces. Some pieces must have many young plants and some must have few. */
  it.each(['T1', 'T12', 'T14', 'T20'])('speciesMesh puts the seedlings of %s in patches when one year has passed', (id) => {
    // Arrange
    const m = speciesMesh(id, { state: 'later' });
    const sectors = new Array<number>(12).fill(0);
    // Act
    for (let i = 0; i < m.pos.length / 3; i++) if (m.mat[i * 4] === PlantPart.Leaf) sectors[Math.floor((Math.atan2(m.pos[i * 3 + 2]!, m.pos[i * 3]!) / (Math.PI * 2) + 0.5) * 11.999)]!++;
    // Assert
    expect(Math.max(...sectors)).toBeGreaterThan(1.8 * Math.min(...sectors));
  });
});

describe('TODAY', () => {
  /** What:  the written numbers of triangles are those of today's plant maker.
   *  Why:   the limits would compare with an old plant maker after it changed.
   *  ELI18: The limit comes from the old models. If the old models change, this test tells it. */
  it('TODAY has the triangles of treeMaker when each kind is measured', () => {
    // Arrange
    const kinds = (Object.keys(TODAY).map(Number) as VegGroup[]).filter((g) => g !== VegGroup.Grass);
    // Act
    const measured = kinds.map((g) => DETAILS.map((d) => plantMesh(g, d).idx.length / 3));
    // Assert
    expect(measured).toEqual(kinds.map((g) => TODAY[g]));
  });
});

describe('formOf', () => {
  /** What:  the third shape of the grass tree is a low form with its own name.
   *  Why:   the grass trees of the Blue Mountains would get a trunk that they do not have.
   *  ELI18: Near Katoomba this plant has no trunk. The third form shows that. */
  it('formOf gives the grass tree a low form with a name when the shape is 2', () => {
    // Arrange
    const s = SPECIES.find((x) => x.id === 'T17')!;
    // Act
    const f = formOf(s, 2);
    // Assert
    expect([f.label?.includes('without a trunk'), f.metres < s.metres]).toEqual([true, true]);
  });
});

describe('leafSheet', () => {
  /** What:  a small level of the leaf picture has about as much leaf as the large one, in each tile.
   *  Why:   crowns would get thin or solid when the eye goes away.
   *  ELI18: Far trees use a small picture. The small picture must show as many leaves as the large one. */
  it('leafSheet keeps the leaves as full when the level is four times smaller', () => {
    // Arrange
    const sheet = leafSheet(64);
    const full = (level: number, tile: number): number => {
      const { size, data } = sheet[level]!;
      const t = size / SHEET_SIDE;
      let n = 0;
      for (let j = 0; j < t; j++) for (let i = 0; i < t; i++) if (data[((Math.floor(tile / SHEET_SIDE) * t + j) * size + (tile % SHEET_SIDE) * t + i) * 4 + 3]! > 127) n++; // prettier-ignore
      return n / (t * t);
    };
    // Act
    const change = Array.from({ length: SHEET_SIDE * SHEET_SIDE }, (_, k) => Math.abs(full(2, k) - full(0, k)));
    // Assert
    expect(Math.max(...change)).toBeLessThan(0.12);
  });
});

describe('barkPicture', () => {
  /** What:  the left side of each bark picture fits its right side.
   *  Why:   every trunk would have a straight line from the foot to the top.
   *  ELI18: The picture goes round the trunk. Its two sides meet there. You must not see the place. */
  it('barkPicture has no seam when the picture goes round the trunk', () => {
    // Arrange
    const [w, h] = [128, 128];
    const step = (d: Uint8Array, a: number, b: number): number => {
      let sum = 0;
      for (let j = 0; j < h; j++) sum += Math.abs(d[(j * w + a) * 4 + 1]! - d[(j * w + b) * 4 + 1]!);
      return sum / h;
    };
    // Act
    const seams = Array.from({ length: BARK_COUNT }, (_, k) => {
      const d = barkPicture(k as Bark, w, h);
      let inside = 0;
      for (let i = 0; i + 1 < w; i++) inside = Math.max(inside, step(d, i, i + 1));
      return step(d, w - 1, 0) / (inside + 1);
    });
    // Assert
    expect(Math.max(...seams)).toBeLessThan(1.3);
  });
});
