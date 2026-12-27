/**
 * What the ground of G17 and the rock of H16 read, as two small pictures with one point for each cell: what grows there, from the
 * fuel map, and which simulated fire burns at the foot of a wall. The functions are pure and write to neither.
 */
import * as THREE from 'three';
import { FuelType, type FireField, type FuelMap, type SimSnapshot } from '../../../../../src/core/types';
import type { SceneInside } from '../../air/sceneInside';
import { fuelOf } from '../ground/groundInside';
import type { LookId } from '../looks';
import type { DampMap } from './country';

/** Forest floor, grass, damp: how much of each lies in a kind of vegetation (0 to 1). The shares are decoration, the kind is data. */
const FLOOR: Record<FuelType, readonly [number, number, number]> = {
  [FuelType.NonFuel]: [0, 0, 0], [FuelType.Water]: [0, 0, 0], [FuelType.Urban]: [0, 0, 0],
  [FuelType.Grassland]: [0, 1, 0], [FuelType.GrassyWoodland]: [0.35, 0.75, 0],
  [FuelType.DryForestShrubby]: [0.85, 0.15, 0], [FuelType.DryForestGrassy]: [0.6, 0.5, 0],
  [FuelType.WetForest]: [0.95, 0.1, 0.55], [FuelType.Rainforest]: [0.9, 0, 0.9],
  [FuelType.Heath]: [0.4, 0.2, 0], [FuelType.AlpineHeathGrass]: [0.2, 0.7, 0.1],
  [FuelType.SnowGumWoodland]: [0.45, 0.6, 0], [FuelType.PinePlantation]: [1, 0, 0],
}; // prettier-ignore

/** For each cell: forest floor, grass, how dry the grass is, damp (0 to 255 for 0 to 1). `damp`: that of country.ts (J15) in place of the usual one. */
export function landKinds(fuel: FuelMap, damp: ArrayLike<number> | null = null): Uint8Array<ArrayBuffer> {
  const n = fuel.grid.nx * fuel.grid.ny;
  const out = new Uint8Array(n * 4);
  for (let k = 0; k < n; k++) {
    const [floor, grass, usual] = FLOOR[fuel.type[k]! as FuelType] ?? [0, 0, 0];
    out[k * 4] = 255 * floor;
    out[k * 4 + 1] = 255 * grass;
    out[k * 4 + 2] = 255 * Math.min(1, Math.max(0, fuel.curing[k]! / 100));
    out[k * 4 + 3] = 255 * (damp ? damp[k]! : usual);
  }
  return out;
}

/** How far a fire marks the wall above it: cells of the grid to the side, and heights of its flames (soot goes higher than flames). */
const SIDE = 2;
const SOOT = 2.2;

/**
 * For each cell the burnt cell nearby, no higher than itself, that marks it most (high soot, short way): height of its ground, height that the soot
 * reaches, arrival, flame height. The last is 0 where there is none; the third is then 1 when a cell with a fire is at most two cells
 * away, so that the shader can leave out all other places at once. `height` is the ground (m).
 */
export function cliffFire(fire: FireField, time: number, height: (x: number, y: number) => number): Float32Array<ArrayBuffer> {
  const { nx, ny, x0, y0, cellSize } = fire.grid;
  const out = new Float32Array(nx * ny * 4);
  const ground = new Float32Array(nx * ny);
  const most = new Float32Array(nx * ny).fill(-Infinity);
  for (let j = 0; j < ny; j++) for (let i = 0; i < nx; i++) ground[j * nx + i] = height(x0 + i * cellSize, y0 + j * cellSize);
  for (let j = 0; j < ny; j++) {
    for (let i = 0; i < nx; i++) {
      const from = j * nx + i;
      if (!(fire.arrivalTime[from]! <= time) || !(fire.flameHeight[from]! > 0)) continue;
      const reach = ground[from]! + SOOT * fire.flameHeight[from]!;
      for (let b = Math.max(0, j - SIDE); b <= Math.min(ny - 1, j + SIDE); b++) {
        for (let a = Math.max(0, i - SIDE); a <= Math.min(nx - 1, i + SIDE); a++) {
          const k = b * nx + a;
          const mark = reach - cellSize * Math.hypot(a - i, b - j);
          if (ground[k]! < ground[from]! - 1 || mark <= most[k]!) continue;
          most[k] = mark;
          out[k * 4] = ground[from]!;
          out[k * 4 + 1] = reach;
          out[k * 4 + 2] = fire.arrivalTime[from]!;
          out[k * 4 + 3] = fire.flameHeight[from]!;
        }
      }
    }
  }
  for (let j = 0; j < ny; j++) {
    for (let i = 0; i < nx; i++) {
      if (!(out[(j * nx + i) * 4 + 3]! > 0)) continue;
      for (let b = Math.max(0, j - 2); b <= Math.min(ny - 1, j + 2); b++) for (let a = Math.max(0, i - 2); a <= Math.min(nx - 1, i + 2); a++) if (out[(b * nx + a) * 4 + 3] === 0) out[(b * nx + a) * 4 + 2] = 1;
    }
  }
  return out;
}

export class RealGround {
  readonly u: Record<string, THREE.IUniform> = { uLand: { value: picture(new Uint8Array(4), 1, 1) }, uCliff: { value: picture(new Float32Array(4), 1, 1) }, uRealOn: { value: 0 }, uCliffOn: { value: 0 }, uGreenOn: { value: 0 } };
  private fuel: FuelMap | null = null;
  private snap: SimSnapshot | null = null;
  /** Which damp the picture of the land has; -1: the usual one. */
  private dampOf = -1;

  constructor(private readonly damp: DampMap) {}

  setOn(on: ReadonlySet<LookId>): void {
    this.u.uRealOn!.value = on.has('g17') ? 1 : 0;
    this.u.uCliffOn!.value = on.has('h16') ? 1 : 0;
    this.u.uGreenOn!.value = on.has('j15') ? 1 : 0;
  }

  /** Reads the fuel map of a new scenario and the fire of a new snapshot, only for the look that needs it. */
  fill(inside: SceneInside, snap: SimSnapshot): void {
    const fuel = fuelOf(inside);
    const green = this.u.uGreenOn!.value === 1;
    if (green && fuel?.type) this.damp.update(fuel, snap.moisture ?? null);
    const damp = green ? this.damp.serial : -1;
    if ((this.u.uRealOn!.value || green) && fuel?.type && (fuel !== this.fuel || damp !== this.dampOf)) {
      this.fuel = fuel;
      this.dampOf = damp;
      this.set('uLand', landKinds(fuel, green ? this.damp.cells : null), fuel.grid.nx, fuel.grid.ny);
    }
    if (this.u.uCliffOn!.value && inside.hf && snap !== this.snap) {
      this.snap = snap;
      const hf = inside.hf;
      this.set('uCliff', cliffFire(snap.fire, snap.time, (x, y) => hf.heightAt(x, y)), snap.fire.grid.nx, snap.fire.grid.ny);
    }
  }

  private set(name: 'uLand' | 'uCliff', data: Uint8Array<ArrayBuffer> | Float32Array<ArrayBuffer>, w: number, h: number): void {
    (this.u[name]!.value as THREE.Texture).dispose();
    this.u[name]!.value = picture(data, w, h);
  }

  dispose(): void {
    for (const name of ['uLand', 'uCliff']) (this.u[name]!.value as THREE.Texture).dispose();
  }
}

function picture(data: Uint8Array<ArrayBuffer> | Float32Array<ArrayBuffer>, w: number, h: number): THREE.DataTexture {
  const exact = data instanceof Float32Array;
  const t = new THREE.DataTexture(data, w, h, THREE.RGBAFormat, exact ? THREE.FloatType : THREE.UnsignedByteType);
  t.minFilter = t.magFilter = exact ? THREE.NearestFilter : THREE.LinearFilter;
  t.unpackAlignment = 1;
  t.needsUpdate = true;
  return t;
}
