// Adds views for the embers to a finished page of build-looks-page.mjs: "Where an ember lit a fire", and "In the embers".
//   node looks-page/ember-views.mjs PAGE.html
import { readFileSync, writeFileSync } from 'node:fs';

/** Runs in the page. window.__emberView(kind, far, high, side): the camera looks at the newest fire of an ember (spot), at the thickest embers (cloud), at the flames, at embers on the ground, or at a cliff edge. */
function views() {
  window.__emberView = (kind, far, high, side = 60) => {
    const { view } = window.__looksPage;
    const { snap, hf, rig } = view;
    let at = null;
    // The first side from which no ridge hides the place; if there is none, the one with the clearest sight.
    const free = (px, py, from, over) => {
      const pz = hf.heightAt(px, py);
      let clearest = -Infinity;
      let best = from;
      for (const turn of [side, -side, 90, -90, 120, -120, 30, -30, 150, -150, 180, 0]) {
        const b = from - (turn * Math.PI) / 180;
        const end = Math.max(pz + high, hf.heightAt(px + far * Math.sin(b), py + far * Math.cos(b)) + 6);
        let clear = Infinity;
        for (let i = 1; i < 20; i++) {
          const u = i / 20;
          clear = Math.min(clear, pz + over + (end - pz - over) * u - hf.heightAt(px + far * u * Math.sin(b), py + far * u * Math.cos(b)));
        }
        if (clear > clearest) (clearest = clear), (best = b);
        if (clear > 0) break;
      }
      return best;
    };
    if (kind === 'spot') {
      const s = snap.spotFires[snap.spotFires.length - 1];
      if (!s) return false;
      // From beside the way of the ember, so that the way is seen.
      const back = s.sourceX === undefined ? 0 : Math.atan2(s.sourceX - s.x, s.sourceY - s.y);
      at = [s.x, s.y, hf.heightAt(s.x, s.y) + 0.06 * far, free(s.x, s.y, back + Math.PI, 4)];
    } else if (kind === 'flames') {
      const g = snap.fire.grid;
      let best = 0;
      for (let k = 0; k < g.nx * g.ny; k++) {
        if (snap.time - snap.fire.arrivalTime[k] >= 90 || !(snap.fire.arrivalTime[k] <= snap.time) || !(snap.fire.intensity[k] > best)) continue;
        const [x, y] = [g.x0 + (k % g.nx) * g.cellSize, g.y0 + Math.floor(k / g.nx) * g.cellSize];
        (best = snap.fire.intensity[k]), (at = [x, y, hf.heightAt(x, y) + 0.1 * far, 0]);
      }
      if (!at) return false;
      at[3] = free(at[0], at[1], 0, 10);
    } else if (kind === 'ground') {
      // Many landings, strong wind, gentle ground, and a little way from the fire.
      const g = snap.fire.grid;
      const landing = snap.layers?.landing;
      const w = new Float32Array(3);
      const step = Math.ceil(70 / g.cellSize);
      let best = 0;
      for (let j = step; landing && j < g.ny - step; j++) {
        for (let i = step; i < g.nx - step; i++) {
          const k = j * g.nx + i;
          if (!(landing[k] > 0)) continue;
          const [x, y] = [g.x0 + i * g.cellSize, g.y0 + j * g.cellSize];
          const z = hf.heightAt(x, y);
          const slope = Math.max(...[[40, 0], [-40, 0], [0, 40], [0, -40]].map(([a, b]) => Math.abs(hf.heightAt(x + a, y + b) - z))) / 40;
          view.sampler.wind(x, y, z + 10, 10, w);
          const score = landing[k] ** 0.3 * Math.max(0, Math.hypot(w[0], w[1]) - 7) * Math.max(0, 0.35 - slope);
          if (score <= best) continue;
          let burnt = false;
          for (let b = -step; b <= step; b++) for (let a = -step; a <= step; a++) if (snap.fire.arrivalTime[k + b * g.nx + a] <= snap.time) burnt = true;
          if (!burnt) (best = score), (at = [x, y, z + 1, Math.atan2(w[0], w[1])]);
        }
      }
      if (!at) return false;
      at[3] = free(at[0], at[1], at[3], 1);
    } else if (kind === 'edge') {
      // Where the look itself (J10) has put most of its embers: it must be on, and drawn once.
      let mesh = null;
      view.scene.traverse((o) => o.name === 'j10 edge' && (mesh = o));
      const n = mesh?.geometry.instanceCount ?? 0;
      if (!n) return false;
      const d = mesh.geometry.attributes.aNow.data.array;
      let best = -1;
      for (let i = 0; i < n; i += 5) {
        let near = 0;
        for (let k = 0; k < n; k++) if (Math.hypot(d[k * 22] - d[i * 22], d[k * 22 + 1] - d[i * 22 + 1]) < 50) near++;
        if (near > best) (best = near), (at = [d[i * 22], d[i * 22 + 1], d[i * 22 + 2] - 0.05 * far, Math.atan2(d[i * 22 + 4], d[i * 22 + 5])]);
      }
      // Seen from the side to which they fall.
      at[3] = free(at[0], at[1], at[3], -10);
    } else {
      // The ember that has the most others near it.
      const { count, data } = snap.embers;
      let best = -1;
      for (let i = 0; i < count; i += 7) {
        let near = 0;
        for (let k = 0; k < count; k++) if (Math.hypot(data[k * 4] - data[i * 4], data[k * 4 + 1] - data[i * 4 + 1], data[k * 4 + 2] - data[i * 4 + 2]) < 60) near++;
        if (near > best) (best = near), (at = [data[i * 4], data[i * 4 + 1], data[i * 4 + 2], (side * Math.PI) / 180]);
      }
      if (!at) return false;
    }
    const [x, y, z, a] = at;
    const ex = x + far * Math.sin(a);
    const ey = y + far * Math.cos(a);
    rig.controls.target.set(x, z, -y);
    rig.camera.position.set(ex, Math.max(z + high, hf.heightAt(ex, ey) + (kind === 'ground' ? 2.5 : 6)), -ey);
    rig.controls.update();
    return true;
  };
  const add = (text, act) => {
    const b = document.createElement('button');
    b.textContent = text;
    b.onclick = () => act() || (document.getElementById('facts').textContent = 'Not to be seen at this time, or its look is not on: move the slider, or switch the look on.');
    document.getElementById('v-wide').after(b);
  };
  add('Over a cliff edge', () => window.__emberView('edge', 260, 40, 30));
  add('Embers on the ground', () => window.__emberView('ground', 40, 8, 90));
  add('Close to the flames', () => window.__emberView('flames', 150, 30));
  add('In the embers', () => window.__emberView('cloud', 160, 25));
  add('Where an ember lit a fire', () => window.__emberView('spot', 260, 110));
}

const file = process.argv[2];
const html = readFileSync(file, 'utf8');
if (html.includes('__emberView')) throw new Error('The page has these views already.');
writeFileSync(file, html.replace(/<\/html>\s*$/, () => `<script>(${views})()</script>\n</html>\n`));
console.log(`${file}: views for the embers added`);
