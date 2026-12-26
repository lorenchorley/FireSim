/** Three small pieces of forest. Which plants stand where is decoration; the species are those that the facts name for the area. Pure. */
import { numbers } from '../../dotnet/Fs.Map/bridge/looks/land/species/plantBuilder';
import { speciesOf, type PlantState } from '../../dotnet/Fs.Map/bridge/looks/land/species/speciesModels';
import { landHigh } from './things';
import type { Eye, Plant, Scene } from './viewer';

export type PlaceName = 'ridge' | 'gully' | 'slope';
interface Place { title: string; radius: number; seed: number; wet: number; mix: [id: string, count: number, shape?: number][]; eye: Eye } // prettier-ignore

// T9 and T13 grow in the low valleys: not on the ridge. The grass tree of the plateau has no trunk (shape 2).
export const PLACES: Record<PlaceName, Place> = {
  ridge: { title: 'Sandstone ridge, Katoomba and Blackheath', radius: 34, seed: 5, wet: 0, eye: { target: [0, 5, 0], yaw: 0.3, pitch: 0.13, dist: 46, turn: 0 }, mix: [['T1', 2], ['T3', 3], ['T4', 4], ['T2', 3], ['T6', 2], ['T7', 2], ['T14', 3], ['T15', 4], ['T19', 6], ['T18', 7], ['T20', 8], ['T17', 6, 2]] },
  gully: { title: 'Wet gully in the Blue Mountains', radius: 34, seed: 9, wet: 1, eye: { target: [0, 9, 0], yaw: 0.2, pitch: 0.07, dist: 58, turn: 0 }, mix: [['T9', 4], ['T8', 2], ['T11', 9], ['T16', 15]] },
  slope: { title: 'Warrumbungle slope', radius: 34, seed: 14, wet: 0, eye: { target: [0, 5, 0], yaw: -0.2, pitch: 0.14, dist: 48, turn: 0 }, mix: [['T13', 8], ['T12', 10], ['T17', 11]] },
}; // prettier-ignore

export function placeScene(name: PlaceName, state: PlantState): Scene {
  const P = PLACES[name];
  const r = numbers(P.seed * 991);
  const plants: Plant[] = [];
  const free = (x: number, z: number, d: number): boolean => plants.every((p) => Math.hypot(p.x - x, p.z - z) > (d + speciesOf(p.id).wide) * 0.36);
  for (const [id, n, form] of P.mix) {
    const s = speciesOf(id);
    const low = s.metres < 7;
    for (let k = 0; k < n; k++) for (let tries = 0; tries < 40; tries++) {
      // High trees stand behind, so that the shrubs in front can be seen.
      const a = low ? r() * 6.283 : P.eye.yaw + Math.PI + (r() - 0.5) * 4.6;
      const d = P.radius * (low ? 0.06 + 0.52 * Math.sqrt(r()) : 0.1 + 0.62 * Math.sqrt(r()));
      const [x, z] = [Math.sin(a) * d, Math.cos(a) * d];
      if (!free(x, z, s.wide) && tries < 39) continue;
      const near = z * Math.cos(P.eye.yaw) + x * Math.sin(P.eye.yaw);
      plants.push({ id, shape: form ?? (id === 'T17' ? k % 2 : k % 3), state, x, z, y: landHigh(x, z, P.radius, P.seed) - 0.03, turn: r() * 6.283, scale: 0.78 + 0.34 * r(), detail: near > -6 || k === 0 ? 0 : 1 });
      break;
    } // prettier-ignore
  }
  const [px, pz] = [Math.sin(P.eye.yaw + 0.12) * P.radius * 0.6, Math.cos(P.eye.yaw + 0.12) * P.radius * 0.6];
  return { plants, ground: { radius: P.radius, seed: P.seed, kind: 'land', wet: P.wet }, person: [px, landHigh(px, pz, P.radius, P.seed), pz], pole: null };
}

/** Plants side by side at their true size, the smallest first. */
export function rowScene(ids: string[], state: PlantState): { scene: Scene; wide: number; high: number; at: { id: string; x: number }[] } {
  const list = ids.map(speciesOf).sort((a, b) => a.metres - b.metres);
  let x = 2;
  const at: { id: string; x: number }[] = [];
  const plants = list.map((s): Plant => {
    x += s.wide / 2;
    at.push({ id: s.id, x });
    const p: Plant = { id: s.id, shape: 0, state, x, y: 0, z: 0, turn: 0, scale: 1, detail: 0 };
    x += s.wide / 2 + 0.6 + s.wide * 0.08;
    return p;
  });
  const wide = x;
  for (const p of [...plants, ...at]) p.x -= wide / 2;
  return { scene: { plants, ground: { radius: wide * 0.75, seed: 3, kind: 'land', wet: 0 }, person: [0.8 - wide / 2, 0, 0.5], pole: null }, wide, high: Math.max(...list.map((s) => s.metres)), at };
}
