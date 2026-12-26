import type * as THREE from 'three';

/**
 * Prepares the programs of a scene beside the drawing. Where the browser cannot do that (no KHR_parallel_shader_compile),
 * three.js would prepare them at once and write a warning on the console for each look; here it is the same without the warning.
 */
export function prepareShaders(renderer: THREE.WebGLRenderer, scene: THREE.Scene, camera: THREE.Camera): Promise<unknown> {
  if (renderer.getContext().getExtension('KHR_parallel_shader_compile')) return renderer.compileAsync(scene, camera);
  renderer.compile(scene, camera);
  return Promise.resolve();
}
