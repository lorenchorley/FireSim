/**
 * What the camera looks must know of the map beside the shared parts (bridge/air/sceneInside.ts): which coloured layers with a
 * key are shown (rule 3 of GRAPHICS.md), and the coloured lines, which are lifted over the camera so that it cannot change them.
 */
import type * as THREE from 'three';
import type { SceneInside } from '../../air/sceneInside';

/** A coloured surface with a key is shown: its colours are numbers, so exposure, glare and grain are off. */
export function coloursShown(inside: SceneInside): boolean {
  const l = inside.layers;
  // The difference of two runs is painted on the ground too, without being named in the layers: the ground itself says so.
  const ground = (inside.terrainLayer as unknown as { uniforms?: Record<string, THREE.IUniform> } | null)?.uniforms?.uOverlayScale?.value as THREE.Vector4 | undefined;
  return (l.overlay ?? 'none') !== 'none' || (ground?.z ?? 0) > 0 || !!l.crossSection?.enabled || (!!l.vegetation && l.canopyStyle === 'coded') || !!l.zones;
}

/** Added to the drawing order of the lines: from 9 on, the host draws them after the camera (lookHost.ts). */
const LIFT = 5;
const OVER_ORDER = 9;

/** The coloured lines of the map: wind streaks, wind arrows, the particles of the air and the strip of its section. */
function lines(inside: SceneInside): THREE.Object3D[] {
  const { wind, glyphs } = inside as unknown as { wind?: { streaks: { mesh: THREE.Object3D } }; glyphs?: { group: THREE.Object3D } };
  return [...(wind ? [wind.streaks.mesh] : []), ...(glyphs?.group.children ?? []), ...inside.scene.children.filter((o) => o.name.startsWith('air-'))];
}

/** Puts the coloured lines over the camera while it is on, and back. */
export class LiftedLines {
  private readonly before = new Map<THREE.Object3D, number>();

  up(inside: SceneInside): void {
    for (const o of lines(inside)) {
      if (o.renderOrder >= OVER_ORDER) continue;
      this.before.set(o, o.renderOrder);
      o.renderOrder += LIFT;
    }
  }

  down(): void {
    for (const [o, order] of this.before) o.renderOrder = order;
    this.before.clear();
  }
}
