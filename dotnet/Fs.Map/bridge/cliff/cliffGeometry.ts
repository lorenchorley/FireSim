/**
 * The pure geometry of the cliff layer (dotnet/Fs.Cliffs/MAP.md): the mask of replaced ground squares, the rim pulled to
 * the drawn ground, the skirt under the rim and the vertex normals. Local metres: x east, y north, z height. No Three.js.
 */

export interface CliffGrid {
  nx: number;
  ny: number;
  cellSize: number;
  x0: number;
  y0: number;
}

/** One byte for each 10 m square, (nx - 1) x (ny - 1), 255 where the square is replaced. `cells`: j * nx + i of the south-west corner. */
export function maskOf(cells: ArrayLike<number>, grid: CliffGrid): Uint8Array {
  const w = grid.nx - 1;
  const mask = new Uint8Array(w * (grid.ny - 1));
  for (let c = 0; c < cells.length; c++) {
    const k = cells[c]!;
    const i = k % grid.nx;
    const j = Math.floor(k / grid.nx);
    if (i < w && j < grid.ny - 1) mask[j * w + i] = 255;
  }
  return mask;
}

/** Height of the drawn ground (the triangles of the terrain mesh, a regular grid with two triangles to each square). */
export function drawnHeight(positions: ArrayLike<number>, index: ArrayLike<number>): (x: number, y: number) => number {
  const x0 = positions[0]!;
  const y0 = positions[1]!;
  const h = positions[3]! - x0;
  let nx = 1;
  while (nx * 3 < positions.length && positions[nx * 3 + 1] === y0) nx++;
  const ny = positions.length / 3 / nx;
  return (x, y) => {
    const i = Math.min(nx - 2, Math.max(0, Math.floor((x - x0) / h)));
    const j = Math.min(ny - 2, Math.max(0, Math.floor((y - y0) / h)));
    const at = (j * (nx - 1) + i) * 6;
    let best = 0;
    let bestOutside = Infinity;
    for (let t = 0; t < 2; t++) {
      const a = index[at + t * 3]! * 3;
      const b = index[at + t * 3 + 1]! * 3;
      const c = index[at + t * 3 + 2]! * 3;
      const ax = positions[a]!;
      const ay = positions[a + 1]!;
      const ux = positions[b]! - ax;
      const uy = positions[b + 1]! - ay;
      const vx = positions[c]! - ax;
      const vy = positions[c + 1]! - ay;
      const det = ux * vy - uy * vx;
      const s = ((x - ax) * vy - (y - ay) * vx) / det;
      const r = (ux * (y - ay) - uy * (x - ax)) / det;
      // The triangle that holds the point; for a point off the mesh, the nearer one.
      const outside = Math.max(0, -s, -r, s + r - 1);
      if (outside < bestOutside) {
        bestOutside = outside;
        best = positions[a + 2]! * (1 - s - r) + positions[b + 2]! * s + positions[c + 2]! * r;
      }
    }
    return best;
  };
}

/**
 * Moves each point up or down by `rim / 255` of the difference between the drawn ground and the 10 m terrain at its place.
 * `base`: the 10 m height under each point (read only where `rim` is above 0).
 */
export function fitRim(positions: Float32Array, rim: Uint8Array, base: ArrayLike<number>, drawn: (x: number, y: number) => number): Float32Array {
  const out = positions.slice();
  for (let v = 0; v < rim.length; v++) {
    if (rim[v]! === 0) continue;
    out[v * 3 + 2] = out[v * 3 + 2]! + (rim[v]! / 255) * (drawn(out[v * 3]!, out[v * 3 + 1]!) - base[v]!);
  }
  return out;
}

/** The edges of the rim that belong to one triangle only, as pairs in the triangle's order. */
export function rimEdges(triangles: ArrayLike<number>, rim: Uint8Array): number[] {
  const n = rim.length;
  const seen = new Map<number, number>();
  for (let t = 0; t < triangles.length; t += 3) {
    for (let e = 0; e < 3; e++) {
      const a = triangles[t + e]!;
      const b = triangles[t + ((e + 1) % 3)]!;
      if (rim[a] !== 255 || rim[b] !== 255) continue;
      const key = a < b ? a * n + b : b * n + a;
      seen.set(key, seen.has(key) ? -1 : a * n + b);
    }
  }
  const out: number[] = [];
  for (const v of seen.values()) if (v >= 0) out.push(Math.floor(v / n), v % n);
  return out;
}

/** Normal of each point, weighted by the area of its triangles. Triangles are counter-clockwise seen from outside. */
export function vertexNormals(positions: Float32Array, triangles: ArrayLike<number>): Float32Array {
  const n = new Float32Array(positions.length);
  for (let t = 0; t < triangles.length; t += 3) {
    const a = triangles[t]! * 3;
    const b = triangles[t + 1]! * 3;
    const c = triangles[t + 2]! * 3;
    const ux = positions[b]! - positions[a]!;
    const uy = positions[b + 1]! - positions[a + 1]!;
    const uz = positions[b + 2]! - positions[a + 2]!;
    const vx = positions[c]! - positions[a]!;
    const vy = positions[c + 1]! - positions[a + 1]!;
    const vz = positions[c + 2]! - positions[a + 2]!;
    const x = uy * vz - uz * vy;
    const y = uz * vx - ux * vz;
    const z = ux * vy - uy * vx;
    for (const v of [a, b, c]) {
      n[v] = n[v]! + x;
      n[v + 1] = n[v + 1]! + y;
      n[v + 2] = n[v + 2]! + z;
    }
  }
  for (let v = 0; v < n.length; v += 3) {
    const l = Math.hypot(n[v]!, n[v + 1]!, n[v + 2]!);
    if (l > 0) {
      n[v] = n[v]! / l;
      n[v + 1] = n[v + 1]! / l;
      n[v + 2] = n[v + 2]! / l;
    } else n[v + 2] = 1;
  }
  return n;
}

export interface Skirt {
  /** For each new point: the point of the surface it hangs from. */
  from: number[];
  /** x, y, z of the new points. */
  positions: number[];
  /** Triangles that use surface points and, from `first` on, the new ones. */
  triangles: number[];
}

/** A wall of `depth` metres under the rim, to hide what the fit of the rim leaves open. */
export function skirtOf(positions: Float32Array, edges: number[], first: number, depth: number): Skirt {
  const under = new Map<number, number>();
  const out: Skirt = { from: [], positions: [], triangles: [] };
  const below = (v: number): number => {
    let u = under.get(v);
    if (u === undefined) {
      u = first + out.from.length;
      under.set(v, u);
      out.from.push(v);
      out.positions.push(positions[v * 3]!, positions[v * 3 + 1]!, positions[v * 3 + 2]! - depth);
    }
    return u;
  };
  for (let e = 0; e < edges.length; e += 2) {
    const a = edges[e]!;
    const b = edges[e + 1]!;
    const bu = below(b);
    out.triangles.push(a, below(a), bu, a, bu, b);
  }
  return out;
}
