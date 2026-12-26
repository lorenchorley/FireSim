/**
 * The parts of today's trees and ground that the looks of this folder read. They are not named in bridge/air/sceneInside.ts, which
 * belongs to all lanes: named here once, with a clear message when one is missing.
 */
import type * as THREE from 'three';
import type { SceneInside } from '../../air/sceneInside';

/** Light, fog, time, height of the ground and the glow of the fire: the same objects that today's materials read. */
const NEEDED = ['uVex', 'uTime', 'uClock', 'uHasFire', 'uGlow', 'uGlowXf', 'uGlowGain', 'uSunDir', 'uSunColour', 'uSunI', 'uSkyAmb', 'uGroundAmb', 'uAmbI', 'uMapNight', 'uExposure', 'uFogColour', 'uFogDensity'] as const;

export function lightOf(inside: SceneInside): Record<string, THREE.IUniform> | null {
  const all = (inside.terrainLayer as unknown as { uniforms?: Record<string, THREE.IUniform> } | null)?.uniforms;
  if (!inside.terrainLayer) return null;
  const missing = NEEDED.filter((k) => !all?.[k]);
  if (missing.length > 0) throw new Error(`The ground of the 3-D view has changed: ${missing.join(', ')} not found.`);
  return Object.fromEntries(NEEDED.map((k) => [k, all![k]!]));
}
