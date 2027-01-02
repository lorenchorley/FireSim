/**
 * A field that the simulation computed for a look (`layers` of a snapshot, one number for each fire cell), as a picture with
 * values from 0 to 1 for the one pass. H13 [falling ash] and H15 [leaves that dry] use it. It reads the snapshot, never writes to it.
 */
import * as THREE from 'three';
import type { FireField, SimSnapshot } from '../../../../src/core/types';

/** The fields of dotnet/Fs.Solver/Derived. A run that was started without the look does not have them. */
export const ASH_LAYER = 'ash';
export const LEAF_LAYER = 'leafBrown';

/** The values of one field, or null when the run does not compute it. */
export function layerOf(snap: SimSnapshot | null, name: string): Float32Array | null {
  const values = snap?.layers?.[name];
  return values && values.length === snap.fire.grid.nx * snap.fire.grid.ny ? values : null;
}

/** Reading a field at a place, for the shaders: 0 outside the map. */
export const SIM_LAYER_GLSL = /* glsl */ `
float simLayer(sampler2D values, vec4 box, vec2 place) {
  vec2 at = (place - box.xy) * box.zw;
  if (at.x < 0.0 || at.y < 0.0 || at.x > 1.0 || at.y > 1.0) return 0.0;
  return textureLod(values, at, 0.0).r;
}
float simHash(vec2 i) { vec2 q = fract(mod(i, 251.0) * vec2(0.1031, 0.1030)); q += dot(q, q.yx + 33.33); return fract((q.x + q.y) * q.x); }
float simNoise(vec2 p) { vec2 i = floor(p), f = p - i, u = f * f * (3.0 - 2.0 * f); return mix(mix(simHash(i), simHash(i + vec2(1, 0)), u.x), mix(simHash(i + vec2(0, 1)), simHash(i + vec2(1, 1)), u.x), u.y); }
`;

export class SimLayer {
  /** West and south edge of the map (m), and one over its width and its height. */
  readonly box = new THREE.Vector4(0, 0, 1, 1);
  readonly texture: THREE.IUniform<THREE.DataTexture> = { value: picture(new Uint8Array(1), 1, 1) };

  /** `share`: the value of a cell, 0 to 1. */
  fill(fire: FireField, share: (k: number) => number): void {
    const { nx, ny, cellSize: h, x0, y0 } = fire.grid;
    const data = new Uint8Array(nx * ny);
    for (let k = 0; k < data.length; k++) data[k] = Math.round(255 * Math.min(1, Math.max(0, share(k))));
    // x0, y0 is the middle of the first cell.
    this.box.set(x0 - h / 2, y0 - h / 2, 1 / (nx * h), 1 / (ny * h));
    this.texture.value.dispose();
    this.texture.value = picture(data, nx, ny);
  }

  dispose(): void {
    this.texture.value.dispose();
  }
}

function picture(data: Uint8Array<ArrayBuffer>, w: number, h: number): THREE.DataTexture {
  const t = new THREE.DataTexture(data, w, h, THREE.RedFormat, THREE.UnsignedByteType);
  t.minFilter = t.magFilter = THREE.LinearFilter;
  t.unpackAlignment = 1;
  t.needsUpdate = true;
  return t;
}
