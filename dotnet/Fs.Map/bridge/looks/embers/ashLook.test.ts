/** H13 [falling ash]: what the look makes of the ash that the simulation computed. */
import { describe, expect, it } from 'vitest';
import * as THREE from 'three';
import { FuelType, type SimSnapshot } from '../../../../../src/core/types';
import type { SceneInside } from '../../air/sceneInside';
import type { LookFrame } from '../lookTypes';
import { fingerprint, lineFire } from '../testRun';
import { AshLook, ashCover, flakesShown } from './ashLook';

const N = 24;
/** A cell ahead of the front of lineFire, and its place. */
const AHEAD = 12 * N + 20;
const PLACE = new THREE.Vector3(100 + 20 * 20, -300 + 12 * 20, 30);

const snapOf = (time: number, ash: number | null): SimSnapshot => ({ time, fire: lineFire(), ...(ash === null ? {} : { layers: { ash: new Float32Array(N * N).fill(ash) } }) }) as unknown as SimSnapshot;

function setup() {
  const colour = (): THREE.IUniform => ({ value: new THREE.Color(1, 1, 1) });
  const view = { uCameraPlace: { value: PLACE.clone() }, uClock: { value: 0 }, uSunLight: colour(), uSkyLight: colour(), uLightExposure: { value: 1 } };
  const look = new AshLook(view);
  look.setOn(new Set(['h13']));
  const inside = { scene: new THREE.Scene(), snap: null, hf: null, sampler: null, fuel: null, u: {}, layers: { overlay: 'none' }, terrainLayer: null };
  const show = (snap: SimSnapshot, more: object = {}): void => {
    Object.assign(inside, { snap }, more);
    look.march({ inside: inside as unknown as SceneInside, camera: new THREE.PerspectiveCamera(), clock: 1, dt: 0.03, width: 320, height: 180, view, fields: { smoke: null } } as unknown as LookFrame);
  };
  return { look, show, on: () => look.compose.uniforms.uH13On!.value as number, cover: () => (look.compose.uniforms.uH13Ash!.value as THREE.DataTexture).image.data as Uint8Array };
}

describe('AshLook', () => {
  /** What:  a run without the computed ash draws nothing.
   *  Why:   the rule of this look: it may show only what the simulation computed.
   *  ELI18: The simulation did not compute ash. The map must not show ash. */
  it('AshLook draws nothing when the run has no computed ash (rule 2)', () => {
    // Arrange
    const it = setup();
    // Act
    it.show(snapOf(3600, null));
    // Assert
    expect([it.on(), it.look.falling]).toEqual([0, 0]);
  });

  /** What:  flakes fall at the eye after two pictures between which the ash there grew.
   *  Why:   the flakes would stay away for good, or fall where no ash comes down.
   *  ELI18: There is more ash on the ground than before. So ash falls now, and we see it. */
  it('AshLook lets flakes fall when the ash at the eye has grown since the picture before (H13)', () => {
    // Arrange
    const it = setup();
    it.show(snapOf(3540, 1));
    // Act
    it.show(snapOf(3600, 3));
    // Assert
    expect(it.look.falling).toBe(1);
  });

  /** What:  no flakes fall when the ash at the eye did not grow.
   *  Why:   it would rain ash for hours after the fire has passed.
   *  ELI18: No new ash comes down. So we see no flakes in the air. */
  it('AshLook shows no flakes when the ash at the eye does not grow (H13)', () => {
    // Arrange
    const it = setup();
    it.show(snapOf(3540, 3));
    // Act
    it.show(snapOf(3600, 3));
    // Assert
    expect(it.look.falling).toBe(0);
  });

  /** What:  no flakes fall in the calm picture, although the ash at the eye grows.
   *  Why:   a person who asked for less motion would still get thousands of moving dots.
   *  ELI18: The person wants a calm picture. So nothing moves in the air. */
  it('AshLook shows no flakes when the picture is calm (H13)', () => {
    // Arrange
    const it = setup();
    const calm = { motionQuery: { matches: true } };
    it.show(snapOf(3540, 1), calm);
    // Act
    it.show(snapOf(3600, 3), calm);
    // Assert
    expect(it.look.falling).toBe(0);
  });

  /** What:  the pale ground is off while a coloured layer is shown.
   *  Why:   the colours of a layer are numbers; ash over them gives a wrong number.
   *  ELI18: The colours of a layer have a meaning. The ash must not change them. */
  it('AshLook leaves the ground alone when a coloured layer is shown (rule 3)', () => {
    // Arrange
    const it = setup();
    // Act
    it.show(snapOf(3600, 50), { layers: { overlay: 'intensity' } });
    // Assert
    expect(it.on()).toBe(0);
  });

  /** What:  a cell of water gets no ash, the land beside it does.
   *  Why:   dams and creeks would turn grey like rock.
   *  ELI18: Ash sinks in water. The water keeps its colour. */
  it('AshLook keeps water clear when ash falls on it (H13)', () => {
    // Arrange
    const it = setup();
    const type = new Uint8Array(N * N).fill(FuelType.Water + 1);
    type[AHEAD] = FuelType.Water;
    // Act
    it.show(snapOf(3600, 50), { fuel: { type } });
    // Assert
    expect([it.cover()[AHEAD], it.cover()[AHEAD + 1]! > 60]).toEqual([0, true]);
  });

  /** What:  the snapshot is the same, byte for byte, after the look has read it.
   *  Why:   a look that changes the simulated values changes what the other panels show.
   *  ELI18: The look reads the numbers. It must not change them. */
  it('AshLook writes nothing to the snapshot when it reads it (rule 1)', () => {
    // Arrange
    const it = setup();
    const snap = snapOf(3600, 5);
    const before = fingerprint(snap);
    // Act
    it.show(snap);
    // Assert
    expect(fingerprint(snap)).toBe(before);
  });
});

describe('ashCover', () => {
  /** What:  50 g/m2 on open ground hides about half of it.
   *  Why:   the number comes from the size and density of the flakes; a slip by a factor of ten gives white ground or none.
   *  ELI18: A known weight of ash hides a known part of the ground. */
  it('ashCover hides about half of the ground when 50 g/m2 lie on it (H13)', () => {
    // Arrange
    const ash = 50;
    // Act
    const cover = ashCover(ash, false, false);
    // Assert
    expect(cover).toBeCloseTo(0.547, 2);
  });

  /** What:  the same ash shows less on burnt ground.
   *  Why:   the black that says where the fire was would turn grey.
   *  ELI18: The burnt ground must stay dark, so that we see where the fire was. */
  it('ashCover is smaller when the ground is burnt (H13)', () => {
    // Arrange
    const open = ashCover(50, false, false);
    // Act
    const burnt = ashCover(50, true, false);
    // Assert
    expect(burnt).toBeLessThan(0.5 * open);
  });
});

describe('flakesShown', () => {
  /** What:  no flakes are drawn when the eye is high above the ground.
   *  Why:   the simulation lifts ash to about 200 m; flakes around a far eye would say something else.
   *  ELI18: The ash stays near the ground. High up we see none. */
  it('flakesShown is zero when the eye is 250 m over the ground or higher (H13)', () => {
    // Arrange
    const rate = 5;
    // Act
    const shown = flakesShown(rate, 250);
    // Assert
    expect(shown).toBe(0);
  });
});
