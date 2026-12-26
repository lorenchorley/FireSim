// Adds views for the embers to a finished page of build-looks-page.mjs: "Where an ember lit a fire", and "In the embers".
//   node looks-page/ember-views.mjs PAGE.html
import { readFileSync, writeFileSync } from 'node:fs';

/** Runs in the page. window.__emberView(kind, far, high, side): the camera looks at the newest fire of an ember, or at the thickest embers. */
function views() {
  window.__emberView = (kind, far, high, side = 60) => {
    const { view } = window.__looksPage;
    const { snap, hf, rig } = view;
    let at = null;
    if (kind === 'spot') {
      const s = snap.spotFires[snap.spotFires.length - 1];
      if (!s) return false;
      // From beside the way of the ember, so that the way is seen.
      const back = s.sourceX === undefined ? 0 : Math.atan2(s.sourceX - s.x, s.sourceY - s.y);
      const z = hf.heightAt(s.x, s.y);
      // The first side from which no ridge hides the fire; if there is none, the one with the clearest sight.
      let clearest = -Infinity;
      for (const turn of [side, -side, 90, -90, 120, -120, 30, -30, 150, -150, 180, 0]) {
        const a = back + ((180 - turn) * Math.PI) / 180;
        let clear = Infinity;
        for (let i = 1; i < 20; i++) {
          const u = i / 20;
          clear = Math.min(clear, z + 4 + high * u - hf.heightAt(s.x + far * u * Math.sin(a), s.y + far * u * Math.cos(a)));
        }
        if (clear > clearest) (clearest = clear), (at = [s.x, s.y, z + 0.06 * far, a]);
        if (clear > 0) break;
      }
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
    rig.camera.position.set(ex, Math.max(z + high, hf.heightAt(ex, ey) + 6), -ey);
    rig.controls.update();
    return true;
  };
  const add = (text, act) => {
    const b = document.createElement('button');
    b.textContent = text;
    b.onclick = () => act() || (document.getElementById('facts').textContent = 'No ember has lit a fire yet at this time: move the slider to the right.');
    document.getElementById('v-wide').after(b);
  };
  add('In the embers', () => window.__emberView('cloud', 160, 25));
  add('Where an ember lit a fire', () => window.__emberView('spot', 260, 110));
}

const file = process.argv[2];
const html = readFileSync(file, 'utf8');
if (html.includes('__emberView')) throw new Error('The page has these views already.');
writeFileSync(file, html.replace(/<\/html>\s*$/, () => `<script>(${views})()</script>\n</html>\n`));
console.log(`${file}: views for the embers added`);
