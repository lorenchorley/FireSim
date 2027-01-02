/**
 * H15 [leaves that dry before the fire]: what is green in the picture, leaves and grass alike, turns brown by the share of the leaf
 * water that the simulation says is gone (layer `leafBrown`, dotnet/Fs.Solver/Derived). It works on the finished picture of ground
 * and plants, so it fits every look of the plants and changes none of them. LOOKS.md says what is decoration.
 */
import type * as THREE from 'three';
import { coloursShown } from '../camera/cameraInside';
import type { ComposePiece, Look, LookFrame, TodayPart } from '../lookTypes';
import type { LookId } from '../looks';
import { LEAF_LAYER, layerOf, SIM_LAYER_GLSL, SimLayer } from '../simLayer';

const DRY_GLSL = /* glsl */ `
uniform sampler2D uH15Dry; uniform vec4 uH15Box; uniform float uH15On;
vec3 h15Surface(vec3 c, vec3 place, float dist) {
  if (uH15On < 0.5) return c;
  float dry = simLayer(uH15Dry, uH15Box, place.xy);
  if (dry < 0.01) return c;
  // Leaves and grass: clearly less blue than green, and not red. Rock, bark, ash, flames and black ground keep their colour.
  float leafy = smoothstep(0.10, 0.32, (c.g - c.b) / max(c.g, 1e-4)) * (1.0 - smoothstep(1.25, 1.7, c.r / max(c.g, 1e-4)));
  // Close by some twigs go first; from afar the share itself.
  float first = mix(0.5, simNoise(place.xy * 0.9 + place.z * 0.7), 1.0 - smoothstep(150.0, 600.0, dist));
  float part = mix(dry, smoothstep(first - 0.3, first + 0.3, dry), 0.7) * leafy;
  float light = dot(c, vec3(0.30, 0.59, 0.11));
  return mix(c, light * vec3(1.62, 0.84, 0.38), 0.92 * part);
}
`;

export class DryLook implements Look {
  readonly ids: readonly LookId[] = ['h15'];
  readonly moving = false;
  private readonly layer = new SimLayer();
  private readonly shown: THREE.IUniform<number> = { value: 0 };
  private seen: unknown = null;
  readonly compose: ComposePiece = {
    glsl: [SIM_LAYER_GLSL, DRY_GLSL], surface: 'h15Surface',
    uniforms: { uH15Dry: this.layer.texture, uH15Box: { value: this.layer.box }, uH15On: this.shown },
  }; // prettier-ignore

  setOn(): void {
    this.seen = null;
  }

  replaces(): readonly TodayPart[] {
    return [];
  }

  prepare(): boolean {
    return true;
  }

  march({ inside }: LookFrame): void {
    const { snap } = inside;
    const dry = layerOf(snap, LEAF_LAYER);
    if (dry && snap !== this.seen) this.layer.fill(snap!.fire, (k) => dry[k]!);
    this.seen = snap;
    this.shown.value = dry && !coloursShown(inside) ? 1 : 0;
  }

  dispose(): void {
    this.layer.dispose();
  }
}
