/**
 * The placed plants of today's forest, as pictures that the shaders of this folder read: one point for each plant. The placement is
 * today's (src/render/vegetationPlacement.ts) and is not changed. A new snapshot rewrites one picture only, the one of the fire.
 */
import * as THREE from 'three';
import type { FireField, FuelMap } from '../../../../../src/core/types';
import type { SceneInside } from '../../air/sceneInside';
import { VegGroup, VEG_GROUP_COUNT, type VegInstances } from '../../../../../src/render/vegetationPlacement';
import { fuelOf } from '../ground/groundInside';
import { FIRE_VALUES, NEVER, plantFire } from './plantFire';
import { STORE_WIDTH } from './plantsGlsl';

export const isLow = (g: VegGroup): boolean => g === VegGroup.Heath || g === VegGroup.Understorey || g === VegGroup.Grass;

export class PlantStore {
  count = 0;
  /** East, north, ground, height for each plant. */
  places = new Float32Array(0);
  /** Width, two numbers of chance, kind. */
  shapes = new Float32Array(0);
  kinds = new Uint8Array(0);
  /** FIRE_VALUES for each plant (plantFire.ts). */
  fire = new Float32Array(0);
  reached = 0;
  /** The last arrival at a plant (s). */
  latest = -1e9;
  /** Counts the changes of the plants and of their fire. */
  serial = 0;
  fireSerial = 0;
  dataMs = 0;
  readonly u: Record<string, THREE.IUniform> = {};
  private textures: THREE.DataTexture[] = [];
  private from: { layer: unknown; serial: number } | null = null;
  private fireOf: FireField | null | undefined;
  private fuelOf: FuelMap | null = null;

  constructor() {
    for (const k of ['uPlantPlace', 'uPlantShape', 'uPlantColour', 'uPlantFacts', 'uPlantFire']) this.u[k] = { value: null };
  }

  /** Takes over new plants and a new fire. False while there are no plants. */
  update(inside: SceneInside): boolean {
    const layer = inside.vegetation;
    if (!layer) return false;
    const source = layer.crownSource();
    if (this.from?.layer !== layer || this.from.serial !== source.serial) {
      const sets = source.sets() as readonly VegInstances[];
      // Hidden trees say "none": keep the plants that are there, they are not drawn now.
      if (sets.length === 0 && this.from?.layer === layer) return this.count > 0;
      this.from = { layer, serial: source.serial };
      this.fill(sets);
    }
    const fire = inside.snap?.fire ?? null;
    const fuel = fuelOf(inside);
    if ((this.fireOf !== fire || this.fuelOf !== fuel) && this.count > 0) {
      this.fuelOf = fuel;
      const t0 = performance.now();
      this.fireOf = fire;
      this.reached = plantFire(fire, fuel, { count: this.count, stride: 4, places: this.places, shapes: this.shapes }, this.fire);
      this.latest = -1e9;
      for (let i = 0; i < this.count; i++) if (this.fire[i * FIRE_VALUES]! < NEVER) this.latest = Math.max(this.latest, this.fire[i * FIRE_VALUES]!);
      this.textures[4]!.needsUpdate = true;
      this.fireSerial++;
      this.dataMs = performance.now() - t0;
    }
    return this.count > 0;
  }

  private fill(sets: readonly VegInstances[]): void {
    this.count = sets.reduce((n, s) => n + s.count, 0);
    const rows = Math.max(1, Math.ceil(this.count / STORE_WIDTH));
    const n = rows * STORE_WIDTH;
    this.places = new Float32Array(n * 4);
    this.shapes = new Float32Array(n * 4);
    this.kinds = new Uint8Array(n);
    this.fire = new Float32Array(n * FIRE_VALUES);
    const colours = new Uint8Array(n * 4);
    const facts = new Uint8Array(n * 4);
    let i = 0;
    for (const s of sets) {
      if (s.group >= VEG_GROUP_COUNT) continue;
      for (let k = 0; k < s.count; k++, i++) {
        this.places.set([s.position[k * 3]!, s.position[k * 3 + 1]!, s.position[k * 3 + 2]!, s.size[k * 2]!], i * 4);
        this.shapes.set([s.size[k * 2 + 1]!, s.rand[k * 2]!, s.rand[k * 2 + 1]!, s.group], i * 4);
        this.kinds[i] = s.group;
        colours.set(s.tint.subarray(k * 4, k * 4 + 4), i * 4);
        facts.set([s.info[k * 4 + 2]!, s.info[k * 4 + 3]!, s.aux[k * 4 + 1]!, s.aux[k * 4 + 2]!], i * 4);
      }
    }
    for (const t of this.textures) t.dispose();
    const make = (data: Float32Array<ArrayBuffer> | Uint8Array<ArrayBuffer>): THREE.DataTexture => {
      const t = new THREE.DataTexture(data, STORE_WIDTH, rows, THREE.RGBAFormat, data instanceof Float32Array ? THREE.FloatType : THREE.UnsignedByteType);
      t.minFilter = t.magFilter = THREE.NearestFilter;
      t.unpackAlignment = 1;
      t.needsUpdate = true;
      return t;
    };
    this.textures = [make(this.places), make(this.shapes), make(colours), make(facts), make(this.fire)];
    ['uPlantPlace', 'uPlantShape', 'uPlantColour', 'uPlantFacts', 'uPlantFire'].forEach((name, k) => (this.u[name]!.value = this.textures[k]!));
    this.fireOf = undefined;
    this.serial++;
  }

  dispose(): void {
    for (const t of this.textures) t.dispose();
    this.textures = [];
  }
}
