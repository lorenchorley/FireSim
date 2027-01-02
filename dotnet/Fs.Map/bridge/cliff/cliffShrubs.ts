/**
 * Small shrubs on the ledges and in the cracks of a wall, where the photo shows plants. The meshes are those of the land's low
 * plants (bridge/looks/land/plantModels.ts), taken by their names, so that a species can take a name's place later.
 */
import * as THREE from 'three';
import { TONEMAP, FOG } from '../../../../src/render/glsl';
import { MODELS, modelIndex } from '../looks/land/plantModels';
import { geometryOf, todaySheet } from '../looks/land/plantParts';

const NAMES = ['understorey', 'heath', 'dryShrub'];

const VERT = /* glsl */ `
uniform float uVex;
attribute vec4 aAt; // x, y, height, size
varying vec2 vUv; varying vec3 vNormal; varying float vLeaf, vInside, vDist;
void main() {
  float turn = fract(sin(dot(aAt.xy, vec2(12.9898, 78.233))) * 43758.5453) * 6.2832;
  mat2 r = mat2(cos(turn), sin(turn), -sin(turn), cos(turn));
  vec3 p = position * aAt.w;
  p.xz = r * p.xz;
  vec3 w = vec3(aAt.x, aAt.z * uVex, -aAt.y) + p;
  vec3 n = normal; n.xz = r * n.xz;
  vNormal = n; vUv = uv; vLeaf = aMat.x; vInside = aMat.y;
  vec4 mv = viewMatrix * vec4(w, 1.0);
  vDist = -mv.z;
  gl_Position = projectionMatrix * mv;
}
`;
const FRAG = /* glsl */ `
${TONEMAP}
${FOG}
uniform sampler2D uSheet;
uniform vec3 uSunDir, uSunColour, uSkyAmb; uniform float uSunI, uAmbI;
varying vec2 vUv; varying vec3 vNormal; varying float vLeaf, vInside, vDist;
void main() {
  bool leaf = abs(vLeaf - 1.0) < 0.5;
  vec4 t = leaf ? texture(uSheet, vUv) : vec4(1.0);
  if (t.a < 0.4) discard;
  vec3 base = leaf ? vec3(0.085, 0.13, 0.05) * (0.5 + t.g) * (0.45 + 0.55 * vInside) : vec3(0.1, 0.08, 0.06);
  vec3 n = normalize(vNormal);
  vec3 light = (uSunColour * uSunI * (0.25 + 0.75 * abs(dot(n, uSunDir))) * 0.7 + uSkyAmb * uAmbI) / LIGHT_REF;
  gl_FragColor = vec4(fsFog(fsDisplay(base * light * 1.6), vDist), 1.0);
}
`;

const SHARED = ['uVex', 'uSunDir', 'uSunColour', 'uSunI', 'uSkyAmb', 'uAmbI', 'uExposure', 'uFogColour', 'uFogDensity'];

export interface Shrubs {
  readonly group: THREE.Group;
  dispose(): void;
}

/** `at`: x, y, height, size of each shrub. */
export function makeShrubs(at: Float32Array, uniforms: Record<string, THREE.IUniform>): Shrubs {
  const group = new THREE.Group();
  group.name = 'cliff-shrubs';
  const sheet = todaySheet();
  const material = new THREE.ShaderMaterial({
    uniforms: { uSheet: { value: sheet }, ...Object.fromEntries(SHARED.filter((n) => uniforms[n]).map((n) => [n, uniforms[n]!])) },
    vertexShader: `attribute vec4 aMat;\n${VERT}`,
    fragmentShader: FRAG,
    side: THREE.DoubleSide,
  });
  const geometries: THREE.BufferGeometry[] = [];
  NAMES.forEach((name, k) => {
    const mine: number[] = [];
    for (let s = k; s < at.length / 4; s += NAMES.length) mine.push(at[4 * s]!, at[4 * s + 1]!, at[4 * s + 2]!, at[4 * s + 3]!);
    if (mine.length === 0) return;
    const model = geometryOf(MODELS[modelIndex(name)]!.mesh(1));
    const g = new THREE.InstancedBufferGeometry();
    for (const [n, a] of Object.entries(model.attributes)) g.setAttribute(n, a);
    g.setIndex(model.getIndex());
    g.setAttribute('aAt', new THREE.InstancedBufferAttribute(Float32Array.from(mine), 4));
    g.instanceCount = mine.length / 4;
    geometries.push(g);
    const mesh = new THREE.Mesh(g, material);
    mesh.frustumCulled = false;
    group.add(mesh);
  });
  return {
    group,
    dispose(): void {
      for (const g of geometries) g.dispose();
      material.dispose();
      sheet.dispose();
    },
  };
}
