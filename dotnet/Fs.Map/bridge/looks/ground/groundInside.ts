/**
 * The parts of today's ground that the looks of this folder stand in for. They are private in src/render (frozen) and are not in
 * bridge/air/sceneInside.ts, which belongs to all lanes: they are named here once, with a clear message when one is missing.
 */
import type * as THREE from 'three';
import type { FuelMap } from '../../../../../src/core/types';
import type { SceneInside } from '../../air/sceneInside';

export interface GroundInside {
  /** The mesh of the ground; its material has the text and the uniforms that a look changes. */
  readonly mesh: THREE.Mesh;
  readonly material: THREE.ShaderMaterial;
  /** Shared with the trees: the same object, so a value set here is seen by both. */
  readonly uniforms: Record<string, THREE.IUniform>;
}

/** Today's ground, or null while no scenario is shown. */
export function groundOf(inside: SceneInside): GroundInside | null {
  const layer = inside.terrainLayer as unknown as Partial<GroundInside> | null;
  if (!layer) return null;
  if (!layer.mesh || !layer.material?.fragmentShader || !layer.uniforms?.uFireAux || !layer.uniforms.uFireXf) throw new Error('The ground of the 3-D view has changed: its mesh, material or uniforms were not found.');
  return layer as GroundInside;
}

export function fuelOf(inside: SceneInside): FuelMap | null {
  return (inside as unknown as { fuel?: FuelMap | null }).fuel ?? null;
}
