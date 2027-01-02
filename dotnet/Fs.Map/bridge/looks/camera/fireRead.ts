/**
 * The fire as today's ground reads it, for the views (heat camera, training lines): when the front came to a place and which cells
 * still burn. The pictures are those of the ground itself (src/render/terrainLayer.ts, setFire), so a line of a view and the edge
 * of the burnt ground are the same. They are read, never written.
 */
import * as THREE from 'three';
import type { SceneInside } from '../../air/sceneInside';
import { groundOf } from '../ground/groundInside';

/** After VIEW_GLSL. */
export const FIRE_READ = /* glsl */ `
uniform sampler2D uFireCame;     // time when the front came (s); 1e30: not burnt
uniform sampler2D uFireBytes;    // state of the cell (1: burning), ..., flame height in quarters of a metre
uniform vec4 uFirePlace;
uniform bool uFireKnown;
bool fireHas(vec2 p) { vec2 uv = (p - uFirePlace.xy) / uFirePlace.zw; return uFireKnown && all(greaterThanEqual(uv, vec2(0.0))) && all(lessThanEqual(uv, vec2(1.0))); }
/** When the front came to p, blended between the cells; 1e30 where nothing near has burnt. "whole": all four cells around p have burnt. */
float fireCame(vec2 p, out bool whole) {
  whole = false;
  if (!fireHas(p)) return 1.0e30;
  ivec2 size = textureSize(uFireCame, 0), most = size - 1;
  vec2 at = (p - uFirePlace.xy) / uFirePlace.zw * vec2(size) - 0.5, part = fract(at);
  ivec2 i = ivec2(floor(at));
  vec4 a = vec4(texelFetch(uFireCame, clamp(i, ivec2(0), most), 0).r, texelFetch(uFireCame, clamp(i + ivec2(1, 0), ivec2(0), most), 0).r,
    texelFetch(uFireCame, clamp(i + ivec2(0, 1), ivec2(0), most), 0).r, texelFetch(uFireCame, clamp(i + ivec2(1, 1), ivec2(0), most), 0).r);
  bvec4 has = lessThan(a, vec4(1.0e29));
  if (!any(has)) return 1.0e30;
  whole = all(lessThanEqual(a, vec4(uTime)));
  // Beside water or rock there is no time to blend with: the edge of the fire stays there, whatever the time is.
  float later = uTime;
  for (int k = 0; k < 4; k++) if (has[k]) later = max(later, a[k]);
  for (int k = 0; k < 4; k++) if (!has[k]) a[k] = later + 600.0;
  return mix(mix(a.x, a.y, part.x), mix(a.z, a.w, part.x), part.y);
}
`;

/** The values of FIRE_READ. */
export class FireRead {
  readonly u: Record<string, THREE.IUniform> = { uFireCame: { value: null }, uFireBytes: { value: null }, uFirePlace: { value: new THREE.Vector4(0, 0, 1, 1) }, uFireKnown: { value: false } };

  /** Before each frame: the ground may have new pictures. False: there is no fire to read. */
  fill(inside: SceneInside): boolean {
    let ground: Record<string, THREE.IUniform> | undefined;
    try {
      ground = groundOf(inside)?.uniforms;
    } catch {
      // The ground of the view has changed (GroundLook says so): there is nothing to read.
    }
    const known = !!ground?.uArrival?.value && (ground.uHasFire?.value as number) > 0.5;
    this.u.uFireKnown!.value = known;
    if (!ground || !known) return false;
    this.u.uFireCame!.value = ground.uArrival!.value;
    this.u.uFireBytes!.value = ground.uFireAux!.value;
    (this.u.uFirePlace!.value as THREE.Vector4).copy(ground.uFireXf!.value as THREE.Vector4);
    return true;
  }
}
