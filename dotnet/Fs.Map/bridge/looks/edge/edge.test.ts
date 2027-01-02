import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import { BurnState, type FireField, type SimSnapshot } from '../../../../../src/core/types';
import { arrivalTexture } from '../../../../../src/render/fields';
import type { SceneInside } from '../../air/sceneInside';
import type { LookFrame } from '../lookTypes';
import { fingerprint, lineFire } from '../testRun';
import { ARC, EdgeLine } from './edgeLine';
import { EdgeLook } from './edgeLook';

const NOW = 3600;
/** The line of a fire at `time`, from the arrival times that today's ground would draw. */
function lineOf(fire: FireField, time = NOW, from = NOW - 60): EdgeLine {
  const line = new EdgeLine();
  line.take(fire, arrivalTexture(fire, NOW).data, from, NOW);
  line.at(time);
  return line;
}

/** The arcs, each with the crossing that it bends towards (x, y, live) and its two ends. */
const arcs = (line: EdgeLine) =>
  Array.from({ length: line.count }, (_, i) => {
    const [ax, ay, x, y, bx, by, , live] = line.data.slice(i * ARC, (i + 1) * ARC) as unknown as number[];
    return { x: x!, y: y!, live: live!, ends: [[ax!, ay!], [bx!, by!]] as const }; // prettier-ignore
  });

/** A frame without a graphics card. It counts the pictures of the line that are drawn. */
function frameOf(more: { layers?: object; fire?: FireField } = {}) {
  const fire = more.fire ?? lineFire();
  const { data, burntCells } = arrivalTexture(fire, NOW);
  const snap = { time: NOW, fire } as unknown as SimSnapshot;
  let drawn = 0;
  const still = (): void => undefined;
  const renderer = { setRenderTarget: still, render: () => void drawn++, getPixelRatio: () => 1, getClearColor: still, getClearAlpha: () => 1, setClearColor: still };
  const uniforms = { uArrival: { value: { image: { data } } }, uHasFire: { value: burntCells > 0 ? 1 : 0 }, uOverlayScale: { value: new THREE.Vector4() } };
  const inside = {
    renderer, snap, hf: { heightAt: () => 0 }, u: { uVex: { value: 1 } }, timeFrom: NOW - 60, timeTo: NOW, displayTime: NOW, terrainLayer: { uniforms },
    layers: { overlay: 'none', vegetation: true, canopyStyle: 'natural', zones: false, crossSection: { enabled: false }, ...more.layers },
  } as unknown as SceneInside; // prettier-ignore
  const frame = { inside, camera: new THREE.PerspectiveCamera(), clock: 1, dt: 0.05, width: 320, height: 180 } as unknown as LookFrame;
  return { frame, snap, drawn: () => drawn };
}

/** Puts the eye so many metres over the middle of the fire, looking down. */
function from(frame: LookFrame, high: number): void {
  const { camera } = frame;
  camera.aspect = 320 / 180;
  camera.far = 50_000;
  camera.position.set(340, high, 60);
  camera.up.set(0, 0, -1);
  camera.lookAt(340, 0, 60);
  camera.updateProjectionMatrix();
  camera.updateMatrixWorld();
}

describe('EdgeLine', () => {
  /** What:  the line runs round the burnt cells without a gap.
   *  Why:   a trainee would see an open line and think that the fire has no edge there.
   *  ELI18: The line goes round the fire. Each arc must begin where another arc ends. */
  it('EdgeLine closes round the fire when the fire lies inside the map', () => {
    // Arrange
    const ends = new Map<string, number>();
    // Act: not at a time at which the front stands exactly on the middle of a cell, where all its ends would fall together.
    const line = lineOf(lineFire(), NOW - 30);
    // Assert
    for (const arc of arcs(line)) for (const [x, y] of arc.ends) ends.set(`${x.toFixed(2)} ${y.toFixed(2)}`, (ends.get(`${x.toFixed(2)} ${y.toFixed(2)}`) ?? 0) + 1);
    expect([line.count > 40, [...ends.values()].every((n) => n === 2)]).toEqual([true, true]);
  });

  /** What:  the front of the line lies where the time of arrival is the shown time, also between two snapshots.
   *  Why:   the line would jump from cell to cell, or stand beside the fire that the map draws.
   *  ELI18: The fire moves 0.2 metres in a second. Fifty seconds ago the line was 10 metres back. */
  it('EdgeLine follows the shown time when it lies between two snapshots', () => {
    // Arrange: the front stands on the middle of column 14, at x = 100 + 14 x 20 m, and moves east at 0.2 m/s.
    const fire = lineFire();
    // Act
    const line = lineOf(fire, NOW - 50);
    // Assert
    const middle = arcs(line).filter((a) => Math.abs(a.y + 60) < 11);
    expect(Math.max(...middle.map((a) => a.x))).toBeCloseTo(370, 3);
  });

  /** What:  the rounded line stays within a third of a cell of the edge that the cells give, also for a ragged fire.
   *  Why:   a smooth line that leaves the simulated edge shows a fire that the simulation does not have (rule 2).
   *  ELI18: The line has round corners. It must stay close to the real edge of the cells. */
  it('EdgeLine moves the edge by less than a third of a cell when it rounds the corners (rule 2)', () => {
    // Arrange: arrival times without any order, so that all kinds of corners come up.
    const fire = lineFire();
    let seed = 7;
    for (let k = 0; k < fire.arrivalTime.length; k++) if (Number.isFinite(fire.arrivalTime[k]!)) fire.arrivalTime[k] = NOW - 2000 + ((seed = (seed * 48271) % 2147483647) % 4000);
    // Act
    const all = arcs(lineOf(fire, NOW - 500, NOW - 600));
    // Assert: the farthest place of an arc from its crossing is its middle.
    const moved = all.map(({ x, y, ends: [a, b] }) => Math.hypot((a[0] + b[0]) / 4 - x / 2, (a[1] + b[1]) / 4 - y / 2) / 20);
    expect([all.length > 100, Math.max(...moved) < 1 / 3]).toEqual([true, true]);
  });

  /** What:  the line gives the whole edge again when it takes the next snapshot.
   *  Why:   without it the line is there for the first snapshot only, and is gone as soon as the fire goes on.
   *  ELI18: The app sends the fire again and again. The line must be there each time. */
  it('EdgeLine gives the whole edge again when it takes the next snapshot of the same map', () => {
    // Arrange
    const fire = lineFire();
    const line = lineOf(fire, NOW - 30);
    // Act
    line.take(fire, arrivalTexture(fire, NOW).data, NOW - 60, NOW);
    line.at(NOW - 30);
    // Assert
    expect(arcs(line)).toEqual(arcs(lineOf(fire, NOW - 30)));
  });

  /** What:  the front is active, and the rear, which burnt out long ago, is not.
   *  Why:   a trainee would see a burning edge where the fire is out, or miss the part that still moves.
   *  ELI18: The line is bright where the fire burns. It is dark where the fire is out. */
  it('EdgeLine is active only at the front when the rear is burnt out', () => {
    // Arrange
    const fire = lineFire();
    // Act
    const all = arcs(lineOf(fire));
    // Assert
    const x = all.map((a) => a.x);
    const at = (value: number): Set<number> => new Set(all.filter((a) => a.x === value).map((a) => a.live));
    expect([at(Math.max(...x)), at(Math.min(...x))]).toEqual([new Set([1]), new Set([0])]);
  });

  /** What:  a front that crosses its cell slowly stays active after the flames in the cell are out.
   *  Why:   a slow flank would be drawn as out while the simulation still moves it on.
   *  ELI18: The fire goes slowly to the next cell. The cell behind it no longer burns. This edge is not out. */
  it('EdgeLine stays active when the front is still on its way to the next cell', () => {
    // Arrange: 20 m at 0.02 m/s take 1000 s; the front reached its last cell just now and that cell is already burnt out.
    const fire = lineFire({ ros: 0.02 });
    fire.burnState.forEach((s, k) => s === BurnState.Burning && (fire.burnState[k] = BurnState.BurntOut));
    // Act
    const all = arcs(lineOf(fire));
    // Assert
    const front = Math.max(...all.map((a) => a.x));
    expect(all.filter((a) => a.x === front).every((a) => a.live === 1)).toBe(true);
  });

  /** What:  a cell inside the fire that has not burnt keeps a line round it with some room.
   *  Why:   the line would shrink to a stray stroke inside the burnt ground, and nobody could tell what it means.
   *  ELI18: One cell did not burn. The line goes round it, so a person sees a small free place. */
  it('EdgeLine goes round a place when one cell inside the fire has not burnt', () => {
    // Arrange: the cell in column 10, row 12; its middle is at x = 300, y = -60.
    const fire = lineFire();
    const k = 12 * 24 + 10;
    fire.arrivalTime[k] = Infinity;
    fire.burnState[k] = BurnState.Unburnt;
    // Act
    const line = lineOf(fire);
    // Assert: 0.3 of a cell of 20 m to each side.
    const round = arcs(line).filter((a) => Math.hypot(a.x - 300, a.y + 60) < 15);
    expect([round.length, Math.max(...round.map((a) => a.x))]).toEqual([4, expect.closeTo(306, 3)]);
  });

  /** What:  towards rock or water the line stops at the border of the cell.
   *  Why:   it would run over ground that cannot burn, and show a fire that the simulation does not have.
   *  ELI18: The next cell is water. The line stops between the two cells. */
  it('EdgeLine stops half way when the next cell cannot burn (rule 2)', () => {
    // Arrange: the front reached column 14 long ago; column 15 is water.
    const fire = lineFire();
    for (let k = 0; k < fire.arrivalTime.length; k++) {
      if (k % 24 === 15) fire.burnState[k] = BurnState.NonFlammable;
      if (Number.isFinite(fire.arrivalTime[k]!)) fire.arrivalTime[k]! -= 1200;
    }
    // Act
    const line = lineOf(fire);
    // Assert
    const middle = arcs(line).filter((a) => Math.abs(a.y + 60) < 11);
    expect(Math.max(...middle.map((a) => a.x))).toBeCloseTo(390, 3);
  });
});

describe('EdgeLook', () => {
  /** What:  nothing is drawn when nothing has burnt.
   *  Why:   an old line could stay on the map after a new start.
   *  ELI18: There is no fire. There must be no line. */
  it('EdgeLook draws no line when nothing has burnt (rule 2)', () => {
    // Arrange
    const fire = lineFire();
    fire.arrivalTime.fill(Infinity);
    const v = frameOf({ fire });
    const look = new EdgeLook({});
    // Act
    look.march(v.frame);
    // Assert
    expect([look.compose.uniforms.uK1On!.value, v.drawn()]).toEqual([false, 0]);
  });

  /** What:  the line is drawn when there is a fire.
   *  Why:   the switch would do nothing, and the test above would still pass.
   *  ELI18: There is a fire. The look must draw its line. */
  it('EdgeLook draws the line when there is a fire', () => {
    // Arrange
    const v = frameOf();
    const look = new EdgeLook({});
    // Act
    look.march(v.frame);
    // Assert
    expect([look.compose.uniforms.uK1On!.value, v.drawn()]).toEqual([true, 1]);
  });

  /** What:  the part of the picture that is read for the line holds all of the line.
   *  Why:   the line would be cut off at a straight edge, and a part of the fire would be missing.
   *  ELI18: The computer looks for the line only in a part of the picture. The whole line must be in that part. */
  it('EdgeLook reads a part of the picture that holds the whole line when it is seen from above', () => {
    // Arrange: the eye 2000 m over the middle of the fire, looking down.
    const v = frameOf();
    const { camera } = v.frame;
    from(v.frame, 2000);
    const look = new EdgeLook({});
    // Act
    look.march(v.frame);
    // Assert
    const box = look.compose.uniforms.uK1Box!.value as THREE.Vector4;
    const outside = arcs(look.line).filter((a) => {
      const at = new THREE.Vector3(a.x, 0, -a.y).project(camera);
      const x = (at.x / 2 + 0.5) * 320;
      const y = (at.y / 2 + 0.5) * 180;
      return x < box.x + 9 || x > box.z - 9 || y < box.y + 9 || y > box.w - 9;
    });
    expect([outside.length, box.z - box.x < 320]).toEqual([0, true]);
  });

  /** What:  a fire that is small in the picture gets a ring, one that fills it gets none.
   *  Why:   from far away the markers cover the whole fire, and a trainee would not find it.
   *  ELI18: The fire is far away and small. A ring shows where it is. Near the fire there is no ring. */
  it('EdgeLook puts a ring round the fire only when it is small in the picture', () => {
    // Arrange: 300 m of fire from 20 km and from 400 m.
    const shown = [20_000, 400].map((high) => {
      const v = frameOf();
      from(v.frame, high);
      const look = new EdgeLook({});
      // Act
      look.march(v.frame);
      return (look.compose.uniforms.uK1Ring!.value as THREE.Vector4).w;
    });
    // Assert
    expect(shown).toEqual([1, 0]);
  });

  /** What:  no ring is drawn over a coloured layer.
   *  Why:   it would change colours that stand for numbers, away from the fire (rule 3).
   *  ELI18: The colours of a layer show numbers. The ring must not change them. */
  it('EdgeLook puts no ring round a small fire when a coloured layer is shown (rule 3)', () => {
    // Arrange
    const v = frameOf({ layers: { overlay: 'slope' } });
    from(v.frame, 20_000);
    const look = new EdgeLook({});
    // Act
    look.march(v.frame);
    // Assert
    expect((look.compose.uniforms.uK1Ring!.value as THREE.Vector4).w).toBe(0);
  });

  /** What:  while a coloured layer is shown, the look knows it and leaves out its glow.
   *  Why:   the glow would change colours of the layer beside the line, and a person would read a wrong number.
   *  ELI18: The colours of a layer show numbers. The line may lie on them, but its glow must not change them. */
  it('EdgeLook leaves out the glow when a coloured layer is shown (rule 3)', () => {
    // Arrange
    const v = frameOf({ layers: { overlay: 'slope' } });
    const look = new EdgeLook({});
    // Act
    look.march(v.frame);
    // Assert
    expect(look.compose.uniforms.uK1Layers!.value).toBe(true);
  });

  /** What:  drawing the line leaves each byte of the simulation's result as it was.
   *  Why:   a picture could change the fire (rule 1).
   *  ELI18: The look reads the result of the simulation. It must never write in it. */
  it('EdgeLook leaves the result of the simulation untouched when it draws (rule 1)', () => {
    // Arrange
    const v = frameOf();
    const before = fingerprint(v.snap);
    // Act
    new EdgeLook({}).march(v.frame);
    // Assert
    expect(fingerprint(v.snap)).toBe(before);
  });
});
