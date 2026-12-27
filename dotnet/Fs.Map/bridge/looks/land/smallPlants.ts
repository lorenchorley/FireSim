/**
 * Meshes for J11 [four kinds of country] that today's kinds do not have: a tree fern, a dry open shrub, a heath shrub with thin twigs,
 * and the clumps that cover the ground near the eye (fern, tussock, twigs, wide wet blades). Unit space of treeMaker.ts; leaves are on
 * the sheet of landLeaves.ts, except those of the dry shrub, which are gum leaves of today's sheet. Pure.
 */
import { VegGroup } from '../../../../../src/render/vegetationPlacement';
import { LAND_TILES, LandTile } from './landLeaves';
import { add, clamp, cross, empty, forking, mul, numbers, PlantPart, point, SHAPES, sub, unit, wood, type PlantDetail, type PlantMesh, type V3 } from './treeMaker';

/** A leaf along a line: the picture runs from its foot (bottom of the tile) to its tip. `roll` (rad) turns it round its own rib, so that it is seen from the side too. */
function strip(m: PlantMesh, line: V3[], half: (t: number) => number, tile: LandTile, light: (t: number) => number, order: number, clump: number, up = 0.75, roll = 0): void {
  const rows = line.map((c, i) => {
    const t = i / (line.length - 1);
    const along = unit(sub(line[Math.min(line.length - 1, i + 1)]!, line[Math.max(0, i - 1)]!));
    const flat = unit(cross(along, Math.abs(along[1]) > 0.99 ? [1, 0, 0] : [0, 1, 0]));
    const across = add(mul(flat, Math.cos(roll)), mul(cross(flat, along), Math.sin(roll)));
    const over = unit(cross(across, along));
    // Light of a low plant is mostly that of the ground it stands on.
    const n = unit(add(mul(over[1] < 0 ? mul(over, -1) : over, 1 - up), [0, up, 0]));
    return [-1, 1].map((side) => point(m, add(c, mul(across, side * half(t))), n, (tile + 0.5 + side * 0.49) / LAND_TILES, 0.004 + 0.992 * t, PlantPart.Leaf, light(t), order, clump));
  });
  for (let i = 0; i + 1 < rows.length; i++) m.idx.push(rows[i]![0]!, rows[i]![1]!, rows[i + 1]![1]!, rows[i]![0]!, rows[i + 1]![1]!, rows[i + 1]![0]!);
}

/** A line that leaves in one direction and is pulled down: `rise` at the start, `drop` at the end. */
function arch(from: V3, way: number, reach: number, rise: number, drop: number, steps: number): V3[] {
  return Array.from({ length: steps + 1 }, (_, i) => {
    const t = i / steps;
    return [from[0] + Math.cos(way) * reach * t, from[1] + rise * t - drop * t * t, from[2] + Math.sin(way) * reach * t];
  });
}

const TURN = 2.39996;

/** Fronds in a ring on a trunk, or on the ground. */
export function treeFern(detail: PlantDetail): PlantMesh {
  const m = empty();
  const r = numbers(501);
  const close = detail === 0;
  const top = 0.7;
  wood(m, close ? [[0, 0, 0], [0.012, 0.22, 0.004], [-0.006, 0.46, 0.008], [0, top, 0]] : [[0, 0, 0], [0, top, 0]], close ? [0.062, 0.046, 0.042, 0.05] : [0.055, 0.045], close ? 7 : 4, (p) => 1 - 0.6 * clamp((p[1] - 0.35) / 0.3), 0);
  const n = close ? 17 : 8;
  for (let k = 0; k < n; k++) {
    const t = k / n; // the young ones stand, the old ones hang
    const line = arch([0, top - 0.01, 0], k * TURN + 0.3 * r(), 0.30 + 0.2 * Math.min(1, t * 2.2), 0.42 - 0.18 * t, 0.16 + 0.42 * t, close ? 4 : 2);
    strip(m, line, (s) => 0.115 * (close ? 1 : 1.35) * (0.8 + 0.2 * s), LandTile.Frond, (s) => clamp(0.5 + 0.5 * s - 0.25 * t), clamp(1 - t + 0.2 * r()), k + 1, 0.55, (k % 2 ? 1 : -1) * (0.45 + 0.4 * r()));
  }
  return m;
}

function fernClump(detail: PlantDetail): PlantMesh {
  const m = empty();
  const r = numbers(502);
  const n = detail === 0 ? 8 : 4;
  for (let k = 0; k < n; k++) {
    const line = arch([0, 0, 0], k * TURN + 0.5 * r(), 0.4 + 0.12 * r(), 1.25 + 0.5 * r(), 0.85 + 0.4 * r(), detail === 0 ? 3 : 2);
    strip(m, line, () => (detail === 0 ? 0.13 : 0.19), LandTile.Frond, (s) => 0.35 + 0.65 * s, r(), k + 1, 0.75, (k % 2 ? 1 : -1) * 0.35);
  }
  return m;
}

/** Leaves that all come from one place and lean out, on standing pieces that cross. */
function bunch(tile: LandTile, seed: number, close: number, simple: number, half: number, lean: number) {
  return (detail: PlantDetail): PlantMesh => {
    const m = empty();
    const r = numbers(seed);
    const n = detail === 0 ? close : simple;
    for (let k = 0; k < n; k++) {
      const way = k * TURN + 0.4 * r();
      const out = lean * (k / Math.max(1, n - 1)) * (0.7 + 0.6 * r());
      const c: V3 = [Math.cos(way) * 0.06, 0, Math.sin(way) * 0.06];
      const high = 1 - 0.28 * r() - 0.35 * out;
      const side: V3 = [-Math.sin(way), 0, Math.cos(way)];
      const tip = add(c, [Math.cos(way) * out, high, Math.sin(way) * out]);
      const ids = [[-1, 0], [1, 0], [1, 1], [-1, 1]].map(([x, y]) =>
        point(m, add(y ? tip : c, mul(side, x! * half)), unit([Math.cos(way) * 0.5, 1, Math.sin(way) * 0.5]), (tile + 0.5 + x! * 0.49) / LAND_TILES, 0.004 + 0.992 * y!, PlantPart.Leaf, 0.36 + 0.64 * y!, clamp((k + 0.5) / n), k + 1),
      );
      m.idx.push(ids[0]!, ids[1]!, ids[2]!, ids[0]!, ids[2]!, ids[3]!);
    }
    return m;
  };
}

/** A patch of ground with such pieces all over it: `half` and `high` are the size of one piece. */
function patchOf(tile: LandTile, seed: number, close: number, simple: number, half: number, loose = 0.16) {
  return (detail: PlantDetail): PlantMesh => {
    const m = empty();
    const r = numbers(seed);
    const n = detail === 0 ? close : simple;
    const wide = half * (detail === 0 ? 1 : 1.45);
    for (let k = 0; k < n; k++) {
      const way = k * TURN;
      const out = (0.52 - wide * 0.7 - 0.2 * loose) * Math.sqrt((k + 0.4) / n);
      const c: V3 = [Math.cos(way) * out, 0, Math.sin(way) * out];
      const face = way * 1.7 + 6.28 * r();
      const side: V3 = [Math.cos(face), 0, Math.sin(face)];
      const lean: V3 = [(r() - 0.5) * loose + c[0] * 0.3, 0.7 + 0.3 * r(), (r() - 0.5) * loose + c[2] * 0.3];
      const [flip, order] = [r() < 0.5 ? -1 : 1, r()];
      const ids = [[-1, 0], [1, 0], [1, 1], [-1, 1]].map(([x, y]) =>
        point(m, add(add(c, mul(side, x! * wide)), mul(lean, y!)), unit([lean[0], 1, lean[2]]), (tile + 0.5 + flip * x! * 0.49) / LAND_TILES, 0.004 + 0.992 * y!, PlantPart.Leaf, 0.62 + 0.38 * y!, order, k + 1),
      );
      m.idx.push(ids[0]!, ids[1]!, ids[2]!, ids[0]!, ids[2]!, ids[3]!);
    }
    return m;
  };
}

/** Single plants, for the places of today's grass. */
export const tussock = bunch(LandTile.Blades, 503, 7, 3, 0.42, 0.42);
/** Patches, for the undergrowth. */
export const grassPatch = patchOf(LandTile.Meadow, 508, 13, 6, 0.19, 0.5);
export const twigClump = patchOf(LandTile.Twigs, 504, 12, 5, 0.14);
export const strapClump = patchOf(LandTile.Straps, 505, 11, 5, 0.13);
export { fernClump };

/** Few thin stems that rise, with loose clumps of gum leaves at their ends: the ground is seen through it. */
export const dryShrub = (detail: PlantDetail): PlantMesh =>
  forking({ ...SHAPES[VegGroup.Understorey]!, seed: 506, thick: 0.013, forkLow: 0.2, forkHigh: 0.6, stems: 5, limbs: 5, crownY: 0.66, crownR: 0.32, clumps: 10, clumpR: 0.15, flat: 0.7, leaves: 5, tile: SHAPES[VegGroup.SmoothGum]!.tile, crooked: 0.09 }, detail);

/** Heath with stiff twigs from the ground up, beside today's round one. */
export function twigShrub(detail: PlantDetail): PlantMesh {
  const m = bunch(LandTile.Twigs, 504, 7, 3, 0.46, 0.3)(0);
  const r = numbers(507);
  const n = detail === 0 ? 12 : 3;
  if (detail === 1) return m;
  for (let k = 0; k < n; k++) {
    const way = k * TURN;
    const from: V3 = [Math.cos(way) * 0.1, 0.12 + 0.3 * r(), Math.sin(way) * 0.1];
    strip(m, arch(from, way, 0.34 + 0.1 * r(), 0.42 + 0.2 * r(), 0.12, 2), () => 0.2, LandTile.Twigs, (s) => 0.45 + 0.5 * s, r(), k + 8, 0.5);
    if (k < 6) wood(m, [[0, 0, 0], from, add(from, [Math.cos(way) * 0.2, 0.3, Math.sin(way) * 0.2])], [0.014, 0.01, 0.004], 3, () => 0.6, 0.55);
  }
  return m;
}
