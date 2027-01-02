/**
 * Small shrubs on the ledges and in the cracks of a wall, where the photo shows plants. The meshes, the shader and the rule of the
 * fire are those of the land's low plants (bridge/looks/land), taken by import: a shrub that the simulated fire reaches burns and
 * turns black as they do, and one that it does not reach stays green. They do not sway.
 * Away from the eye a shrub is a few flat pieces (leaves and three stems); only the nearest have the land's whole mesh.
 */
import * as THREE from 'three';
import { LEAF_TILES, LeafTile } from '../../../../src/render/treeTextures';
import { VegGroup } from '../../../../src/render/vegetationPlacement';
import type { SceneInside } from '../air/sceneInside';
import { lightOf } from '../looks/land/landInside';
import { MODELS, modelIndex } from '../looks/land/plantModels';
import { geometryOf, todaySheet, withPlants } from '../looks/land/plantParts';
import { PLANT_FRAG, PLANT_VERT } from '../looks/land/plantsGlsl';
import { PlantTable } from '../looks/land/plantStore';
import { empty, PlantPart, point, type PlantMesh, type V3 } from '../looks/land/treeMaker';

const NAMES = ['understorey', 'heath', 'dryShrub'];
/** Colour of the leaves (sRGB) and bark class, as the pictures of the land's plants hold them. */
const LEAVES = [84, 102, 66, 0];
/** Years since the last fire, times 8: long enough for a full shrub. */
const GROWN = 255;
/** A shrub nearer than this (m) has the whole mesh, and no more than so many at once. */
export const NEAR_M = 45;
export const MOST_NEAR = 30;
/** The nearest shrubs are chosen again when the eye has moved this far (m). */
const MOVED_M = 3;

const chance = (x: number, y: number, k: number): number => {
  const v = Math.sin(x * 12.9898 + y * 78.233 + k) * 43758.5453;
  return v - Math.floor(v);
};

/** The simple form, in the unit space of the land's plants: leaves for the green shrub, stems for what a fire leaves of it. */
function clump(): PlantMesh {
  const m = empty();
  const quad = (corners: V3[], normal: V3, tile: number | null, part: number, order: number, number: number): void => {
    const ids = corners.map((p, k) => point(m, p, normal, tile === null ? 0.5 : (tile + (k === 1 || k === 2 ? 0.99 : 0.01)) / LEAF_TILES, k > 1 ? 1 : 0, part, 0.55 + 0.45 * p[1], order, number));
    m.idx.push(ids[0]!, ids[1]!, ids[2]!, ids[0]!, ids[2]!, ids[3]!);
  };
  for (let k = 0; k < 6; k++) {
    // Around the middle, three low and three higher, each a little turned.
    const a = k * 2.4;
    const [x, z, y] = [0.2 * Math.cos(a), 0.2 * Math.sin(a), k < 3 ? 0.36 : 0.66];
    const [rx, rz, h] = [-0.3 * Math.sin(a), 0.3 * Math.cos(a), 0.3];
    quad([[x - rx, y - h, z - rz], [x + rx, y - h, z + rz], [x + rx, y + h, z + rz], [x - rx, y + h, z - rz]], [Math.cos(a) * 0.6, 0.8, Math.sin(a) * 0.6], LeafTile.Heath, PlantPart.Leaf, k / 6, k + 1);
  }
  for (let k = 0; k < 3; k++) {
    const a = k * 2.1;
    const [x, z] = [0.28 * Math.cos(a), 0.28 * Math.sin(a)];
    quad([[-0.025, 0, 0], [0.025, 0, 0], [x + 0.01, 0.8, z], [x - 0.01, 0.8, z]], [Math.cos(a), 0.3, Math.sin(a)], null, PlantPart.Wood, 0.3, 0);
  }
  return m;
}

/** A group that the renderer asks, before it takes the meshes of a picture, what the eye sees (as it asks a THREE.LOD). */
class Seen extends THREE.LOD {
  constructor(private readonly look: (camera: THREE.Camera) => void) {
    super();
  }

  override update(camera: THREE.Camera): void {
    this.look(camera);
  }
}

/** The shrubs in the pictures that the land's plant shader reads. */
class ShrubPlants extends PlantTable {
  /** `at`: x, y, height, size of each shrub. */
  constructor(at: Float32Array) {
    super();
    this.count = at.length / 4;
    this.room(this.count);
    for (let i = 0; i < this.count; i++) {
      const [x, y, z, size] = [at[4 * i]!, at[4 * i + 1]!, at[4 * i + 2]!, at[4 * i + 3]!];
      const aspect = MODELS[modelIndex(NAMES[i % NAMES.length]!)]!.aspect;
      this.places.set([x, y, z, size], 4 * i);
      this.shapes.set([size * aspect, chance(x, y, 1), chance(x, y, 2), VegGroup.Understorey], 4 * i);
      this.colours.set(LEAVES, 4 * i);
      this.facts.set([255, GROWN, 0, 0], 4 * i);
    }
    this.changed();
  }

  /** What the fire of the shown snapshot has done to each shrub. Costs nothing while the fire is the same. */
  state(inside: SceneInside): void {
    this.burn(inside);
  }
}

export interface Shrubs {
  readonly group: THREE.Group;
  dispose(): void;
}

/** `at`: x, y, height, size of each shrub. The view's light, time and fire are read, never written. */
export function makeShrubs(at: Float32Array, inside: SceneInside): Shrubs {
  const plants = new ShrubPlants(at);
  const sheet = todaySheet();
  const bark = new THREE.Color('#5a4d3c');
  const material = new THREE.ShaderMaterial({
    vertexShader: PLANT_VERT,
    fragmentShader: PLANT_FRAG,
    toneMapped: false,
    side: THREE.DoubleSide,
    alphaToCoverage: true,
    uniforms: {
      // A view without ground (tests) has only its own shared values.
      ...(lightOf(inside) ?? inside.u),
      ...plants.u,
      // No sway, and no fading near the eye or from above: a wall keeps its shrubs.
      uPxPerRad: { value: 1000 },
      uNearFade: { value: 0 },
      uTopFade: { value: new THREE.Vector2(2, 3) },
      uSway: { value: 0 },
      uWindDir: { value: new THREE.Vector2() },
      uSwayAmp: { value: new THREE.Vector3() },
      uLeaf: { value: sheet },
      uLow: { value: 1 },
      uBarkCol: { value: [bark, bark, bark] },
    },
  });
  const geometries: THREE.BufferGeometry[] = [];
  const shrubs = (mesh: PlantMesh, room: number): THREE.Mesh<THREE.InstancedBufferGeometry> => {
    const g = withPlants(geometryOf(mesh), room);
    geometries.push(g);
    const made = new THREE.Mesh(g, material);
    made.frustumCulled = false; // each plant is tested in the shader
    return made;
  };
  const far = shrubs(clump(), Math.max(1, plants.count));
  const near = NAMES.map((name) => shrubs(MODELS[modelIndex(name)]!.mesh(0), MOST_NEAR));
  const put = (mesh: THREE.Mesh<THREE.InstancedBufferGeometry>, list: number[]): void => {
    const a = mesh.geometry.getAttribute('aPlant') as THREE.InstancedBufferAttribute;
    (a.array as Float32Array).set(list);
    a.needsUpdate = true;
    mesh.geometry.instanceCount = list.length;
    mesh.visible = list.length > 0;
  };
  const eye = new THREE.Vector3();
  const from = new THREE.Vector3(Infinity, 0, 0);
  const choose = (camera: THREE.Camera): void => {
    camera.getWorldPosition(eye);
    if (eye.distanceTo(from) < MOVED_M) return;
    from.copy(eye);
    const vex = (material.uniforms.uVex?.value as number | undefined) ?? 1;
    const p = plants.places;
    const away = Array.from({ length: plants.count }, (_, i) => Math.hypot(p[4 * i]! - eye.x, p[4 * i + 2]! * vex - eye.y, -p[4 * i + 1]! - eye.z));
    const close = away.map((_, i) => i).filter((i) => away[i]! < NEAR_M).sort((a, b) => away[a]! - away[b]!).slice(0, MOST_NEAR); // prettier-ignore
    near.forEach((mesh, k) => put(mesh, close.filter((i) => i % NAMES.length === k)));
    const taken = new Set(close);
    put(far, away.map((_, i) => i).filter((i) => !taken.has(i)));
  };
  const group = new Seen((camera) => {
    plants.state(inside);
    choose(camera);
  });
  group.name = 'cliff-shrubs';
  put(far, Array.from({ length: plants.count }, (_, i) => i));
  for (const mesh of near) mesh.visible = false;
  group.add(far, ...near);
  return {
    group,
    dispose(): void {
      for (const g of geometries) g.dispose();
      material.dispose();
      sheet.dispose();
      plants.dispose();
    },
  };
}
