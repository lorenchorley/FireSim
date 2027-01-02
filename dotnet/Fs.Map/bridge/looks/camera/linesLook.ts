/**
 * J20 [real picture with training lines]: thin lines on the ground, over the finished picture. Orange: the edge of the fire now. Pale:
 * where the edge was, every so many minutes. Both are lines of equal time in the simulated arrival of the fire. "Where it may be
 * next" of the sketch is not drawn: the simulation does not give it (rule 2). While a coloured layer is shown there are no lines (rule 3).
 */
import type { ComposePiece, Look, LookFrame, TodayPart } from '../lookTypes';
import type { LookId } from '../looks';
import { GROUND_READ } from '../fieldsGlsl';
import { coloursShown } from './cameraInside';
import { FIRE_READ, FireRead } from './fireRead';

const STEPS_MIN = [1, 2, 5, 10, 15, 30, 60, 120, 180, 360, 720, 1440];
/** At most so many lines of the past. */
const MOST_LINES = 6;

/** Minutes between two lines of the past, for a time of the simulation (s). ViewKey.cs has the same rule for the key. */
export function lineStep(time: number): number {
  return STEPS_MIN.find((m) => time / 60 / m <= MOST_LINES) ?? STEPS_MIN[STEPS_MIN.length - 1]!;
}

export const LINES_GLSL = /* glsl */ `
uniform bool uJ20On;
uniform bool uJ20Edge;           // draw the edge of now too
uniform float uJ20Step;          // seconds between two lines of the past
uniform float uJ20Pixel;         // size of a point of the picture one metre away (m)
float j20Line(float v, float w, float wide) { return 1.0 - smoothstep(wide * w, (wide + 1.0) * w, abs(v)); }
vec3 j20Finish(vec3 c, vec2 uv) {
  if (!uJ20On || !uFireKnown) return c;
  float dist;
  vec3 way = viewRay(uv, textureLod(uDepth, uv, 0.0).r, dist);
  if (dist >= SKY) return c;
  vec3 p = uCameraPlace + way * dist;
  bool whole, w1;
  float came = fireCame(p.xy, whole);
  if (came > 1.0e29) return c;
  // Seconds from one point of the picture to the next: along the view the ground is seen flat, so a point covers more of it.
  float point = max(dist * uJ20Pixel, 0.02), e = max(2.0 * point, 0.15 * uFirePlace.z / float(textureSize(uFireCame, 0).x));
  float ex = fireCame(p.xy + vec2(e, 0.0), w1), wx = fireCame(p.xy - vec2(e, 0.0), w1), ny = fireCame(p.xy + vec2(0.0, e), w1), sy = fireCame(p.xy - vec2(0.0, e), w1);
  vec2 rise = vec2((ex > 1.0e29 ? came : ex) - (wx > 1.0e29 ? came : wx), (ny > 1.0e29 ? came : ny) - (sy > 1.0e29 ? came : sy)) / (2.0 * e);
  vec2 ahead = normalize(way.xy + vec2(1.0e-5, 0.0));
  float w = point * length(vec2(dot(rise, vec2(-ahead.y, ahead.x)), dot(rise, ahead) / max(abs(way.z) / length(way), 0.12)));
  w = max(w, 0.02);
  // On trees that stand close the line would be a stripe up the trunk: there it is faint.
  float show = 1.0 - 0.7 * smoothstep(1.0, 3.0, p.z - groundAt(p.xy)) * (1.0 - smoothstep(300.0, 900.0, dist));
  if (whole) {
    float past = (fract(came / uJ20Step + 0.5) - 0.5) * uJ20Step, merge = 1.0 - smoothstep(0.10, 0.25, w / uJ20Step);
    if (came < 0.5 * uJ20Step) merge = 0.0; // the start itself is no line
    c = mix(c, vec3(0.010), 0.45 * j20Line(past, w, 1.3) * merge * show);
    c = mix(c, toLinear(vec3(0.95, 0.90, 0.80)), 0.90 * j20Line(past, w, 0.45) * merge * show);
  }
  if (!uJ20Edge) return c;
  float now = came - uTime;
  c = mix(c, vec3(0.010, 0.004, 0.002), 0.60 * j20Line(now, w, 2.4) * show);
  return mix(c, toLinear(vec3(1.0, 0.42, 0.08)), j20Line(now, w, 1.1) * show);
}
`;

export class LinesLook implements Look {
  readonly ids: readonly LookId[] = ['j20'];
  readonly compose: ComposePiece;
  private readonly fire = new FireRead();

  constructor() {
    this.compose = { glsl: [GROUND_READ, FIRE_READ, LINES_GLSL], uniforms: { ...this.fire.u, uJ20On: { value: false }, uJ20Edge: { value: true }, uJ20Step: { value: 600 }, uJ20Pixel: { value: 0.001 } }, finish: 'j20Finish' };
  }

  setOn(): void {
    // Nothing of today is changed, and nothing is kept.
  }

  replaces(): readonly TodayPart[] {
    return [];
  }

  prepare(): boolean {
    return true;
  }

  march({ inside, camera, height, drawn }: LookFrame): void {
    const u = this.compose.uniforms;
    // K1 draws the same edge, also through smoke: two lines beside each other would look like two edges.
    u.uJ20Edge!.value = !drawn.has('k1');
    u.uJ20On!.value = this.fire.fill(inside) && !coloursShown(inside);
    u.uJ20Step!.value = 60 * lineStep(inside.snap?.time ?? 0);
    u.uJ20Pixel!.value = (2 * Math.tan((camera.fov * Math.PI) / 360)) / height;
  }

  readonly moving = false;

  dispose(): void {
    // The pictures belong to the ground.
  }
}
