/**
 * Draws the section averaged along the fire front on a canvas. The numbers come from C# (Fs.App/Analysis/FrontSection.cs): this
 * file only colours them, draws the arrows and the ground, and interpolates between the points of the table for the picture.
 */
import { SECTION, diverging } from './airColours';

export interface SectionFrame {
  /** Distances from the fire front (m), ahead of the fire positive, and heights above the ground (m), both rising. */
  distance: Float32Array;
  height: Float32Array;
  /** Mean ground height (m above sea level) at each distance. */
  ground: Float32Array;
  /** Mean air, row by row from the lowest height: along the section (m/s, positive ahead) and up. NaN: outside the model. */
  across: Float32Array;
  up: Float32Array;
  /** Upward speed of the last colour (m/s). */
  full: number;
}

export interface SectionLook {
  text: string;
  ground: string;
  groundEdge: string;
  arrow: string;
  halo: string;
  font: string;
}

const PAD = { left: 52, right: 14, top: 26, bottom: 40 };

const nice = (range: number, about: number): number => {
  const raw = range / about;
  const p = 10 ** Math.floor(Math.log10(raw));
  return [1, 2, 5, 10].map((m) => m * p).find((s) => s >= raw)!;
};

export function drawSection(canvas: HTMLCanvasElement, f: SectionFrame, look: SectionLook): void {
  const dpr = Math.min(3, window.devicePixelRatio || 1);
  const W = Math.max(200, canvas.clientWidth);
  const H = Math.max(140, canvas.clientHeight);
  canvas.width = Math.round(W * dpr);
  canvas.height = Math.round(H * dpr);
  const c = canvas.getContext('2d')!;
  c.scale(dpr, dpr);
  c.clearRect(0, 0, W, H);
  c.font = look.font;
  const nx = f.distance.length;
  const nz = f.height.length;
  const d0 = f.distance[0]!;
  const d1 = f.distance[nx - 1]!;
  let low = Infinity;
  let high = -Infinity;
  for (const g of f.ground) {
    if (!Number.isFinite(g)) continue;
    low = Math.min(low, g);
    high = Math.max(high, g);
  }
  if (!Number.isFinite(low)) return;
  const bottom = low - 0.06 * (high - low + f.height[nz - 1]!);
  const top = low + f.height[nz - 1]!;
  const X = (d: number): number => PAD.left + ((d - d0) / (d1 - d0)) * (W - PAD.left - PAD.right);
  const Y = (z: number): number => H - PAD.bottom - ((z - bottom) / (top - bottom)) * (H - PAD.top - PAD.bottom);

  // Upward speed as colour: a small picture with one point per table value, smoothed when it is enlarged, column by column on the ground.
  const strip = document.createElement('canvas');
  strip.width = 1;
  strip.height = nz;
  const sc = strip.getContext('2d')!;
  c.save();
  c.beginPath();
  c.rect(PAD.left, PAD.top, W - PAD.left - PAD.right, H - PAD.top - PAD.bottom);
  c.clip();
  const fine = 3;
  for (let i = 0; i < (nx - 1) * fine; i++) {
    const a = Math.floor(i / fine);
    const t = (i + 0.5) / fine - a;
    const img = sc.createImageData(1, nz);
    for (let k = 0; k < nz; k++) {
      const p = f.up[k * nx + a]!;
      const q = f.up[k * nx + a + 1]!;
      const v = Number.isNaN(p) ? q : Number.isNaN(q) ? p : p + (q - p) * t;
      if (Number.isNaN(v)) continue;
      const col = diverging(SECTION, v / f.full);
      const o = (nz - 1 - k) * 4;
      for (let m = 0; m < 3; m++) img.data[o + m] = Math.round(col[m]! * 255);
      img.data[o + 3] = 255;
    }
    sc.putImageData(img, 0, 0);
    const g = f.ground[a]! + (f.ground[a + 1]! - f.ground[a]!) * t;
    if (!Number.isFinite(g)) continue;
    const x = X(d0 + ((d1 - d0) * i) / ((nx - 1) * fine));
    const yLow = Y(g + f.height[0]!);
    const yHigh = Y(g + f.height[nz - 1]!);
    c.drawImage(strip, 0, 0, 1, nz, x, yHigh, (W - PAD.left - PAD.right) / ((nx - 1) * fine) + 0.7, yLow - yHigh);
  }

  // Arrows: direction and length of the mean air. The two axes have different scales, so the arrow follows the picture.
  const every = Math.max(1, Math.round(((nx - 1) * 34) / (W - PAD.left - PAD.right)));
  const px = (W - PAD.left - PAD.right) / (d1 - d0);
  const pz = (H - PAD.top - PAD.bottom) / (top - bottom);
  let fastest = 0;
  for (let k = 0; k < nx * nz; k++) if (Number.isFinite(f.up[k]!)) fastest = Math.max(fastest, Math.hypot(f.across[k]! * px, f.up[k]! * pz));
  const scale = fastest > 0 ? 30 / fastest : 0;
  for (const pass of [0, 1]) {
    c.strokeStyle = pass ? look.arrow : look.halo;
    c.lineWidth = pass ? 1.4 : 3.6;
    c.lineCap = 'round';
    c.beginPath();
    for (let i = Math.floor(every / 2); i < nx; i += every) {
      let lastY = Infinity;
      for (let k = 0; k < nz; k++) {
        const o = k * nx + i;
        const y = Y(f.ground[i]! + f.height[k]!);
        if (!Number.isFinite(f.up[o]!) || lastY - y < 20) continue;
        lastY = y;
        const dx = f.across[o]! * px * scale;
        const dy = -f.up[o]! * pz * scale;
        const len = Math.hypot(dx, dy);
        if (len < 2.5) continue;
        const x0 = X(f.distance[i]!) - dx / 2;
        const y0 = y - dy / 2;
        const x1 = x0 + dx;
        const y1 = y0 + dy;
        const head = Math.min(5, len * 0.4);
        const angle = Math.atan2(dy, dx);
        c.moveTo(x0, y0);
        c.lineTo(x1, y1);
        for (const side of [2.6, -2.6]) {
          c.moveTo(x1, y1);
          c.lineTo(x1 + head * Math.cos(angle + side), y1 + head * Math.sin(angle + side));
        }
      }
    }
    c.stroke();
  }

  // The mean ground.
  c.beginPath();
  // Only where the model has ground: nothing is drawn beyond it.
  const known = [...f.distance.keys()].filter((i) => Number.isFinite(f.ground[i]!));
  c.moveTo(X(f.distance[known[0]!]!), Y(bottom));
  for (const i of known) c.lineTo(X(f.distance[i]!), Y(f.ground[i]!));
  c.lineTo(X(f.distance[known.at(-1)!]!), Y(bottom));
  c.closePath();
  c.fillStyle = look.ground;
  c.fill();
  c.strokeStyle = look.groundEdge;
  c.lineWidth = 2;
  c.stroke();
  c.restore();

  // The fire front: a line and a word, so that it does not depend on a colour.
  c.fillStyle = look.text;
  c.strokeStyle = look.text;
  c.setLineDash([5, 4]);
  c.lineWidth = 1.5;
  c.beginPath();
  c.moveTo(X(0), PAD.top - 4);
  c.lineTo(X(0), H - PAD.bottom);
  c.stroke();
  c.setLineDash([]);
  c.textAlign = 'center';
  c.fillText('Fire front', X(0), PAD.top - 10);
  c.textAlign = 'left';
  c.fillText('Behind the fire', PAD.left, PAD.top - 10);
  c.textAlign = 'right';
  c.fillText('Ahead of the fire', W - PAD.right, PAD.top - 10);

  c.textAlign = 'center';
  const dx = nice(d1 - d0, W / 90);
  for (let d = Math.ceil(d0 / dx) * dx; d <= d1; d += dx) {
    const word = d === 0 ? '0' : `${Math.abs(d)} m`;
    c.fillText(word, Math.min(X(d), W - 2 - c.measureText(word).width / 2), H - PAD.bottom + 16); // the last word stays on the canvas
  }
  c.fillText('Distance from the front', (PAD.left + W - PAD.right) / 2, H - 6);
  c.textAlign = 'right';
  const dz = nice(top - bottom, H / 60);
  for (let z = Math.ceil(bottom / dz) * dz; z <= top; z += dz) c.fillText(`${z}`, PAD.left - 6, Y(z) + 4);
  c.save();
  c.translate(12, (PAD.top + H - PAD.bottom) / 2);
  c.rotate(-Math.PI / 2);
  c.textAlign = 'center';
  c.fillText('Height above sea level (m)', 0, 0);
  c.restore();
}
