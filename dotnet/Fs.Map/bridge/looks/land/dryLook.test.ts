/** H15 [leaves that dry before the fire]: what the look makes of the share of leaf water that the simulation says is gone. */
import { describe, expect, it } from 'vitest';
import * as THREE from 'three';
import type { SimSnapshot } from '../../../../../src/core/types';
import type { LookFrame } from '../lookTypes';
import { fingerprint, lineFire } from '../testRun';
import { DryLook } from './dryLook';

const N = 24;

function shown(layers: Record<string, Float32Array> | undefined, overlay = 'none') {
  const look = new DryLook();
  const snap = { time: 3600, fire: lineFire(), layers } as unknown as SimSnapshot;
  const before = fingerprint(snap);
  look.march({ inside: { snap, layers: { overlay }, terrainLayer: null } } as unknown as LookFrame);
  const { uH15Dry, uH15Box, uH15On } = look.compose.uniforms;
  return { on: uH15On!.value as number, data: (uH15Dry!.value as THREE.DataTexture).image.data as Uint8Array, box: uH15Box!.value as THREE.Vector4, same: fingerprint(snap) === before };
}

const dryAt = (k: number, share: number): Record<string, Float32Array> => {
  const leafBrown = new Float32Array(N * N);
  leafBrown[k] = share;
  return { leafBrown };
};

describe('DryLook', () => {
  /** What:  a run without the computed drying changes nothing in the picture.
   *  Why:   the rule of this look: it may show only what the simulation computed.
   *  ELI18: The simulation did not compute dry leaves. The leaves must stay green. */
  it('DryLook draws nothing when the run has no computed drying (rule 2)', () => {
    // Arrange
    const layers = { ignitionProb: new Float32Array(N * N) };
    // Act
    const s = shown(layers);
    // Assert
    expect(s.on).toBe(0);
  });

  /** What:  the picture holds the share of the one dry cell, and zero elsewhere.
   *  Why:   a shifted or wrong value turns green trees brown at the wrong place.
   *  ELI18: One place is dry. Only that place turns brown. */
  it('DryLook gives each cell its own share when the simulation computed it (H15)', () => {
    // Arrange
    const k = 9 * N + 16;
    // Act
    const s = shown(dryAt(k, 0.6));
    // Assert
    expect([s.on, s.data[k], s.data.reduce((a, b) => a + b, 0)]).toEqual([1, 153, 153]);
  });

  /** What:  the middle of a cell on the map is the middle of its point in the picture.
   *  Why:   the grid gives the middle of its first cell; taken as its edge, all is half a cell off.
   *  ELI18: The brown colour must lie on the cell that is dry, not beside it. */
  it('DryLook puts a cell at its place when the shader reads it (H15)', () => {
    // Arrange
    const [i, j] = [16, 9];
    // Act
    const { box } = shown(dryAt(0, 1));
    // Assert
    expect([(100 + i * 20 - box.x) * box.z * N, (-300 + j * 20 - box.y) * box.w * N].map((v) => Number(v.toFixed(6)))).toEqual([i + 0.5, j + 0.5]);
  });

  /** What:  the look is off while a coloured layer is shown.
   *  Why:   green is a value in some keys; brown in its place is a wrong value.
   *  ELI18: The colours of a layer have a meaning. This look must not change them. */
  it('DryLook is off when a coloured layer is shown (rule 3)', () => {
    // Arrange
    const layers = dryAt(5, 1);
    // Act
    const s = shown(layers, 'fuelType');
    // Assert
    expect(s.on).toBe(0);
  });

  /** What:  the snapshot is the same, byte for byte, after the look has read it.
   *  Why:   a look that changes the simulated values changes what the other panels show.
   *  ELI18: The look reads the numbers. It must not change them. */
  it('DryLook writes nothing to the snapshot when it reads it (rule 1)', () => {
    // Arrange
    const layers = dryAt(5, 1);
    // Act
    const s = shown(layers);
    // Assert
    expect(s.same).toBe(true);
  });
});
