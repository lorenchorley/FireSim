import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import type { SimSnapshot } from '../../../../../src/core/types';
import { BurnState } from '../../../../../src/core/types';
import type { SceneInside } from '../../air/sceneInside';
import type { LookId } from '../looks';
import { fingerprint, lineFire } from '../testRun';
import { eyeFor, frontOf, JOINED, nextPlace, type Front } from './frontFlight';
import { FASTEST, HANDS_OFF_S, HelicopterLook } from './helicopterLook';

/** A flat map with a fire that runs to the east, and the camera of the map without a browser. */
function stage(more: { lessMotion?: boolean; burns?: boolean; mode?: string } = {}) {
  const fire = lineFire();
  if (more.burns === false) fire.burnState.fill(BurnState.Unburnt);
  const snap = { time: 3600, fire, stats: { weather: { windDir10: 270 } } } as unknown as SimSnapshot;
  const on = new Map<string, () => void>();
  const rig = {
    camera: new THREE.PerspectiveCamera(), flying: false, mode: more.mode ?? 'orbit',
    controls: { target: new THREE.Vector3(300, 0, 100), addEventListener: (t: string, f: () => void) => void on.set(t, f), removeEventListener: () => undefined },
  }; // prettier-ignore
  rig.camera.position.set(0, 4000, 6000);
  const inside = { rig, snap, hf: { vex: 1, heightAt: () => 0, worldHeightAt: () => 0 }, motionQuery: { matches: !!more.lessMotion }, dirty: false } as unknown as SceneInside;
  const look = new HelicopterLook(inside);
  let now = 1000;
  const fly = (seconds: number): void => {
    for (const end = now + seconds * 1000; now < end; now += 50) look.step(now);
  };
  look.setOn(new Set<LookId>(['j18']));
  return { look, rig, snap, fly, hand: (what: 'start' | 'end') => on.get(what)!(), eye: () => rig.camera.position.toArray() };
}

describe('frontOf', () => {
  /** What:  every place of the way burns and lies beside ground that has not burnt.
   *  Why:   the flight would show a place where the simulation has no front (rule 2).
   *  ELI18: The way goes along the fire. Each point of the way must be at the burning edge. */
  it('frontOf stays at the burning edge when a fire runs to the east (rule 2)', () => {
    // Arrange
    const fire = lineFire();
    const { x0, y0, cellSize, nx } = fire.grid;
    const burning = [...fire.burnState.keys()].filter((k) => fire.burnState[k] === BurnState.Burning).map((k) => [x0 + (k % nx) * cellSize, y0 + Math.floor(k / nx) * cellSize] as const);
    // Act
    const places = frontOf(fire)!.places;
    // Assert
    expect(places.every((p) => burning.some((b) => Math.hypot(b[0] - p[0], b[1] - p[1]) <= 1.5 * cellSize))).toBe(true);
  });

  /** What:  there is no way when nothing burns.
   *  Why:   the camera would fly to a fire that is out.
   *  ELI18: Nothing burns. There is nothing to fly along. */
  it('frontOf gives nothing when no cell burns', () => {
    // Arrange
    const fire = lineFire();
    fire.burnState.fill(BurnState.BurntOut);
    // Act
    const front = frontOf(fire);
    // Assert
    expect(front).toBeNull();
  });

  /** A long fire that burns only at its west end (20 m cells, 5 rows) and, in one row, at its east end. */
  const twoEnds = () => {
    const fire = lineFire({ n: 48, reached: 46, out: 47 });
    const { nx, x0, cellSize } = fire.grid;
    for (let k = 0; k < fire.burnState.length; k++) if (fire.burnState[k] === BurnState.BurntOut && k % nx < 4) fire.burnState[k] = BurnState.Burning;
    const east = 24 * nx + 46;
    fire.burnState[east] = BurnState.Burning;
    return { fire, eastOf: x0 + 46 * cellSize, northOf: fire.grid.y0 + 24 * cellSize };
  };

  /** What:  burning places that are far apart do not become one way.
   *  Why:   the flight would rest over ground that is out, with no fire in the picture.
   *  ELI18: The fire burns at two far ends. The way must stay at one end. It must not cross the black ground. */
  it('frontOf keeps the places of one way together when two ends of a fire burn', () => {
    // Arrange
    const { fire } = twoEnds();
    // Act
    const places = frontOf(fire)!.places;
    // Assert
    expect(places.every((p, i) => i === 0 || Math.hypot(p[0] - places[i - 1]![0], p[1] - places[i - 1]![1]) <= JOINED)).toBe(true);
  });

  /** What:  the way is the burning end where the flight is, also when the other end is longer.
   *  Why:   the helicopter would fly to and fro between two fronts at each new snapshot.
   *  ELI18: The camera is at one fire. It must stay there while this fire burns. */
  it('frontOf gives the end where the flight is when the other end is longer', () => {
    // Arrange
    const { fire, eastOf, northOf } = twoEnds();
    // Act
    const places = frontOf(fire, [eastOf, northOf])!.places;
    // Assert
    expect(places).toEqual([[eastOf, northOf]]);
  });
});

describe('nextPlace', () => {
  const front: Front = { closed: false, places: [[0, 0], [100, 0], [200, 0], [300, 0]] }; // prettier-ignore

  /** What:  the next place lies the asked distance farther along the front.
   *  Why:   the flight would be too fast to see anything, or stand still.
   *  ELI18: The camera moves a fixed distance. The next point must be that far away. */
  it('nextPlace goes the asked distance along the front when there is room', () => {
    // Arrange
    const now = [0, 10] as const;
    // Act
    const next = nextPlace(front, now, 1, 150);
    // Assert
    expect(next).toEqual({ place: [150, 0], way: 1 });
  });

  /** What:  at the end of the front the flight turns round.
   *  Why:   it would stay at the end for good.
   *  ELI18: The front has an end. There the camera flies back. */
  it('nextPlace turns round when the end of the front is reached', () => {
    // Arrange
    const now = [300, 0] as const;
    // Act
    const next = nextPlace(front, now, 1, 150);
    // Assert
    expect(next).toEqual({ place: [150, 0], way: -1 });
  });

  /** What:  the flight does not stop between two places that are farther apart than a leg.
   *  Why:   the camera would rest over ground where nothing burns.
   *  ELI18: There is a gap in the fire. The camera must fly over the gap and stop on the other side. */
  it('nextPlace crosses a gap in one leg when the gap is longer than a leg', () => {
    // Arrange
    const gap: Front = { closed: false, places: [[0, 0], [250, 0], [300, 0]] }; // prettier-ignore
    // Act
    const next = nextPlace(gap, [0, 0], 1, 150);
    // Assert
    expect(next).toEqual({ place: [250, 0], way: 1 });
  });
});

describe('eyeFor', () => {
  /** What:  a cliff between the eye and the front lifts the eye until it sees over it.
   *  Why:   in this cliff country the picture would show rock in place of the fire.
   *  ELI18: A wall stands before the fire. The camera must go up and look over the wall. */
  it('eyeFor sees over a wall when one stands before the front', () => {
    // Arrange
    const wall = (x: number): number => (x < -100 && x > -140 ? 300 : 0);
    // Act
    const eye = eyeFor([0, 0], 270, wall);
    // Assert
    expect((eye.z * 120) / 300).toBeGreaterThan(300);
  });
});

describe('HelicopterLook', () => {
  /** What:  the flight brings the eye over the front.
   *  Why:   the view would open and nothing would happen.
   *  ELI18: The person opens the view. The camera must fly to the fire. */
  it('HelicopterLook comes near the front when the view is opened', () => {
    // Arrange
    const v = stage();
    // Act
    v.fly(6);
    // Assert
    expect(v.rig.camera.position.distanceTo(v.rig.controls.target)).toBeLessThan(500);
  });

  /** What:  the camera stands still for more than 0.35 seconds after each leg.
   *  Why:   the map places its trees only when the camera rests: without a rest the flight would leave the forest behind.
   *  ELI18: The map needs a short stop to put the trees in place. The flight must give it this stop. */
  it('HelicopterLook rests when a leg is done', () => {
    // Arrange
    const v = stage();
    v.fly(5.2);
    const before = v.eye();
    // Act
    v.fly(0.4);
    // Assert
    expect(v.eye()).toEqual(before);
  });

  /** What:  a hand on the map stops the flight.
   *  Why:   the map would pull the view away from a person who looks at something.
   *  ELI18: The person moves the map by hand. The flight must wait. */
  it('HelicopterLook leaves the camera alone when a hand has moved the map', () => {
    // Arrange
    const v = stage();
    v.fly(2);
    v.hand('start');
    v.hand('end');
    const before = v.eye();
    // Act
    v.fly(HANDS_OFF_S - 1);
    // Assert
    expect(v.eye()).toEqual(before);
  });

  /** What:  the flight goes on some time after the hand has left the map.
   *  Why:   one touch would end the flight, and the key says that it goes on.
   *  ELI18: The person lets go of the map. After ten seconds the camera flies again. */
  it('HelicopterLook goes on when the hand has been away for a while', () => {
    // Arrange
    const v = stage();
    v.hand('start');
    v.hand('end');
    const before = v.eye();
    // Act
    v.fly(HANDS_OFF_S + 2);
    // Assert
    expect(v.eye()).not.toEqual(before);
  });

  /** What:  with "less motion" the view goes to one place and stays there.
   *  Why:   a moving view makes some people sick, and they have said so in their system.
   *  ELI18: Some people ask for less motion. For them the camera must not fly. */
  it('HelicopterLook stands still over the front when less motion is asked for', () => {
    // Arrange
    const v = stage({ lessMotion: true });
    v.fly(0.2);
    const before = v.eye();
    // Act
    v.fly(30);
    // Assert
    expect(v.eye()).toEqual(before);
  });

  /** What:  when the wind turns, the eye goes slowly to the other side.
   *  Why:   it would rush through smoke and flames to the new side, and make people sick.
   *  ELI18: The wind changes. The helicopter must fly to the other side of the fire. It must not fly too fast. */
  it('HelicopterLook does not go faster than its limit when the wind has turned (J17)', () => {
    // Arrange
    const v = stage();
    v.fly(5.2);
    (v.snap.stats as unknown as { weather: { windDir10: number } }).weather.windDir10 = 90;
    let before = v.rig.camera.position.clone();
    let fastest = 0;
    // Act
    for (let i = 0; i < 400; i++) {
      v.fly(0.1);
      fastest = Math.max(fastest, v.rig.camera.position.distanceTo(before) / 0.1);
      before = v.rig.camera.position.clone();
    }
    // Assert
    expect(fastest).toBeLessThan(FASTEST * 1.05);
  });

  /** What:  the camera stays where it is when nothing burns.
   *  Why:   the view would jump to a place without a fire.
   *  ELI18: There is no fire. The camera must not move. */
  it('HelicopterLook does not move the camera when nothing burns', () => {
    // Arrange
    const v = stage({ burns: false });
    const before = v.eye();
    // Act
    v.fly(5);
    // Assert
    expect(v.eye()).toEqual(before);
  });

  /** What:  the snapshot is the same before and after the flight.
   *  Why:   a view could change the simulated fire (rule 1).
   *  ELI18: The camera only looks at the fire. It must not change it. */
  it('HelicopterLook leaves the result of the simulation untouched when it flies (rule 1)', () => {
    // Arrange
    const v = stage();
    const before = fingerprint(v.snap);
    // Act
    v.fly(40);
    // Assert
    expect(fingerprint(v.snap)).toBe(before);
  });
});
