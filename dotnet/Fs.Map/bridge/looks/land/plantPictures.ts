/**
 * Pictures of the close plants for the distance: each kind from four sides and three heights, drawn once by the graphics card.
 * Red: light on the leaves. Green: the bare wood, also where leaves hide it. Blue: when the leaves burn. Alpha: leaves and wood.
 */
import * as THREE from 'three';
import { prepareShaders } from '../prepare';
import { PICTURE_FRAG, PICTURE_VERT } from './plantsGlsl';

const WIDTH = 96;
const HEIGHT = 128;
const SIDES = 4;
/** Heights of the eye over the horizon (rad). */
export const ANGLES = [0.07, 0.55, 1.05] as const;

export interface PictureKind {
  geometry: THREE.BufferGeometry;
  /** Width by height of a usual plant of this kind. */
  aspect: number;
  /** The sheet that its leaves are on. */
  leaf: THREE.Texture;
}

export class PlantPictures {
  readonly target: THREE.WebGLRenderTarget;
  private readonly scene = new THREE.Scene();
  private readonly camera = new THREE.OrthographicCamera(-1, 1, 1, -1, 0.01, 20);
  private readonly leaves: THREE.ShaderMaterial;
  private readonly wood: THREE.ShaderMaterial;
  private next = 0;
  readonly tiles: THREE.Vector2;

  constructor(private readonly kinds: readonly PictureKind[]) {
    this.tiles = new THREE.Vector2(SIDES * ANGLES.length, kinds.length);
    this.target = new THREE.WebGLRenderTarget(WIDTH * this.tiles.x, HEIGHT * this.tiles.y, { minFilter: THREE.LinearMipmapLinearFilter, magFilter: THREE.LinearFilter, generateMipmaps: false, samples: 4 });
    this.target.texture.anisotropy = 4;
    const make = (uWood: boolean): THREE.ShaderMaterial =>
      new THREE.ShaderMaterial({ vertexShader: PICTURE_VERT, fragmentShader: PICTURE_FRAG, uniforms: { uLeaf: { value: kinds[0]!.leaf }, uWood: { value: uWood }, uSize: { value: new THREE.Vector2(1, 1) } }, side: THREE.DoubleSide, toneMapped: false });
    this.leaves = make(false);
    this.wood = make(true);
    Object.assign(this.wood, { blending: THREE.CustomBlending, blendSrc: THREE.OneFactor, blendDst: THREE.OneFactor, blendEquation: THREE.MaxEquation, transparent: true, depthTest: false, depthWrite: false });
  }

  /** Half width and half height of the picture in heights of the plant, its row, its angle. */
  tilesOf(kind: number): THREE.Vector4[] {
    const { aspect } = this.kinds[kind]!;
    return ANGLES.map((a) => new THREE.Vector4(aspect * 0.62, 0.53 * Math.cos(a) + 0.6 * aspect * Math.sin(a), kind, a));
  }

  compile(renderer: THREE.WebGLRenderer): Promise<unknown> {
    const s = new THREE.Scene();
    for (const m of [this.leaves, this.wood]) s.add(new THREE.Mesh(this.kinds[0]!.geometry, m));
    return prepareShaders(renderer, s, this.camera, this.target);
  }

  /** Draws one kind; true when all are done. */
  step(renderer: THREE.WebGLRenderer): boolean {
    const k = this.next;
    if (k >= this.kinds.length) return true;
    const { geometry, aspect, leaf } = this.kinds[k]!;
    const before = { target: renderer.getRenderTarget(), clear: renderer.autoClear, colour: renderer.getClearColor(new THREE.Color()), alpha: renderer.getClearAlpha() };
    const mesh = new THREE.Mesh(geometry, this.leaves);
    this.scene.add(mesh);
    for (const m of [this.leaves, this.wood]) (m.uniforms.uSize!.value as THREE.Vector2).set(aspect, 1);
    this.leaves.uniforms.uLeaf!.value = this.wood.uniforms.uLeaf!.value = leaf;
    renderer.autoClear = false;
    renderer.setClearColor(0, 0);
    // The smaller levels are made once, with the last picture.
    const last = k === this.kinds.length - 1;
    this.target.scissorTest = true;
    this.tilesOf(k).forEach((t, row) => {
      for (let side = 0; side < SIDES; side++) {
        const a = ((side + 0.5) / SIDES) * Math.PI * 2;
        const el = t.w;
        const c = this.camera;
        c.left = -t.x;
        c.right = t.x;
        c.bottom = -t.y;
        c.top = t.y;
        c.position.set(Math.sin(a) * Math.cos(el) * 5, 0.5 + Math.sin(el) * 5, Math.cos(a) * Math.cos(el) * 5);
        c.lookAt(0, 0.5, 0);
        c.updateProjectionMatrix();
        const at = [(row * SIDES + side) * WIDTH, k * HEIGHT, WIDTH, HEIGHT] as const;
        this.target.viewport.set(...at);
        this.target.scissor.set(...at);
        renderer.setRenderTarget(this.target);
        renderer.clear();
        for (const m of [this.leaves, this.wood]) {
          mesh.material = m;
          this.target.texture.generateMipmaps = last && row === ANGLES.length - 1 && side === SIDES - 1 && m === this.wood;
          renderer.render(this.scene, c);
        }
      }
    });
    this.scene.remove(mesh);
    renderer.setRenderTarget(before.target);
    renderer.autoClear = before.clear;
    renderer.setClearColor(before.colour, before.alpha);
    this.next++;
    return this.next >= this.kinds.length;
  }

  dispose(): void {
    this.target.dispose();
    this.leaves.dispose();
    this.wood.dispose();
  }
}
