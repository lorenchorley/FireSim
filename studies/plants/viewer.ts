/**
 * Draws the plants of the page with WebGL 2: one drawing context for everything, a picture only when something has changed.
 * No library. The models and the shaders of the plants come from dotnet/Fs.Map/bridge/looks/land/species.
 */
import { BARK_COUNT, barkPicture } from '../../dotnet/Fs.Map/bridge/looks/land/species/barkSheet';
import { leafSheet } from '../../dotnet/Fs.Map/bridge/looks/land/species/leafSheet';
import { LIGHT, SHADOW_FRAG, SHADOW_VERT, SPECIES_FRAG, SPECIES_VERT } from '../../dotnet/Fs.Map/bridge/looks/land/species/speciesGlsl';
import { formOf, speciesMesh, speciesOf, wideOf, type PlantState } from '../../dotnet/Fs.Map/bridge/looks/land/species/speciesModels';
import { groundMesh, person, pole, type Solid } from './things';

export interface Look {
  roughA: string; roughB: string; smoothA: string; smoothB: string; mark: string;
  /** Marks on rough and smooth bark, relief of rough and smooth bark (m). */
  marks: [number, number]; relief: [number, number];
  top: string; under: string; fresh: string; shoot: string; young: string; flower: string; flowerB: string; dead: string;
  /** How much the leaves shine. */
  gloss: number;
  /** Black up to this part of the height after a fire. */
  black: number;
} // prettier-ignore

export interface Plant {
  id: string;
  shape: number;
  state: PlantState;
  x: number;
  y: number;
  z: number;
  turn: number;
  /** Size by the usual size. */
  scale: number;
  detail: 0 | 1;
}
export type Light = 'day' | 'evening';
export interface Scene {
  plants: Plant[];
  ground: { radius: number; seed: number; kind: 'slab' | 'land'; wet: number };
  person: [number, number, number] | null;
  pole: { at: [number, number, number]; high: number } | null;
}
export interface Eye {
  target: [number, number, number];
  yaw: number;
  pitch: number;
  dist: number;
  /** Turns the plant and its ground, not the person and the scale. */
  turn: number;
}

type M4 = Float32Array;
const mulM = (a: M4, b: M4): M4 => {
  const o = new Float32Array(16);
  for (let c = 0; c < 4; c++) for (let r = 0; r < 4; r++) for (let k = 0; k < 4; k++) o[c * 4 + r]! += a[k * 4 + r]! * b[c * 4 + k]!;
  return o;
};
const lookM = (e: number[], t: number[]): M4 => {
  const f = norm([t[0]! - e[0]!, t[1]! - e[1]!, t[2]! - e[2]!]);
  const s = norm([-f[2]!, 0, f[0]!]);
  const u = [s[1]! * f[2]! - s[2]! * f[1]!, s[2]! * f[0]! - s[0]! * f[2]!, s[0]! * f[1]! - s[1]! * f[0]!];
  const d = (a: number[]): number => a[0]! * e[0]! + a[1]! * e[1]! + a[2]! * e[2]!;
  return new Float32Array([s[0]!, u[0]!, -f[0]!, 0, s[1]!, u[1]!, -f[1]!, 0, s[2]!, u[2]!, -f[2]!, 0, -d(s), -d(u), d(f), 1]);
};
const norm = (a: number[]): number[] => { const l = Math.hypot(...a) || 1; return a.map((x) => x / l); }; // prettier-ignore
const rgb = (hex: string): number[] => [1, 3, 5].map((i) => Math.pow(parseInt(hex.slice(i, i + 2), 16) / 255, 2.2));

/** On the waved ground of the small forests the seedlings follow the ground (the same wave as landHigh in things.ts). uLand: radius (0: flat), seed, turn of the ground. */
const PLACED = 'vec3 placed() { return turned(aPos * uSize) + uPlace.xyz; }';
const onLand = (text: string): string => {
  if (!text.includes(PLACED)) throw new Error('the shader of the plants has another placed()');
  return text.replace(PLACED, `uniform vec3 uLand;
float waved(vec2 p) {
  float c = cos(uLand.z), s = sin(uLand.z);
  vec2 q = vec2(c * p.x + s * p.y, c * p.y - s * p.x) / uLand.x * 2.2;
  return (0.5 * sin(q.x * 1.3 + uLand.y) * cos(q.y * 1.1 + uLand.y * 2.0) + 0.3 * sin(q.x * 2.7 + q.y * 1.9 + uLand.y * 3.0) + 0.2 * cos(q.y * 3.7 - q.x * 2.2 + uLand.y)) * uLand.x * 0.035;
}
vec3 placed() {
  vec3 w = turned(aPos * uSize) + uPlace.xyz;
  if (uLand.x > 0.0 && aMat.x > 0.5 && aPos.y * uSize.y < 1.2) w.y += waved(w.xz) - waved(uPlace.xz);
  return w;
}`);
};
const SOLID_VERT = `#version 300 es
precision highp float;
layout(location = 0) in vec3 aPos; layout(location = 1) in vec3 aNor; layout(location = 2) in vec4 aCol;
uniform mat4 uView, uSunView; uniform vec4 uPlace;
out vec3 vN; out vec3 vAt; out vec3 vOwn; out vec4 vCol; out vec3 vShade;
vec3 turned(vec3 p) { float c = cos(uPlace.w), s = sin(uPlace.w); return vec3(c * p.x - s * p.z, p.y, s * p.x + c * p.z); }
void main() { vOwn = aPos; vec3 w = turned(aPos) + uPlace.xyz; vN = turned(aNor); vAt = w; vCol = aCol; vShade = (uSunView * vec4(w, 1.0)).xyz * 0.5 + 0.5; gl_Position = uView * vec4(w, 1.0); }`;
// aCol.a: 0 plain colour, 1 top of the ground, 2 side of the sandstone
const SOLID_FRAG = `#version 300 es
precision highp float; precision highp sampler2DArray;
${LIGHT}
uniform float uWet; uniform float uEdge;
in vec3 vN; in vec3 vAt; in vec3 vOwn; in vec4 vCol; in vec3 vShade; out vec4 oCol;
float h2(vec2 p) { p = fract(p * vec2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return fract((p.x + p.y) * p.x); }
float vn(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f); return mix(mix(h2(i), h2(i + vec2(1, 0)), f.x), mix(h2(i + vec2(0, 1)), h2(i + vec2(1, 1)), f.x), f.y); }
float fb(vec2 p) { return 0.55 * vn(p) + 0.3 * vn(p * 2.1 + 7.0) + 0.15 * vn(p * 4.3 + 3.0); }
void main() {
  vec3 n = normalize(vN), c = vCol.rgb; float open = 1.0, a = 1.0;
  if (vCol.a > 1.5) {
    float bed = vn(vec2(vOwn.y * 9.0 + 0.6 * fb(vOwn.xz * 0.7), 1.0)), g = fb(vec2(atan(vOwn.x, vOwn.z) * 14.0, vOwn.y * 7.0));
    c = mix(vec3(0.42, 0.25, 0.12), vec3(0.62, 0.46, 0.27), bed) * (0.6 + 0.6 * g);
    c = mix(c, vec3(0.10, 0.09, 0.08), smoothstep(0.62, 0.8, fb(vec2(atan(vOwn.x, vOwn.z) * 9.0, vOwn.y * 1.2 + 9.0))) * 0.6);
  } else if (vCol.a > 0.5) {
    vec2 p = vOwn.xz;
    float d = length(vAt - uEye), near = 1.0 - smoothstep(14.0, 60.0, d);
    float big = fb(p * 0.55), rock = smoothstep(0.54, 0.6, big + 0.06 * (vn(p * 5.0) - 0.5)) * (1.0 - uWet);
    vec3 sand = mix(vec3(0.33, 0.25, 0.155), vec3(0.20, 0.145, 0.09), fb(p * 2.3));
    float lit1 = vn(vec2(p.x * 19.0 + 9.0 * vn(p * 3.0), p.y * 5.0)), lit2 = vn(vec2(p.x * 6.0, p.y * 23.0 + 9.0 * vn(p * 3.1)));
    vec3 litter = mix(vec3(0.17, 0.095, 0.045), vec3(0.34, 0.22, 0.115), max(lit1, lit2) * near + 0.5 * (1.0 - near));
    vec3 soil = mix(sand, litter, smoothstep(0.3, 0.6, fb(p * 1.3 + 4.0)) * 0.85);
    soil = mix(soil, vec3(0.055, 0.075, 0.025) * (0.6 + 0.9 * lit1), uWet * smoothstep(0.35, 0.65, fb(p * 1.7 + 11.0)));
    vec3 stone = mix(vec3(0.50, 0.39, 0.25), vec3(0.38, 0.33, 0.27), fb(p * 1.9)) * (0.72 + 0.4 * fb(p * 14.0));
    stone = mix(stone, vec3(0.36, 0.40, 0.33), smoothstep(0.62, 0.7, fb(p * 3.7 + 20.0)) * 0.6);
    c = mix(soil, stone, rock);
    n = normalize(n + 0.25 * near * vec3(vn(p * 11.0) - 0.5, 0.0, vn(p * 11.0 + 40.0) - 0.5));
    if (uEdge > 0.0) a = 1.0 - smoothstep(0.55, 1.0, length(vOwn.xz) / uEdge);
  }
  if (!gl_FrontFacing) n = -n;
  float lit = sunlight(vShade, 0.0015);
  vec3 l = uSunCol * lit * clamp(dot(n, uSun), 0.0, 1.0) + mix(uGroundCol, uSkyCol, 0.5 + 0.5 * n.y);
  oCol = vec4(screen(c * l), a);
}`;
const SOLID_SHADOW = `#version 300 es
layout(location = 0) in vec3 aPos; uniform mat4 uSunView; uniform vec4 uPlace;
void main() { float c = cos(uPlace.w), s = sin(uPlace.w); gl_Position = uSunView * vec4(vec3(c * aPos.x - s * aPos.z, aPos.y, s * aPos.x + c * aPos.z) + uPlace.xyz, 1.0); }`;
const NOTHING = `#version 300 es
precision mediump float; void main() {}`;
const SKY_VERT = `#version 300 es
out vec2 v; void main() { v = vec2(gl_VertexID == 1 ? 3.0 : -1.0, gl_VertexID == 2 ? 3.0 : -1.0); gl_Position = vec4(v, 0.9999, 1.0); }`;
const SKY_FRAG = `#version 300 es
precision highp float; in vec2 v; uniform vec3 uTopCol, uLowCol; uniform vec2 uGlow; out vec4 o;
void main() { float t = smoothstep(-0.9, 1.1, v.y); vec3 c = mix(uLowCol, uTopCol, t); c += uGlow.x * vec3(0.5, 0.22, 0.05) * exp(-2.2 * length(v - vec2(uGlow.y, -0.45))); float d = fract(sin(dot(gl_FragCoord.xy, vec2(12.9898, 78.233))) * 43758.5453); o = vec4(c + (d - 0.5) / 255.0, 1.0); }`;

const LIGHTS: Record<Light, { sun: number[]; sunCol: number[]; sky: number[]; ground: number[]; top: number[]; low: number[]; glow: number[] }> = {
  day: { sun: norm([-0.55, 0.78, 0.5]), sunCol: [1.95, 1.8, 1.52], sky: [0.4, 0.49, 0.62], ground: [0.19, 0.16, 0.115], top: [0.47, 0.64, 0.82], low: [0.87, 0.9, 0.89], glow: [0, 0] },
  evening: { sun: norm([-0.9, 0.24, 0.34]), sunCol: [2.5, 1.12, 0.42], sky: [0.27, 0.3, 0.46], ground: [0.11, 0.085, 0.08], top: [0.2, 0.24, 0.4], low: [0.86, 0.55, 0.38], glow: [0.7, -1.1] },
};

interface Gpu {
  vao: WebGLVertexArrayObject;
  buffers: WebGLBuffer[];
  count: number;
  triangles: number;
  used: number;
}
type Program = { p: WebGLProgram; u: Record<string, WebGLUniformLocation | null> };

export class Viewer {
  readonly gl: WebGL2RenderingContext;
  private readonly programs: Record<'plant' | 'plantShadow' | 'solid' | 'solidShadow' | 'sky', Program>;
  private readonly sheet: WebGLTexture;
  private readonly bark: WebGLTexture;
  private readonly barkReady = new Set<number>();
  private readonly shadow: { tex: WebGLTexture; fbo: WebGLFramebuffer; size: number };
  private readonly meshes = new Map<string, Gpu>();
  private readonly solids = new Map<string, Gpu>();
  private turnOfShadow = '';
  private tick = 0;
  drawn = { triangles: 0, calls: 0 };
  /** Last picture: world to screen, for the words over the picture. */
  view: M4 = new Float32Array(16);

  constructor(readonly canvas: HTMLCanvasElement, private readonly looks: Record<string, Look>, sheetTile = 256) {
    const gl = canvas.getContext('webgl2', { antialias: true, alpha: false, powerPreference: 'high-performance', preserveDrawingBuffer: false });
    if (!gl) throw new Error('This browser has no WebGL 2.');
    this.gl = gl;
    const texts = { plant: [onLand(SPECIES_VERT), SPECIES_FRAG], plantShadow: [onLand(SHADOW_VERT), SHADOW_FRAG], solid: [SOLID_VERT, SOLID_FRAG], solidShadow: [SOLID_SHADOW, NOTHING], sky: [SKY_VERT, SKY_FRAG] } as const;
    // All start before the first one is asked for: the driver prepares them side by side.
    const begun = Object.entries(texts).map(([k, [v, f]]) => {
      const p = gl.createProgram();
      for (const [type, text] of [[gl.VERTEX_SHADER, v], [gl.FRAGMENT_SHADER, f]] as const) {
        const s = gl.createShader(type)!;
        gl.shaderSource(s, text);
        gl.compileShader(s);
        gl.attachShader(p, s);
      } // prettier-ignore
      gl.linkProgram(p);
      return [k, p] as const;
    });
    this.sheet = this.makeSheet(sheetTile);
    this.bark = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D_ARRAY, this.bark);
    gl.texStorage3D(gl.TEXTURE_2D_ARRAY, 10, gl.RGBA8, 256, 512, BARK_COUNT);
    gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
    this.sharper(gl.TEXTURE_2D_ARRAY);
    this.shadow = this.makeShadow(2048);
    this.programs = Object.fromEntries(begun.map(([k, p]) => {
      if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error(`${k}: ${gl.getProgramInfoLog(p)} ${gl.getAttachedShaders(p)!.map((s) => gl.getShaderInfoLog(s)).join(' ')}`);
      const u: Program['u'] = {};
      for (let i = 0; i < gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS); i++) { const n = gl.getActiveUniform(p, i)!.name; u[n] = gl.getUniformLocation(p, n); }
      return [k, { p, u }];
    })) as unknown as Viewer['programs']; // prettier-ignore
  }

  private sharper(target: number): void {
    const x = this.gl.getExtension('EXT_texture_filter_anisotropic');
    if (x) this.gl.texParameterf(target, x.TEXTURE_MAX_ANISOTROPY_EXT, Math.min(4, this.gl.getParameter(x.MAX_TEXTURE_MAX_ANISOTROPY_EXT)));
  }

  private makeSheet(tile: number): WebGLTexture {
    const gl = this.gl;
    const t = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, t);
    leafSheet(tile).forEach((l, i) => gl.texImage2D(gl.TEXTURE_2D, i, gl.RGBA8, l.size, l.size, 0, gl.RGBA, gl.UNSIGNED_BYTE, l.data));
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    this.sharper(gl.TEXTURE_2D);
    return t;
  }

  private makeShadow(size: number): Viewer['shadow'] {
    const gl = this.gl;
    const tex = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, tex);
    gl.texStorage2D(gl.TEXTURE_2D, 1, gl.DEPTH_COMPONENT24, size, size);
    for (const [k, v] of [[gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR], [gl.TEXTURE_COMPARE_MODE, gl.COMPARE_REF_TO_TEXTURE], [gl.TEXTURE_COMPARE_FUNC, gl.LEQUAL], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]] as const) gl.texParameteri(gl.TEXTURE_2D, k, v); // prettier-ignore
    const fbo = gl.createFramebuffer();
    gl.bindFramebuffer(gl.FRAMEBUFFER, fbo);
    gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.TEXTURE_2D, tex, 0);
    gl.drawBuffers([gl.NONE]);
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);
    return { tex, fbo, size };
  }

  private needBark(layer: number): void {
    if (this.barkReady.has(layer)) return;
    const gl = this.gl;
    gl.bindTexture(gl.TEXTURE_2D_ARRAY, this.bark);
    gl.texSubImage3D(gl.TEXTURE_2D_ARRAY, 0, 0, 0, layer, 256, 512, 1, gl.RGBA, gl.UNSIGNED_BYTE, barkPicture(layer as never));
    gl.generateMipmap(gl.TEXTURE_2D_ARRAY);
    this.barkReady.add(layer);
  }

  private upload(parts: [data: number[], size: number][], idx: number[]): Gpu {
    const gl = this.gl;
    const vao = gl.createVertexArray();
    gl.bindVertexArray(vao);
    const buffers = parts.map(([data, size], i) => {
      const b = gl.createBuffer();
      gl.bindBuffer(gl.ARRAY_BUFFER, b);
      gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(data), gl.STATIC_DRAW);
      gl.enableVertexAttribArray(i);
      gl.vertexAttribPointer(i, size, gl.FLOAT, false, 0, 0);
      return b;
    });
    const e = gl.createBuffer();
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, e);
    gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, new Uint32Array(idx), gl.STATIC_DRAW);
    gl.bindVertexArray(null);
    return { vao, buffers: [...buffers, e], count: idx.length, triangles: idx.length / 3, used: this.tick };
  }

  private meshOf(p: Plant): Gpu {
    // Brown leaves are the green mesh with other colours.
    const key = `${p.id}/${p.shape}/${p.detail}/${p.state === 'brown' ? 'green' : p.state}`;
    let g = this.meshes.get(key);
    if (!g) {
      const m = speciesMesh(p.id, { shape: p.shape, detail: p.detail, state: p.state });
      this.meshes.set(key, (g = this.upload([[m.pos, 3], [m.nor, 3], [m.uv, 2], [m.mat, 4]], m.idx))); // prettier-ignore
    }
    g.used = this.tick;
    return g;
  }

  private solidOf(key: string, make: () => Solid): Gpu {
    let g = this.solids.get(key);
    if (!g) {
      const m = make();
      this.solids.set(key, (g = this.upload([[m.pos, 3], [m.nor, 3], [m.col, 4]], m.idx))); // prettier-ignore
    }
    g.used = this.tick;
    return g;
  }

  /** Meshes that the last pictures did not need go away. */
  tidy(keep = 3): void {
    for (const map of [this.meshes, this.solids]) for (const [k, g] of map) if (this.tick - g.used > keep) {
      this.gl.deleteVertexArray(g.vao);
      g.buffers.forEach((b) => this.gl.deleteBuffer(b));
      map.delete(k);
    } // prettier-ignore
  }

  /** Draws into the canvas, or into a picture of its own when `into` is given. */
  draw(scene: Scene, eye: Eye, light: Light, w: number, h: number, into: WebGLFramebuffer | null = null): void {
    const gl = this.gl;
    const L = LIGHTS[light];
    this.tick++;
    this.drawn = { triangles: 0, calls: 0 };
    for (const p of scene.plants) for (const b of [speciesOf(p.id).bark.rough, speciesOf(p.id).bark.smooth]) this.needBark(b);
    const turned = (x: number, z: number): [number, number] => [Math.cos(eye.turn) * x - Math.sin(eye.turn) * z, Math.sin(eye.turn) * x + Math.cos(eye.turn) * z];
    const items = scene.plants.map((p) => {
      const s = speciesOf(p.id);
      const [x, z] = turned(p.x, p.z);
      return { g: this.meshOf(p), p, s, size: [wideOf(s, p.shape, p.state) * p.scale, formOf(s, p.shape).metres * p.scale, wideOf(s, p.shape, p.state) * p.scale], place: [x, p.y, z, p.turn + eye.turn] };
    });
    const G = scene.ground;
    const land = [G.kind === 'land' ? G.radius : 0, G.seed, eye.turn];
    const solids: { g: Gpu; place: number[]; ground?: boolean }[] = [{ g: this.solidOf(`g${G.kind}${G.radius}/${G.seed}`, () => groundMesh(G.radius, G.seed, G.kind)), place: [0, 0, 0, eye.turn], ground: true }];
    if (scene.person) solids.push({ g: this.solidOf('person', person), place: [...scene.person, 0] });
    if (scene.pole) solids.push({ g: this.solidOf(`pole${scene.pole.high}`, () => pole(scene.pole!.high)), place: [...scene.pole.at, 0] });

    // The sun sees a round piece of the world that holds all plants.
    const R = Math.max(2, ...items.map((i) => Math.hypot(i.place[0]!, i.place[2]!) + Math.hypot(i.size[0]! / 2, i.size[1]! / 2)));
    const top = Math.max(1, ...items.map((i) => i.size[1]!));
    const mid = [0, top * 0.45, 0];
    const near = Math.max(R, 1) * 1.05;
    const sunEye = mid.map((m, i) => m + L.sun[i]! * near * 2);
    const sunView = mulM(new Float32Array([1 / near, 0, 0, 0, 0, 1 / near, 0, 0, 0, 0, -1 / (near * 2), 0, 0, 0, -1, 1]), lookM(sunEye, mid));
    const key = JSON.stringify([light, eye.turn, scene.person, scene.plants, G]);
    gl.enable(gl.DEPTH_TEST);
    gl.disable(gl.BLEND);
    if (key !== this.turnOfShadow) {
      this.turnOfShadow = key;
      gl.bindFramebuffer(gl.FRAMEBUFFER, this.shadow.fbo);
      gl.viewport(0, 0, this.shadow.size, this.shadow.size);
      gl.clear(gl.DEPTH_BUFFER_BIT);
      gl.enable(gl.POLYGON_OFFSET_FILL);
      gl.polygonOffset(1.5, 3);
      const a = this.use('plantShadow');
      gl.uniformMatrix4fv(a.uSunView!, false, sunView);
      gl.uniform3fv(a.uLand!, land);
      this.bind(0, gl.TEXTURE_2D, this.sheet, a.uSheet!);
      for (const i of items) this.item(a, i.g, i.place, i.size);
      const b = this.use('solidShadow');
      gl.uniformMatrix4fv(b.uSunView!, false, sunView);
      for (const s of solids) this.item(b, s.g, s.place);
      gl.disable(gl.POLYGON_OFFSET_FILL);
    }

    const c = Math.cos(eye.pitch);
    const e = [eye.target[0] + Math.sin(eye.yaw) * c * eye.dist, eye.target[1] + Math.sin(eye.pitch) * eye.dist, eye.target[2] + Math.cos(eye.yaw) * c * eye.dist];
    const f = 1 / Math.tan(FOV / 2);
    const [n, r] = [Math.max(0.03, eye.dist * 0.02), eye.dist * 6 + 200];
    this.view = mulM(new Float32Array([(f * h) / w, 0, 0, 0, 0, f, 0, 0, 0, 0, (r + n) / (n - r), -1, 0, 0, (2 * r * n) / (n - r), 0]), lookM(e, eye.target));
    gl.bindFramebuffer(gl.FRAMEBUFFER, into);
    gl.viewport(0, 0, w, h);
    gl.clear(gl.DEPTH_BUFFER_BIT | gl.COLOR_BUFFER_BIT);
    const sky = this.use('sky');
    gl.uniform3fv(sky.uTopCol!, L.top);
    gl.uniform3fv(sky.uLowCol!, L.low);
    gl.uniform2fv(sky.uGlow!, L.glow);
    gl.disable(gl.DEPTH_TEST);
    gl.bindVertexArray(null);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    gl.enable(gl.DEPTH_TEST);

    const common = (u: Program['u']): void => {
      gl.uniformMatrix4fv(u.uView!, false, this.view);
      gl.uniformMatrix4fv(u.uSunView!, false, sunView);
      gl.uniform3fv(u.uEye!, e);
      gl.uniform3fv(u.uSun!, L.sun);
      gl.uniform3fv(u.uSunCol!, L.sunCol);
      gl.uniform3fv(u.uSkyCol!, L.sky);
      gl.uniform3fv(u.uGroundCol!, L.ground);
      gl.uniform1f(u.uShadowPx!, 1 / this.shadow.size);
      this.bind(2, gl.TEXTURE_2D, this.shadow.tex, u.uShadow!);
    };
    const g = this.use('solid');
    common(g);
    gl.uniform1f(g.uWet!, G.wet);
    gl.uniform1f(g.uEdge!, G.kind === 'land' ? G.radius : 0);
    gl.enable(gl.BLEND);
    gl.blendFuncSeparate(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA, gl.ZERO, gl.ONE);
    for (const s of solids) this.item(g, s.g, s.place);
    gl.disable(gl.BLEND);

    const u = this.use('plant');
    common(u);
    gl.uniform3fv(u.uLand!, land);
    this.bind(0, gl.TEXTURE_2D, this.sheet, u.uSheet!);
    this.bind(1, gl.TEXTURE_2D_ARRAY, this.bark, u.uBark!);
    gl.enable(gl.SAMPLE_ALPHA_TO_COVERAGE);
    for (const i of items) {
      const k = this.looks[i.p.id]!;
      const B = i.s.bark;
      gl.uniform2f(u.uLayer!, B.rough, B.smooth);
      gl.uniform4f(u.uRough!, B.roughTo, B.roughThin, k.relief[0], k.relief[1]);
      gl.uniform2fv(u.uMarks!, k.marks);
      for (const [name, hex] of [['uRoughA', k.roughA], ['uRoughB', k.roughB], ['uSmoothA', k.smoothA], ['uSmoothB', k.smoothB], ['uMark', k.mark], ['uTop', k.top], ['uUnder', k.under], ['uNew', i.p.state === 'later' ? k.shoot : k.fresh], ['uYoung', k.young], ['uFlower', k.flower], ['uFlowerB', k.flowerB], ['uDead', k.dead]] as const) if (u[name]) gl.uniform3fv(u[name]!, rgb(hex)); // prettier-ignore
      gl.uniform1f(u.uGloss!, k.gloss);
      gl.uniform1f(u.uState!, { green: 0, burnt: 1, brown: 2, later: 3 }[i.p.state]);
      gl.uniform1f(u.uBlack!, i.p.state === 'brown' ? Math.min(0.35, k.black) : k.black);
      this.item(u, i.g, i.place, i.size);
      this.drawn.triangles += i.g.triangles;
      this.drawn.calls++;
    }
    gl.disable(gl.SAMPLE_ALPHA_TO_COVERAGE);
    gl.bindVertexArray(null);
  }

  private use(name: keyof Viewer['programs']): Program['u'] {
    const p = this.programs[name];
    this.gl.useProgram(p.p);
    return p.u;
  }

  private bind(unit: number, target: number, tex: WebGLTexture, at: WebGLUniformLocation): void {
    this.gl.activeTexture(this.gl.TEXTURE0 + unit);
    this.gl.bindTexture(target, tex);
    this.gl.uniform1i(at, unit);
  }

  private item(u: Program['u'], g: Gpu, place: number[], size?: number[]): void {
    const gl = this.gl;
    gl.uniform4fv(u.uPlace!, place);
    if (size) gl.uniform3fv(u.uSize!, size);
    gl.bindVertexArray(g.vao);
    gl.drawElements(gl.TRIANGLES, g.count, gl.UNSIGNED_INT, 0);
  }

  /** One picture of its own size, for the cards and for sheets. */
  picture(scene: Scene, eye: Eye, light: Light, w: number, h: number): ImageData {
    const gl = this.gl;
    const many = gl.createFramebuffer();
    const one = gl.createFramebuffer();
    const colour = gl.createRenderbuffer();
    const depth = gl.createRenderbuffer();
    const flat = gl.createRenderbuffer();
    gl.bindFramebuffer(gl.FRAMEBUFFER, many);
    const samples = Math.min(4, gl.getParameter(gl.MAX_SAMPLES));
    gl.bindRenderbuffer(gl.RENDERBUFFER, colour);
    gl.renderbufferStorageMultisample(gl.RENDERBUFFER, samples, gl.RGBA8, w, h);
    gl.framebufferRenderbuffer(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.RENDERBUFFER, colour);
    gl.bindRenderbuffer(gl.RENDERBUFFER, depth);
    gl.renderbufferStorageMultisample(gl.RENDERBUFFER, samples, gl.DEPTH_COMPONENT24, w, h);
    gl.framebufferRenderbuffer(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.RENDERBUFFER, depth);
    this.draw(scene, eye, light, w, h, many);
    gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, one);
    gl.bindRenderbuffer(gl.RENDERBUFFER, flat);
    gl.renderbufferStorage(gl.RENDERBUFFER, gl.RGBA8, w, h);
    gl.framebufferRenderbuffer(gl.DRAW_FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.RENDERBUFFER, flat);
    gl.bindFramebuffer(gl.READ_FRAMEBUFFER, many);
    gl.blitFramebuffer(0, 0, w, h, 0, 0, w, h, gl.COLOR_BUFFER_BIT, gl.NEAREST);
    gl.bindFramebuffer(gl.READ_FRAMEBUFFER, one);
    const raw = new Uint8Array(w * h * 4);
    gl.readPixels(0, 0, w, h, gl.RGBA, gl.UNSIGNED_BYTE, raw);
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);
    for (const b of [colour, depth, flat]) gl.deleteRenderbuffer(b);
    for (const b of [many, one]) gl.deleteFramebuffer(b);
    const out = new ImageData(w, h);
    for (let j = 0; j < h; j++) out.data.set(raw.subarray((h - 1 - j) * w * 4, (h - j) * w * 4), j * w * 4);
    for (let i = 3; i < out.data.length; i += 4) out.data[i] = 255;
    return out;
  }

  /** Where a point of the world is on the screen (0 to 1, from the top left), or null behind the eye. */
  onScreen(p: readonly number[]): [number, number] | null {
    const v = this.view;
    const at = (r: number): number => v[r]! * p[0]! + v[4 + r]! * p[1]! + v[8 + r]! * p[2]! + v[12 + r]!;
    const w = at(3);
    return w <= 0 ? null : [at(0) / w / 2 + 0.5, 0.5 - at(1) / w / 2];
  }
}

export const FOV = 0.5;
