/**
 * A cliff surface read from a photo, drawn in place of the masked ground squares of the 3-D map (dotnet/Fs.Cliffs/MAP.md),
 * with the mark that says what it is. It changes the drawing only: clicks, places, flames and trees stay on the terrain.
 * A new scenario takes it away.
 */
import * as THREE from 'three';
import type { SceneViewApi } from '../../../../src/render/api';
import { drawnHeight, fitRim, maskOf, rimEdges, skirtOf, vertexNormals, type CliffGrid } from './cliffGeometry';
import { CLIFF_VERT, maskedGround, surfaceFragment } from './cliffShader';

/** Under the rim (m). */
export const SKIRT_M = 5;

/** The arrays of one surface, as bytes: the C# side (CliffView) sends them, and only after its loader has accepted the file. */
export interface CliffArrays {
  grid: CliffGrid;
  cells: Uint8Array; // uint32
  positions: Uint8Array; // float32 x 3
  sure: Uint8Array;
  kind: Uint8Array;
  rim: Uint8Array;
  triangles: Uint8Array; // uint32 x 3
  /** The 10 m height under each point, float32. */
  base: Uint8Array;
}

export interface CliffState {
  shown: boolean;
  byConfidence: boolean;
  triangles: number;
  skirtTriangles: number;
}

/** What of the frozen 3-D view is needed. */
interface Inside {
  readonly scene: THREE.Scene;
  readonly u: Record<string, THREE.IUniform>;
  dirty: boolean;
}

/** A copy that starts on a multiple of 4 bytes. */
const f32 = (b: Uint8Array): Float32Array => new Float32Array(b.slice().buffer);
const u32 = (b: Uint8Array): Uint32Array => new Uint32Array(b.slice().buffer);

const MARK_VERT = /* glsl */ `
uniform float uVex;
attribute vec3 colour;
varying vec3 vColour;
void main() {
  vColour = colour;
  gl_PointSize = 16.0;
  gl_Position = projectionMatrix * viewMatrix * vec4(position.x, position.z * uVex, -position.y, 1.0);
}
`;
const POINT_FRAG = /* glsl */ `
varying vec3 vColour;
void main() {
  float d = length(gl_PointCoord - 0.5);
  if (d > 0.5) discard;
  gl_FragColor = vec4(d > 0.34 ? vec3(0.05) : vColour, 1.0);
}
`;
const LINE_FRAG = /* glsl */ `
varying vec3 vColour;
void main() { gl_FragColor = vec4(vColour, 1.0); }
`;

export function attachCliff(view: SceneViewApi, is3d: boolean, container: HTMLElement | null) {
  const inside: Inside | null = is3d ? (view as unknown as Inside) : null;
  if (inside && (!(inside.scene instanceof THREE.Scene) || !inside.u?.uVex)) throw new Error('The 3-D view has changed: scene or uniforms not found.');

  let layer: {
    ground: THREE.ShaderMaterial;
    original: string;
    mesh: THREE.Mesh;
    material: THREE.ShaderMaterial;
    mask: THREE.DataTexture;
    triangles: number;
    skirtTriangles: number;
  } | null = null;
  let shown = true;
  let byConfidence = false;
  let mark: HTMLElement | null = null;
  let marks: THREE.Group | null = null;

  const redraw = (): void => {
    if (inside) inside.dirty = true;
  };

  const apply = (): void => {
    if (layer) {
      layer.mesh.visible = shown;
      layer.ground.uniforms.uFsCliffOn!.value = shown ? 1 : 0;
      layer.material.uniforms.uFsByConfidence!.value = byConfidence ? 1 : 0;
    }
    if (mark) mark.hidden = !shown;
    redraw();
  };

  const remove = (): void => {
    if (layer) {
      inside!.scene.remove(layer.mesh);
      layer.mesh.geometry.dispose();
      layer.material.dispose();
      layer.mask.dispose();
      const g = layer.ground;
      g.fragmentShader = layer.original;
      delete g.uniforms.uFsCliffMask;
      delete g.uniforms.uFsCliffXf;
      delete g.uniforms.uFsCliffOn;
      g.needsUpdate = true;
      layer = null;
    }
    mark?.remove();
    mark = null;
    redraw();
  };

  /** Draws the surface instead of the masked squares. `words`: the lines of the mark, which stays as long as the surface is drawn. */
  const set = (a: CliffArrays, words: string[]): CliffState => {
    remove();
    const ground = inside?.scene.getObjectByName('terrain') as THREE.Mesh | undefined;
    if (!inside || !ground) throw new Error('There is no 3-D ground to draw on.');
    const groundMaterial = ground.material as THREE.ShaderMaterial;
    const drawn = drawnHeight(ground.geometry.getAttribute('position').array, ground.geometry.getIndex()!.array);
    const rim = a.rim;
    const fitted = fitRim(f32(a.positions), rim, f32(a.base), drawn);
    const triangles = u32(a.triangles);
    const normals = vertexNormals(fitted, triangles);
    const n = rim.length;
    const skirt = skirtOf(fitted, rimEdges(triangles, rim), n, SKIRT_M);
    const total = n + skirt.from.length;

    const positions = new Float32Array(total * 3);
    positions.set(fitted);
    positions.set(skirt.positions, n * 3);
    const normal = new Float32Array(total * 3);
    normal.set(normals);
    const attrib = { aRim: new Uint8Array(total), aKind: new Uint8Array(total), aSure: new Uint8Array(total) };
    attrib.aRim.set(rim);
    attrib.aKind.set(a.kind);
    attrib.aSure.set(a.sure);
    skirt.from.forEach((v, i) => {
      // The skirt has the colour and the light of the ground at the rim above it.
      normal.set([0, 0, 1], (n + i) * 3);
      attrib.aRim[n + i] = 255;
    });
    const index = new Uint32Array(triangles.length + skirt.triangles.length);
    index.set(triangles);
    index.set(skirt.triangles, triangles.length);

    const geometry = new THREE.BufferGeometry();
    geometry.setAttribute('position', new THREE.BufferAttribute(positions, 3));
    geometry.setAttribute('normal', new THREE.BufferAttribute(normal, 3));
    for (const [name, values] of Object.entries(attrib)) geometry.setAttribute(name, new THREE.BufferAttribute(values, 1));
    geometry.setIndex(new THREE.BufferAttribute(index, 1));

    const w = a.grid.nx - 1;
    const h = a.grid.ny - 1;
    const mask = new THREE.DataTexture(maskOf(u32(a.cells), a.grid), w, h, THREE.RedFormat, THREE.UnsignedByteType);
    mask.unpackAlignment = 1;
    mask.needsUpdate = true;

    const original = groundMaterial.fragmentShader;
    // Both patches first: when one throws, nothing has changed.
    const masked = maskedGround(original);
    const surface = surfaceFragment(original);
    const material = new THREE.ShaderMaterial({
      // The ground's own uniform objects: what the view writes into them reaches the surface too.
      uniforms: { ...groundMaterial.uniforms, uFsByConfidence: { value: 0 } },
      vertexShader: CLIFF_VERT,
      fragmentShader: surface,
      side: THREE.DoubleSide,
      toneMapped: false,
    });
    groundMaterial.uniforms.uFsCliffMask = { value: mask };
    groundMaterial.uniforms.uFsCliffXf = { value: new THREE.Vector4(a.grid.x0, a.grid.y0, w * a.grid.cellSize, h * a.grid.cellSize) };
    groundMaterial.uniforms.uFsCliffOn = { value: 1 };
    groundMaterial.fragmentShader = masked;
    groundMaterial.needsUpdate = true;

    const mesh = new THREE.Mesh(geometry, material);
    mesh.name = 'cliff';
    mesh.frustumCulled = false;
    inside.scene.add(mesh);
    layer = { ground: groundMaterial, original, mesh, material, mask, triangles: triangles.length / 3, skirtTriangles: skirt.triangles.length / 3 };
    shown = true;

    if (container) {
      mark = document.createElement('div');
      mark.className = 'cliff-mark';
      mark.dataset.testid = 'cliff-mark';
      mark.style.cssText =
        'position:absolute;left:8px;top:calc(env(safe-area-inset-top, 0px) + 64px);z-index:1;max-width:min(60%, 22rem);padding:4px 8px;border-radius:8px;' +
        'background:var(--surface, #fff);color:var(--text, #111);border:1px solid var(--divider, #999);font-size:12px;line-height:1.35;pointer-events:none';
      words.forEach((line, i) => {
        const p = document.createElement(i === 0 ? 'strong' : 'span');
        p.textContent = line;
        p.style.display = 'block';
        mark!.append(p);
      });
      container.append(mark);
    }
    apply();
    return state()!;
  };

  const state = (): CliffState | null => (layer ? { shown, byConfidence, triangles: layer.triangles, skirtTriangles: layer.skirtTriangles } : null);

  const clearMarks = (): void => {
    if (!marks) return;
    inside!.scene.remove(marks);
    for (const o of marks.children as (THREE.Points | THREE.Line)[]) {
      o.geometry.dispose();
      (o.material as THREE.Material).dispose();
    }
    marks = null;
    redraw();
  };

  /**
   * The places of the steps: `points` is x, y, z, kind for each (0 where the photo was taken, 1 what its middle shows,
   * 2 a matched point); a line joins the first two.
   */
  const setMarks = (points: number[]): void => {
    clearMarks();
    if (!inside || points.length < 4) return;
    const colours = [
      [0.95, 0.95, 0.95],
      [0.1, 0.7, 1],
      [1, 0.85, 0],
    ];
    const at: number[] = [];
    const colour: number[] = [];
    let eye: number[] | null = null;
    let look: number[] | null = null;
    for (let k = 0; k < points.length; k += 4) {
      const p = [points[k]!, points[k + 1]!, points[k + 2]! + 3];
      at.push(...p);
      colour.push(...(colours[points[k + 3]!] ?? colours[2]!));
      if (points[k + 3] === 0) eye = p;
      if (points[k + 3] === 1) look = p;
    }
    const make = (position: number[], col: number[], frag: string): [THREE.BufferGeometry, THREE.ShaderMaterial] => {
      const g = new THREE.BufferGeometry();
      g.setAttribute('position', new THREE.Float32BufferAttribute(position, 3));
      g.setAttribute('colour', new THREE.Float32BufferAttribute(col, 3));
      return [g, new THREE.ShaderMaterial({ uniforms: { uVex: inside.u.uVex! }, vertexShader: MARK_VERT, fragmentShader: frag, depthTest: false, toneMapped: false })];
    };
    marks = new THREE.Group();
    marks.name = 'cliff-marks';
    if (eye && look) marks.add(new THREE.Line(...make([...eye, ...look], [...colours[0]!, ...colours[1]!], LINE_FRAG)));
    marks.add(new THREE.Points(...make(at, colour, POINT_FRAG)));
    for (const o of marks.children) {
      o.frustumCulled = false;
      o.renderOrder = 20;
    }
    inside.scene.add(marks);
    redraw();
  };

  // A new scenario builds a new ground: the surface belongs to the old one.
  const setScenario = view.setScenario.bind(view);
  view.setScenario = (...args: Parameters<SceneViewApi['setScenario']>): void => {
    remove();
    clearMarks();
    setScenario(...args);
  };

  return {
    set,
    remove,
    state,
    marks: setMarks,
    shown(on: boolean): void {
      shown = on;
      apply();
    },
    byConfidence(on: boolean): void {
      byConfidence = on;
      apply();
    },
    dispose(): void {
      remove();
      clearMarks();
      view.setScenario = setScenario;
    },
  };
}

export type CliffHandle = ReturnType<typeof attachCliff>;
