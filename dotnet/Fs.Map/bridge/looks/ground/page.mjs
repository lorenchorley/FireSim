// The looks page (build-looks-page.mjs) with the places from which the looks of the ground are judged, as buttons and as cam=... in the address.
//   node bridge/looks/ground/page.mjs RUN_FOLDER OUT.html [TIME,TIME,...]        from dotnet/Fs.Map
import { execFileSync } from 'node:child_process';
import { readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const [run, out, ...times] = process.argv.slice(2);
execFileSync(process.execPath, [fileURLToPath(new URL('../../../build-looks-page.mjs', import.meta.url)), run, out, ...times], { stdio: 'inherit' });

const extra = () => {
  const params = new URLSearchParams(location.hash.slice(1));
  const num = (q, name, other) => Number(q?.[name] ?? params.get(name) ?? other);
  const start = () => {
    const page = window.__looksPage;
    if (!page) return setTimeout(start, 100);
    const { view, map } = page;
    const place = (eye, to) => {
      view.rig.controls.target.set(to[0], to[2], -to[1]);
      view.rig.camera.position.set(eye[0], eye[2], -eye[1]);
      view.rig.controls.update();
      view.dirty = true;
    };
    const cells = () => {
      const f = view.snap.fire, g = f.grid, list = [];
      for (let k = 0; k < g.nx * g.ny; k++) {
        const age = view.snap.time - f.arrivalTime[k];
        if (age >= 0) list.push({ k, age, x: g.x0 + (k % g.nx) * g.cellSize, y: g.y0 + Math.floor(k / g.nx) * g.cellSize, i: f.intensity[k] });
      }
      return list;
    };
    const high = (x, y) => view.hf.heightAt(x, y);
    const cams = {
      // The whole burnt ground, from the south, 40 degrees down.
      above(q) {
        const all = cells(), x = all.reduce((s, c) => s + c.x, 0) / all.length, y = all.reduce((s, c) => s + c.y, 0) / all.length;
        const size = Math.sqrt(all.length) * view.snap.fire.grid.cellSize * num(q, 'zoom', 1.1);
        const a = (num(q, 'from', 180) * Math.PI) / 180;
        place([x + size * Math.sin(a), y + size * Math.cos(a), high(x, y) + 0.85 * size], [x, y, high(x, y)]);
      },
      // Over ground that does not burn yet, looking back at the strongest part of the front (off, up: metres away and above it).
      ahead(q) {
        const f = view.snap.fire, off = num(q, 'off', 160), g = view.hf.grid;
        const from = (c) => { const a = ((f.spreadDir[c.k] + num(q, 'turn', 35)) * Math.PI) / 180; return [c.x + off * Math.sin(a), c.y + off * Math.cos(a)]; };
        // The view needs land on all sides, and the way to the front must be free.
        const good = ([x, y], c) => x > g.x0 + 500 && y > g.y0 + 500 && x < g.x0 + g.nx * g.cellSize - 500 && y < g.y0 + g.ny * g.cellSize - 500 && Math.abs(high(x, y) - high(c.x, c.y)) < 0.4 * off;
        const hot = cells().filter((c) => c.age < 90 && good(from(c), c)).sort((a, b) => b.i - a.i)[0] ?? cells()[0], eye = from(hot);
        place([...eye, Math.max(high(...eye), high(hot.x, hot.y)) + num(q, 'up', 30)], [hot.x, hot.y, high(hot.x, hot.y) + 5]);
      },
      // Anywhere: eye=EAST,NORTH,UP,AZIMUTH,DOWN as on the looks page (metres, metres over the ground, degrees).
      free(q) {
        const [x, y, up, azimuth, down] = (q?.eye ?? params.get('eye') ?? '0,0,50,0,20').split(',').map(Number), a = (azimuth * Math.PI) / 180, d = (down * Math.PI) / 180;
        const z = high(x, y) + up;
        place([x, y, z], [x + 20 * Math.sin(a) * Math.cos(d), y + 20 * Math.cos(a) * Math.cos(d), z - 20 * Math.sin(d)]);
      },
      // Where the fire was strongest and left no crowns, at least "age" minutes ago (az, up, down: degrees, metres, degrees).
      old(q) {
        const f = view.snap.fire, { nx, ny } = f.grid, near = [-nx - 1, -nx, -nx + 1, -1, 0, 1, nx - 1, nx, nx + 1];
        const inside = (k) => k % nx > 15 && k % nx < nx - 15 && k > 15 * nx && k < (ny - 15) * nx;
        const heat = (c) => Math.min(...near.map((d) => (f.arrivalTime[c.k + d] <= view.snap.time ? f.intensity[c.k + d] : 0)));
        const c = cells().filter((e) => e.age > 60 * num(q, 'age', 120) && inside(e.k)).map((e) => ({ ...e, h: heat(e) })).sort((a, b) => b.h - a.h)[0];
        this.free({ eye: [c.x, c.y, num(q, 'up', 4), num(q, 'az', 110), num(q, 'down', 6)].join(',') });
      },
      // A person on ground that the fire passed some time ago (age, minutes), looking at the front.
      burnt(q) {
        const all = cells(), want = 60 * num(q, 'age', 12);
        const fresh = all.filter((c) => c.age < 200);
        const cost = (c) => Math.abs(c.age - want) / 60 + Math.min(...fresh.map((f) => Math.hypot(f.x - c.x, f.y - c.y))) / 60;
        const here = all.filter((c) => c.age > 0.5 * want).sort((a, b) => cost(a) - cost(b))[0] ?? all[0];
        const to = fresh.sort((a, b) => Math.hypot(a.x - here.x, a.y - here.y) - Math.hypot(b.x - here.x, b.y - here.y))[0] ?? all[all.length - 1];
        const d = Math.hypot(to.x - here.x, to.y - here.y) || 1, up = num(q, 'up', 5);
        const at = [here.x + ((to.x - here.x) * 22) / d, here.y + ((to.y - here.y) * 22) / d];
        place([here.x, here.y, high(here.x, here.y) + up], [at[0], at[1], high(...at) + 0.2 * up]);
      },
    };
    const bar = document.getElementById('v-wide');
    for (const [id, name] of [['ahead', 'Before the front'], ['burnt', 'On the burnt ground'], ['above', 'From above']]) {
      const b = document.createElement('button');
      b.textContent = name;
      b.onclick = () => cams[id]();
      bar.after(b);
    }
    const night = document.createElement('button');
    night.textContent = params.get('night') ? 'Day' : 'Night';
    night.onclick = () => {
      if (params.get('night')) params.delete('night');
      else params.set('night', '1');
      params.set('looks', map.lookStats()?.on.join(',') ?? '');
      location.hash = params.toString();
      location.reload();
    };
    document.getElementById('play').after(night);
    const kind = params.get('cam');
    if (kind) cams[kind]();
    page.times = () => __RUN_TIMES__;
    page.cams = cams;
  };
  start();
};
// The times that the page holds, in its order: the page keeps them to itself.
const all = readdirSync(run).flatMap((f) => f.match(/^snap-(\d+)\.bin$/)?.[1] ?? []).map(Number).sort((a, b) => a - b);
const shown = times[0] ? times[0].split(',').map(Number).filter((t) => all.includes(t)) : all.slice(-6);
writeFileSync(out, readFileSync(out, 'utf8').replace('</html>', () => `<script>(${extra.toString().replace('__RUN_TIMES__', JSON.stringify(shown))})();</script>\n</html>`));
