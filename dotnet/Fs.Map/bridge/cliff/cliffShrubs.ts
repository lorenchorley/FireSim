/**
 * Small shrubs on the ledges and in the cracks of a wall, where the photo shows plants. The meshes, the shader and the rule of the
 * fire are those of the land's low plants (bridge/looks/land), taken by import: a shrub that the simulated fire reaches burns and
 * turns black as they do, and one that it does not reach stays green. They do not sway.
 */
import * as THREE from 'three';
import { VegGroup } from '../../../../src/render/vegetationPlacement';
import type { SceneInside } from '../air/sceneInside';
import { lightOf } from '../looks/land/landInside';
import { MODELS, modelIndex } from '../looks/land/plantModels';
import { geometryOf, todaySheet, withPlants } from '../looks/land/plantParts';
import { PLANT_FRAG, PLANT_VERT } from '../looks/land/plantsGlsl';
import { PlantTable } from '../looks/land/plantStore';

const NAMES = ['understorey', 'heath', 'dryShrub'];
/** Colour of the leaves (sRGB) and bark class, as the pictures of the land's plants hold them. */
const LEAVES = [84, 102, 66, 0];
/** Years since the last fire, times 8: long enough for a full shrub. */
const GROWN = 255;

const chance = (x: number, y: number, k: number): number => {
  const v = Math.sin(x * 12.9898 + y * 78.233 + k) * 43758.5453;
  return v - Math.floor(v);
};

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
  const group = new THREE.Group();
  group.name = 'cliff-shrubs';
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
  NAMES.forEach((name, k) => {
    const mine: number[] = [];
    for (let s = k; s < plants.count; s += NAMES.length) mine.push(s);
    if (mine.length === 0) return;
    const g = withPlants(geometryOf(MODELS[modelIndex(name)]!.mesh(1)), mine.length);
    (g.getAttribute('aPlant').array as Float32Array).set(mine);
    g.instanceCount = mine.length;
    geometries.push(g);
    const mesh = new THREE.Mesh(g, material);
    mesh.frustumCulled = false; // each plant is tested in the shader
    mesh.onBeforeRender = () => plants.state(inside);
    group.add(mesh);
  });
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
