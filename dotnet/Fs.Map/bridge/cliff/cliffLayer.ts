/**
 * The ledges, overhangs and cracks of a photo, drawn on the walls of the 3-D map, with the mark that says what they are
 * (dotnet/Fs.Cliffs/MAP.md). The map's ground is not replaced: its own shader looks each point of a steep face up in the
 * photo's marks (cliffShader.ts). A new scenario takes them away.
 */
import * as THREE from 'three';
import type { SceneViewApi } from '../../../../src/render/api';
import type { SceneInside } from '../air/sceneInside';
import { buildRelief } from './cliffRelief';
import { markedGround, movedGround } from './cliffShader';
import { makeShrubs, type Shrubs } from './cliffShrubs';

/** What the C# side (WallPaint) sends: the camera and its two pictures. */
export interface CliffPaint {
  /** x, y, height of the camera, then its right, down and forward directions. */
  camera: number[];
  focalPx: number;
  width: number;
  height: number;
  /** Four bytes a pixel: dark, light, plants, water. */
  marks: Uint8Array;
  /** float32 distance of the 10 m ground, 0 for sky. */
  depth: Uint8Array;
  depthWidth: number;
  depthHeight: number;
  /** One byte a pixel: metres out or in (cliffRelief.ts). */
  relief: Uint8Array;
}

export interface CliffState {
  shown: boolean;
  bySight: boolean;
}

/** What of the frozen 3-D view is needed. */
interface Inside {
  readonly scene: THREE.Scene;
  readonly u: Record<string, THREE.IUniform>;
  dirty: boolean;
}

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

  let layer: { ground: THREE.ShaderMaterial; original: string; vertex: string; textures: THREE.Texture[] } | null = null;
  // The walls moved out and in: the ground's own triangles are left out while the fine ones stand in their place.
  let shape: { geometry: THREE.BufferGeometry; whole: THREE.BufferAttribute; kept: THREE.BufferAttribute; fine: THREE.Mesh; shrubs: Shrubs; moved: number; count: number } | null = null;
  let shown = true;
  let bySight = false;
  let mark: HTMLElement | null = null;
  let marks: THREE.Group | null = null;

  const redraw = (): void => {
    if (inside) inside.dirty = true;
  };

  const apply = (): void => {
    if (layer) {
      layer.ground.uniforms.uFsShown!.value = shown ? 1 : 0;
      layer.ground.uniforms.uFsBySight!.value = bySight ? 1 : 0;
    }
    if (shape) {
      shape.geometry.setIndex(shown ? shape.kept : shape.whole);
      shape.fine.visible = shown;
      shape.shrubs.group.visible = shown;
    }
    if (mark) mark.hidden = !shown;
    redraw();
  };

  const remove = (): void => {
    if (shape) {
      shape.geometry.setIndex(shape.whole);
      shape.fine.removeFromParent();
      shape.shrubs.group.removeFromParent();
      shape.fine.geometry.dispose();
      shape.shrubs.dispose();
      shape = null;
    }
    if (layer) {
      layer.ground.fragmentShader = layer.original;
      layer.ground.vertexShader = layer.vertex;
      for (const name of ['uFsMarks', 'uFsDepth', 'uFsEye', 'uFsRight', 'uFsDown', 'uFsForward', 'uFsFocal', 'uFsShown', 'uFsBySight']) delete layer.ground.uniforms[name];
      layer.ground.needsUpdate = true;
      for (const t of layer.textures) t.dispose();
      layer = null;
    }
    mark?.remove();
    mark = null;
    redraw();
  };

  const raise = (ground: THREE.Mesh, material: THREE.ShaderMaterial, a: CliffPaint): void => {
    const geometry = ground.geometry;
    const whole = geometry.getIndex();
    if (!whole) return;
    const made = buildRelief({
      position: geometry.getAttribute('position').array,
      index: whole.array,
      slope: geometry.getAttribute('aSlope')?.array ?? null,
      camera: a.camera,
      focalPx: a.focalPx,
      width: a.width,
      height: a.height,
      marks: new Uint8Array(a.marks),
      relief: new Uint8Array(a.relief),
      depth: new Float32Array(a.depth.slice().buffer),
      depthWidth: a.depthWidth,
      depthHeight: a.depthHeight,
    });
    if (made.index.length === 0) return;
    const fineGeometry = new THREE.BufferGeometry();
    fineGeometry.setAttribute('position', new THREE.BufferAttribute(made.position, 3));
    fineGeometry.setAttribute('aSlope', new THREE.BufferAttribute(made.slope, 1));
    fineGeometry.setAttribute('aFsBend', new THREE.BufferAttribute(made.bend, 3));
    fineGeometry.setIndex(new THREE.BufferAttribute(made.index, 1));
    const fine = new THREE.Mesh(fineGeometry, material);
    fine.name = 'cliff-relief';
    fine.frustumCulled = false; // the vertex shader stretches the heights
    const shrubs = makeShrubs(made.shrubs, inside as unknown as SceneInside);
    const kept = new THREE.BufferAttribute(made.kept, 1);
    shape = { geometry, whole, kept, fine, shrubs, moved: made.index.length / 3, count: made.shrubs.length / 4 };
    geometry.setIndex(kept);
    ground.parent!.add(fine);
    inside!.scene.add(shrubs.group);
  };

  const set = (a: CliffPaint, words: string[]): CliffState => {
    remove();
    const ground = inside?.scene.getObjectByName('terrain') as THREE.Mesh | undefined;
    if (!inside || !ground) throw new Error('There is no 3-D ground to draw on.');
    const material = ground.material as THREE.ShaderMaterial;
    const original = material.fragmentShader;
    const vertex = material.vertexShader;
    const patched = markedGround(original); // first: when one throws, nothing has changed
    const patchedVertex = movedGround(vertex);

    const texture = (data: ArrayBufferView, w: number, h: number, format: THREE.PixelFormat, type: THREE.TextureDataType, filter: THREE.MagnificationTextureFilter) => {
      const t = new THREE.DataTexture(data as unknown as Uint8Array<ArrayBuffer>, w, h, format, type);
      t.magFilter = filter;
      t.minFilter = filter;
      t.unpackAlignment = 1;
      t.needsUpdate = true;
      return t;
    };
    const photo = texture(new Uint8Array(a.marks), a.width, a.height, THREE.RGBAFormat, THREE.UnsignedByteType, THREE.LinearFilter);
    const depth = texture(new Float32Array(a.depth.slice().buffer), a.depthWidth, a.depthHeight, THREE.RedFormat, THREE.FloatType, THREE.NearestFilter);
    const c = a.camera;
    const vector = (k: number): THREE.Vector3 => new THREE.Vector3(c[k]!, c[k + 1]!, c[k + 2]!);
    Object.assign(material.uniforms, {
      uFsMarks: { value: photo },
      uFsDepth: { value: depth },
      uFsEye: { value: vector(0) },
      uFsRight: { value: vector(3) },
      uFsDown: { value: vector(6) },
      uFsForward: { value: vector(9) },
      uFsFocal: { value: new THREE.Vector2(a.focalPx / a.width, a.focalPx / a.height) },
      uFsShown: { value: 1 },
      uFsBySight: { value: 0 },
    });
    material.fragmentShader = patched;
    material.vertexShader = patchedVertex;
    material.needsUpdate = true;
    layer = { ground: material, original, vertex, textures: [photo, depth] };
    shown = true;
    raise(ground, material, a);

    if (container) {
      mark = document.createElement('div');
      mark.className = 'cliff-mark';
      mark.dataset.testid = 'cliff-mark';
      mark.style.cssText =
        'position:absolute;left:8px;top:calc(env(safe-area-inset-top, 0px) + 148px);z-index:1;max-width:min(60%, 22rem);padding:4px 8px;border-radius:8px;' +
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

  const state = (): CliffState | null => (layer ? { shown, bySight } : null);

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
    /** What the shape is made of, for the tests: fine triangles and shrubs. */
    shape: (): { triangles: number; shrubs: number } => ({ triangles: shape?.moved ?? 0, shrubs: shape?.count ?? 0 }),
    marks: setMarks,
    shown(on: boolean): void {
      shown = on;
      apply();
    },
    bySight(on: boolean): void {
      bySight = on;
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
