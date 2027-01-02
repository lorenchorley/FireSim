/**
 * The placed plants of today's forest, as pictures that the shaders of this folder read: one point for each plant. The placement is
 * today's (src/render/vegetationPlacement.ts) and is not changed. A new snapshot rewrites one picture only, the one of the fire.
 * PlantTable is the part that the plants near the eye (undergrowth.ts) use as well.
 */
import * as THREE from 'three';
import type { FireField, FuelMap } from '../../../../../src/core/types';
import type { SceneInside } from '../../air/sceneInside';
import { VegGroup, VEG_GROUP_COUNT, type VegInstances } from '../../../../../src/render/vegetationPlacement';
import { fuelOf } from '../ground/groundInside';
import { FIRE_VALUES, NEVER, plantFire } from './plantFire';
import { STORE_WIDTH } from './plantsGlsl';

export const isLow = (g: VegGroup): boolean => g === VegGroup.Heath || g === VegGroup.Understorey || g === VegGroup.Grass;
const PICTURES = ['uPlantPlace', 'uPlantShape', 'uPlantColour', 'uPlantFacts', 'uPlantFire'] as const;

export class PlantTable {
  count = 0;
  /** East, north, ground, height for each plant. */
  places = new Float32Array(0);
  /** Width, two numbers of chance, kind. */
  shapes = new Float32Array(0);
  /** Colour of the leaves (sRGB), bark class. */
  colours = new Uint8Array(0);
  /** Cover, years since the last fire times 8, and two more: slope for trees, how far it is seen for the undergrowth. */
  facts = new Uint8Array(0);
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
  private fireOf: FireField | null | undefined;
  private fuelOf: FuelMap | null = null;

  constructor() {
    for (const k of PICTURES) this.u[k] = { value: null };
  }

  /** Room for this many plants; the values are not kept. */
  protected room(count: number): void {
    const rows = Math.max(1, Math.ceil(count / STORE_WIDTH));
    const n = rows * STORE_WIDTH;
    if (n === this.kinds.length) return;
    this.places = new Float32Array(n * 4);
    this.shapes = new Float32Array(n * 4);
    this.kinds = new Uint8Array(n);
    this.fire = new Float32Array(n * FIRE_VALUES);
    this.colours = new Uint8Array(n * 4);
    this.facts = new Uint8Array(n * 4);
    for (const t of this.textures) t.dispose();
    this.textures = [this.places, this.shapes, this.colours, this.facts, this.fire].map((data) => {
      const t = new THREE.DataTexture(data as Uint8Array<ArrayBuffer>, STORE_WIDTH, rows, THREE.RGBAFormat, data instanceof Float32Array ? THREE.FloatType : THREE.UnsignedByteType);
      t.minFilter = t.magFilter = THREE.NearestFilter;
      t.unpackAlignment = 1;
      return t;
    });
    PICTURES.forEach((name, k) => (this.u[name]!.value = this.textures[k]!));
  }

  /** The arrays have new plants: for the graphics card, and to be asked again what the fire did. */
  protected changed(): void {
    for (const t of this.textures) t.needsUpdate = true;
    this.fireOf = undefined;
    this.serial++;
  }

  protected coloured(): void {
    this.textures[2]!.needsUpdate = true;
  }

  protected shaped(): void {
    this.textures[1]!.needsUpdate = true;
  }

  /** What the fire of the shown snapshot has done to each plant. */
  protected burn(inside: SceneInside): void {
    const fire = inside.snap?.fire ?? null;
    const fuel = fuelOf(inside);
    if ((this.fireOf === fire && this.fuelOf === fuel) || this.count === 0) return;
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

  dispose(): void {
    for (const t of this.textures) t.dispose();
    this.textures = [];
  }
}

export class PlantStore extends PlantTable {
  private from: { layer: unknown; serial: number } | null = null;
  private own = new Uint8Array(0);
  private ownWidths = new Float32Array(0);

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
    this.burn(inside);
    return this.count > 0;
  }

  private fill(sets: readonly VegInstances[]): void {
    this.count = sets.reduce((n, s) => n + s.count, 0);
    this.room(this.count);
    let i = 0;
    for (const s of sets) {
      if (s.group >= VEG_GROUP_COUNT) continue;
      for (let k = 0; k < s.count; k++, i++) {
        this.places.set([s.position[k * 3]!, s.position[k * 3 + 1]!, s.position[k * 3 + 2]!, s.size[k * 2]!], i * 4);
        this.shapes.set([s.size[k * 2 + 1]!, s.rand[k * 2]!, s.rand[k * 2 + 1]!, s.group], i * 4);
        this.kinds[i] = s.group;
        this.colours.set(s.tint.subarray(k * 4, k * 4 + 4), i * 4);
        this.facts.set([s.info[k * 4 + 2]!, s.info[k * 4 + 3]!, s.aux[k * 4 + 1]!, s.aux[k * 4 + 2]!], i * 4);
      }
    }
    this.own = this.colours.slice();
    this.ownWidths = Float32Array.from({ length: this.count }, (_, k) => this.shapes[k * 4]!);
    this.changed();
  }

  /** New widths (m), each time from those of today's placement; null: today's. */
  widen(change: ((plant: number, width: number) => number) | null): void {
    for (let i = 0; i < this.count; i++) this.shapes[i * 4] = change ? change(i, this.ownWidths[i]!) : this.ownWidths[i]!;
    this.shaped();
  }

  /** New colours for the leaves, each time from those of today's placement; null: today's. `change` gets the plant and its place in the list. */
  recolour(change: ((plant: number, out: Uint8Array, at: number) => void) | null): void {
    this.colours.set(this.own);
    if (change) for (let i = 0; i < this.count; i++) change(i, this.colours, i * 4);
    this.coloured();
  }
}
