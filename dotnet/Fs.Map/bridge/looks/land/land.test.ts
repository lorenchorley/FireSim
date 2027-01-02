import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import { MAX_VEG_INSTANCES, VegGroup, VEG_GROUP_COUNT } from '../../../../../src/render/vegetationPlacement';
import { crowns } from '../ground/burnField';
import { fingerprint, lineFire } from '../testRun';
import { Crown, FIRE_VALUES, NEVER, plantFire, type PlantPlaces } from './plantFire';
import { flamesOf, FlameKind } from './plantFlames';
import { inPicture, planPlants, ROOM_LIST, ROOM_SHADER } from './plantPlan';
import { SPECIES_STEP } from './plantsGlsl';
import { PlantStore } from './plantStore';
import { PlantWind } from './plantWind';
import { PlantPart, plantMesh } from './treeMaker';
import { TreesLook } from './treesLook';
import { DampMap } from './country';
import type { SceneInside } from '../../air/sceneInside';

/** Plants in the middle of these cells of a fire, 12 m high, with numbers of chance from 0 to 1. */
function plantsAt(fire: ReturnType<typeof lineFire>, cells: [number, number][]): PlantPlaces {
  const g = fire.grid;
  return {
    count: cells.length,
    stride: 4,
    places: Float32Array.from(cells.flatMap(([i, j]) => [g.x0 + i * g.cellSize, g.y0 + j * g.cellSize, 600, 12])),
    shapes: Float32Array.from(cells.flatMap((_, k) => [6, (k + 0.5) / cells.length, 0.5, 0])),
  };
}

describe('plantFire', () => {
  /** What:  a plant in a cell that has not burnt has no fire, also right beside the front.
   *  Why:   the picture would show burning trees where the simulation has no fire.
   *  ELI18: The fire is near a tree, but not at the tree. The tree must stay green. */
  it('plantFire says never when the fire has reached only the cell beside the plant (rule 2)', () => {
    // Arrange
    const fire = lineFire({ reached: 14 });
    const out = new Float32Array(FIRE_VALUES);
    // Act
    plantFire(fire, null, plantsAt(fire, [[15, 10]]), out);
    // Assert
    expect(out[0]).toBe(NEVER);
  });

  /** What:  a plant in the middle of a burnt cell gets the arrival time of the simulation.
   *  Why:   trees would burn before or after the front passes them.
   *  ELI18: The simulation knows when the fire comes to a place. The tree there burns at that time. */
  it('plantFire gives the simulated arrival when the plant stands in the middle of a burnt cell (rule 2)', () => {
    // Arrange
    const fire = lineFire({ reached: 14 });
    const out = new Float32Array(FIRE_VALUES);
    // Act
    plantFire(fire, null, plantsAt(fire, [[10, 10]]), out);
    // Assert
    expect(out[0]).toBeCloseTo(fire.arrivalTime[10 * fire.grid.nx + 10]!, 0);
  });

  /** What:  the fire field has the same bytes after the plants were computed.
   *  Why:   a picture could change the fire, and nobody would see it.
   *  ELI18: The drawing reads the fire. It must not change the fire. */
  it('plantFire leaves the fire as it was when it reads it for many plants (rule 1)', () => {
    // Arrange
    const fire = lineFire();
    const cells = Array.from({ length: 400 }, (_, k): [number, number] => [k % 24, Math.floor(k / 24)]);
    const before = fingerprint(fire);
    // Act
    plantFire(fire, null, plantsAt(fire, cells), new Float32Array(cells.length * FIRE_VALUES));
    // Assert
    expect(fingerprint(fire)).toBe(before);
  });

  /** What:  of many trees in one cell, the part without a crown is the part that the burnt ground shows, where the cells around burnt alike.
   *  Why:   from near the forest would be black and from above brown, or the other way round.
   *  ELI18: The ground and the trees tell the same story. If 40 of 100 crowns are gone on the ground, then 40 of 100 trees have no crown. */
  it('plantFire takes as many crowns as the burnt ground shows when the cells around burnt alike (J12)', () => {
    // Arrange
    const fire = lineFire({ reached: 14 });
    const k = 10 * fire.grid.nx + 10;
    for (const j of [9, 10, 11]) for (const i of [9, 10, 11]) fire.flameHeight[j * fire.grid.nx + i] = 11;
    const cells = Array.from({ length: 200 }, (): [number, number] => [10, 10]);
    const out = new Float32Array(cells.length * FIRE_VALUES);
    // Act
    plantFire(fire, null, plantsAt(fire, cells), out);
    // Assert
    const gone = cells.filter((_, i) => out[i * FIRE_VALUES + 2] === Crown.Gone).length / cells.length;
    expect(gone).toBeCloseTo(crowns(fire.intensity[k]!, 11, 12).gone, 1);
  });
});

describe('flamesOf', () => {
  const store = (kind: VegGroup, arrival: number, crown: number): Parameters<typeof flamesOf>[0] => ({ count: 1, places: Float32Array.from([0, 0, 0, 12]), kinds: Uint8Array.from([kind]), fire: Float32Array.from([arrival, 6, crown, 20]) });
  const kinds = (list: number[]): Set<number> => new Set(list.filter((_, k) => k % 4 === 1));

  /** What:  a plant that the fire reaches after the shown time has no flame.
   *  Why:   flames would stand ahead of the simulated front.
   *  ELI18: The fire comes later. Now there is no flame at the plant. */
  it('flamesOf gives no flame when the fire comes after the shown time (rule 2)', () => {
    // Arrange
    const s = store(VegGroup.Stringybark, 1000, 3);
    // Act
    const list = flamesOf(s, 900, 960, [0, 50, 5], 900, 100);
    // Assert
    expect(list).toEqual([]);
  });

  /** What:  a tree that keeps its crown has no flames in it.
   *  Why:   the picture would show a crown fire that the simulation does not have.
   *  ELI18: Some fires burn only near the ground. Then the top of the tree must not burn. */
  it('flamesOf leaves the crown without flames when the flames stay below it (rule 2)', () => {
    // Arrange
    const s = store(VegGroup.Stringybark, 1000, Crown.Brown);
    // Act
    const list = flamesOf(s, 1000, 1060, [0, 50, 5], 900, 100);
    // Assert
    expect(kinds(list)).toEqual(new Set([FlameKind.Bark]));
  });

  /** What:  a tree whose crown burns away has flames at its bark and in its crown.
   *  Why:   the strongest fires would look like weak ones.
   *  ELI18: A strong fire goes up into the top of the tree. The picture shows it. */
  it('flamesOf puts flames in the crown when the simulated flames are as tall as the trees (H3)', () => {
    // Arrange
    const s = store(VegGroup.Stringybark, 1000, Crown.Gone);
    // Act
    const list = flamesOf(s, 1000, 1060, [0, 50, 5], 900, 100);
    // Assert
    expect(kinds(list)).toEqual(new Set([FlameKind.Bark, FlameKind.Crown]));
  });
});

describe('planPlants', () => {
  const plan = (distances: number[], limits: { close: number; simple: number }): number[][][] =>
    planPlants({ count: distances.length, places: Float32Array.from(distances.flatMap((d) => [d, 0, 0, 15])), kinds: new Uint8Array(distances.length), far: [true], camera: [0, 0, 7.5], vex: 1, pxPerRad: 900 }, limits);

  /** What:  near plants get the close mesh, those farther away the simple one, and the farthest a picture.
   *  Why:   thousands of close trees would stop the map, or near trees would be flat pictures.
   *  ELI18: A near tree needs many details. A far tree is small, and a simple picture is enough. */
  it('planPlants gives fewer details when a plant is farther away (G15)', () => {
    // Arrange
    const distances = [30, 200, 1500];
    // Act
    const lists = plan(distances, { close: 10, simple: 10 });
    // Assert
    expect(lists[0]).toEqual([[0], [1], [2]]);
  });

  /** What:  when more plants are near than allowed, the nearest keep the close mesh and the others get the simple one.
   *  Why:   a dense forest would cost more time than the map has.
   *  ELI18: Only some trees can have many details. The nearest trees get them. No tree is lost. */
  it('planPlants keeps the close mesh for the nearest when too many plants are near (G15)', () => {
    // Arrange
    const distances = [60, 20, 40];
    // Act
    const lists = plan(distances, { close: 1, simple: 10 });
    // Assert
    expect([lists[0]![0], [...lists[0]![1]!].sort()]).toEqual([[1], [0, 2]]);
  });

  /** What:  far plants of two species stand in one list.
   *  Why:   each species would be a call of its own for its far pictures, and many calls make the map slow.
   *  ELI18: Two kinds of trees are far away. The program draws them together in one step. */
  it('planPlants puts far plants of two kinds into one list when they are drawn together (K2)', () => {
    // Arrange
    const places = Float32Array.from([1500, 0, 0, 15, 1600, 0, 0, 15]);
    // Act
    const lists = planPlants({ count: 2, places, kinds: Uint8Array.from([0, 1]), far: [true, true], together: [0, 0], camera: [0, 0, 7.5], vex: 1, pxPerRad: 900 }, { close: 10, simple: 10 });
    // Assert
    expect([lists[0]![2], lists[1]![2]]).toEqual([[0, 1], []]);
  });
});

describe('SPECIES_STEP', () => {
  /** What:  the number of a plant and the number of its species fit into one number of the graphics card.
   *  Why:   with more plants than the step, a plant would be drawn as another species at another place.
   *  ELI18: One number holds two values. The first value must not reach into the second one. */
  it('SPECIES_STEP is larger than the most plants of the placement when both are put into one number (K2)', () => {
    // Arrange
    const last = MAX_VEG_INSTANCES - 1;
    // Act
    const free = SPECIES_STEP - last;
    // Assert
    expect(free).toBeGreaterThan(0);
  });
});

describe('inPicture', () => {
  /** Four trees of 10 m around an eye at the origin that looks north (-z): ahead, behind, far to the side, and just beside the edge. */
  const places = Float32Array.from([0, 100, 0, 10, 0, -100, 0, 10, 300, 100, 0, 10, 105, 100, 0, 10]);
  const eye = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];

  /** What:  only the plants that can touch the picture are in the list.
   *  Why:   a missing tree would be a hole at the edge of the picture; too many would cost time for nothing.
   *  ELI18: The camera looks north. The tree in the south and the tree far in the east are not visible. The program does not draw them. */
  it('inPicture keeps the plants ahead and at the edge when others stand behind or beside the picture (G15)', () => {
    // Arrange
    const out = new Float32Array(4);
    // Act
    const n = inPicture([0, 1, 2, 3], places, () => 6, 1, eye, 1, 1, out);
    // Assert
    expect([...out.subarray(0, n)]).toEqual([0, 3]);
  });

  /** What:  while a camera turns all the way round, looking up and down, no plant with a point in the picture is missing.
   *  Why:   trees would jump into the picture at its edge when the user turns the map fast.
   *  ELI18: The camera turns in 240 steps. In each step the test looks for trees that show a part of their crown or trunk. The list of
   *         the program must have all of them. */
  it.each([['list', ROOM_LIST], ['shader', ROOM_SHADER]] as const)('inPicture misses no plant that shows in the picture when the camera turns, by the rule of the %s (G15)', (_, room) => {
    // Arrange
    const count = 1500;
    const chance = (i: number, k: number): number => (Math.abs(Math.sin(i * 12.9898 + k * 78.233)) * 43758.5453) % 1;
    const spots = new Float32Array(count * 4);
    const wide = new Float32Array(count);
    for (let i = 0; i < count; i++) {
      const way = chance(i, 1) * 6.2832;
      const far = 3 + 900 * chance(i, 2) ** 3; // most of them near, where a plant fills much of the picture
      const tall = 0.5 + 40 * chance(i, 3);
      spots.set([Math.sin(way) * far, Math.cos(way) * far, -30 + 60 * chance(i, 4), tall], i * 4);
      wide[i] = tall * (0.25 + 1.2 * chance(i, 5)); // slender trees and wide shrubs
    }
    const all = Array.from({ length: count }, (__, i) => i);
    const camera = new THREE.PerspectiveCamera(50, 16 / 9, 0.5, 5000);
    const point = new THREE.Vector3();
    const out = new Float32Array(count);
    // Act
    const missing: string[] = [];
    for (let step = 0; step < 240; step++) {
      camera.rotation.set(-0.6 + (step % 7) * 0.2, step * 0.0943, 0, 'YXZ');
      camera.updateMatrixWorld();
      const p = camera.projectionMatrix.elements;
      const listed = new Set(out.subarray(0, inPicture(all, spots, (i) => wide[i]!, 1, camera.matrixWorldInverse.elements, p[0]!, p[5]!, out, room)));
      for (const i of all) {
        if (listed.has(i)) continue;
        const [x, y, z, tall] = spots.subarray(i * 4, i * 4 + 4) as unknown as [number, number, number, number];
        for (let k = 0; k < 45; k++) {
          // Points of a box around the plant, a tenth wider than its crown because plants lean.
          point.set(x + ((k % 3) - 1) * 0.55 * wide[i]!, z + ((Math.floor(k / 3) % 5) / 4) * tall, -y + (Math.floor(k / 15) - 1) * 0.55 * wide[i]!);
          point.applyMatrix4(camera.matrixWorldInverse);
          if (point.z > -camera.near) continue;
          point.applyMatrix4(camera.projectionMatrix);
          if (Math.abs(point.x) < 1 && Math.abs(point.y) < 1) missing.push(`plant ${i}, step ${step}`);
        }
      }
    }
    // Assert
    expect([...new Set(missing)]).toEqual([]);
  });
});

describe('TreesLook', () => {
  /** What:  the look waits for plants only while the trees are shown.
   *  Why:   with a coloured layer on, the map would draw picture after picture for nothing and empty the battery.
   *  ELI18: The trees are hidden. The program must not wait for them. When they are shown, it must wait until they are ready. */
  it.each([[false, true], [true, false]])('TreesLook says that it is ready without plants only when the trees are hidden (shown: %s, rule 5)', (visible, expected) => {
    // Arrange
    const vegetation = { group: { visible }, style: 'natural', crownSource: () => ({ serial: 1, sets: () => [] }) };
    const look = new TreesLook({ vegetation, snap: null, fuel: null } as unknown as SceneInside, new PlantStore(), new DampMap(), new PlantWind());
    look.setOn(new Set(['g15'] as const));
    // Act
    const ready = look.prepare(null as unknown as THREE.WebGLRenderer, new THREE.PerspectiveCamera());
    // Assert
    expect(ready).toBe(expected);
  });
});

describe('plantMesh', () => {
  const groups = Array.from({ length: VEG_GROUP_COUNT }, (_, g) => g as VegGroup);

  /** What:  every kind of plant, in both details, stays in its own box: one high, about one wide.
   *  Why:   plants would be drawn higher or wider than the data of the vegetation says.
   *  ELI18: The data says how high a tree is. The drawn tree must have the same height. */
  it.each(groups.flatMap((g) => [[VegGroup[g], g, 0], [VegGroup[g], g, 1]] as const))('plantMesh stays in its height and width when it makes %s (kind %i) in detail %i', (_name, group, detail) => {
    // Arrange
    const edge = { up: 1.12, out: 0.72 };
    // Act
    const m = plantMesh(group, detail);
    // Assert
    const over = m.pos.filter((v, k) => (k % 3 === 1 ? v > edge.up || v < -0.12 : Math.abs(v) > edge.out));
    expect(over).toEqual([]);
  });

  /** What:  a tree without its leaves still has wood up in the crown.
   *  Why:   a tree after a crown fire would be a bare pole, or nothing.
   *  ELI18: The leaves burn away. The trunk and the branches stay and are black. */
  it('plantMesh has branches in the crown when the leaves are left out (H17)', () => {
    // Arrange
    const m = plantMesh(VegGroup.Stringybark, 0);
    // Act
    const highWood = m.pos.filter((v, k) => k % 3 === 1 && v > 0.8 && m.mat[((k - 1) / 3) * 4] === PlantPart.Wood);
    // Assert
    expect(highWood.length).toBeGreaterThan(20);
  });
});
