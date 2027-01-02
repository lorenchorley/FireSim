/**
 * The page that shows and measures the looks with recorded values of a run, in one file without a network (build-looks-page.mjs).
 * In the address, after #, or in window.__looksHash set by a script before this one: looks=g4,g9  t=900 (nearest recorded time)  view=near|wide|inside  detail=0..3  night=1  measure=1  bar=0
 * size=1280x720 (pixels of the picture)  demo=fuels (changed values, to see the three colours of smoke)
 * hours=6.5 (the run starts that much later than recorded: another height of the sun)
 * cover=80 humidity=90 (other weather for the sky only: clouds and humidity in per cent)  view=under (on the ground, downwind of the fire)
 * views=near,wide (the views that are measured)  view=smoke (on the ground inside the smoke)
 * overlay=slope (a coloured layer of the map on the ground)
 * sets=g15.j11.j15~g15.j11.j15.k2 repeat=6 (what "Measure the local trees" compares, in turn; at the shown place, or at views=)
 * eye=EAST,NORTH,UP,AZIMUTH,DOWN (a free view: metres, metres over the ground, degrees)  view=level (the app's eye level, at this place, UP and DOWN are not used)
 */
import { createMap } from '../bridge/bridge';
import { cleanLooks, LOOKS, VIEWS } from '../bridge/looks/looks';
import type { SceneView } from '../../../src/render/SceneView';
import { fireLight, nearestFire } from '../bridge/looks/sky/fireLight';
import { lossAt } from '../bridge/looks/sky/smokeShade';
import { smokeFromAir } from '../bridge/looks/volume/smokeField';
import { fireCentroid } from '../../../src/render/fields';
import { decodeValue, encodeValue } from '../../../src/sim/remote/codec';
import { keepSitePhoto } from '../../../src/ui/imagery';

/* eslint-disable @typescript-eslint/no-explicit-any */
interface Packed {
  run: string;
  init: string;
  snaps: { t: number; data: string }[];
  photo: { site: string; meta: unknown; jpg: string } | null;
}
declare const __RUN__: Packed;

const bytes = (b64: string): Uint8Array<ArrayBuffer> => Uint8Array.from(atob(b64), (c) => c.charCodeAt(0));
const open = async (b64: string): Promise<Uint8Array> => new Uint8Array(await new Response(new Blob([bytes(b64)]).stream().pipeThrough(new DecompressionStream('gzip'))).arrayBuffer());
const el = (id: string): HTMLElement => document.getElementById(id)!;
const say = (text: string): void => void (el('facts').textContent = text);

const params = new URLSearchParams(((window as any).__looksHash ?? location.hash).replace(/^#/, ''));
/** Every look, without the other ways to see the map (heat camera, ...). */
const EVERYTHING = cleanLooks(LOOKS.map((l) => l.id)).filter((id) => !VIEWS.has(id));

async function main(): Promise<void> {
  const packed = __RUN__;
  const base = 'https://photo.invalid/';
  if (packed.photo) {
    const { site, meta, jpg } = packed.photo;
    const read = window.fetch.bind(window);
    window.fetch = (input, init) => (String(input).startsWith(base) ? Promise.resolve(String(input).endsWith('imagery.json') && String(input).includes(site) ? new Response(JSON.stringify(meta)) : new Response(null, { status: 404 })) : read(input, init));
    keepSitePhoto(site, URL.createObjectURL(new Blob([bytes(jpg)], { type: 'image/jpeg' })));
  }
  // A fixed number of pixels, whatever the window and the zoom of the screen: figures of two computers can then be compared.
  let view: any = null;
  const setSize = (text: string): void => {
    const size = text.split('x').map(Number);
    const ratio = view ? view.renderer.getPixelRatio() : devicePixelRatio;
    // The view lowers its own number of pixels when it is slow: not while a size is asked for.
    if (view) view.opts.fixedDpr = size.length === 2;
    Object.assign(el('map').style, size.length === 2 ? { inset: 'auto', left: '0', top: '0', width: `${size[0]! / ratio}px`, height: `${size[1]! / ratio}px` } : { inset: '0', width: '', height: '' });
  };
  setSize(params.get('size') ?? '');
  const map = createMap(el('map'), { kind: '3d', quality: (params.get('quality') as 'low' | null) ?? 'high', assetBase: base, debug: true, looks: [] }, null);
  const init = decodeValue(await open(packed.init)) as any;
  const scenario = init.scenario ?? init;
  await map.setScenario(encodeValue({ scenario, demoSiteId: packed.photo?.site }));
  map.setLayers({ insightMarkers: false, isochroneMinutes: 0, wind: 'off', embers: params.get('embers') !== '0', vegetation: params.get('trees') !== '0', ...(params.get('overlay') ? { overlay: params.get('overlay') } : {}) } as any);
  view = (window as any).__firesim.view as SceneView;
  setSize(params.get('size') ?? '');
  // The recorded runs start at noon, those of four hours at 14:00 (summer time in the east of Australia).
  const begins = (scenario.startTime / 3600e3 + 11) % 24;
  const setHour = (hour: number): void => {
    view.setStartTime(scenario.startTime + (hour - begins) * 3600e3);
    (el('hour') as HTMLInputElement).value = String(hour);
    el('clock').textContent = ` ${Math.floor(hour)}:${String(Math.round((hour % 1) * 60)).padStart(2, '0')}`;
  };
  setHour(begins + (params.get('night') ? 12 : Number(params.get('hours') ?? 0)));
  const snaps = await Promise.all(packed.snaps.map(async (s) => {
    const m = decodeValue(await open(s.data)) as any;
    const snap = m.snapshot ?? m;
    for (const [name, key] of [['cover', 'cloudCover'], ['humidity', 'relativeHumidity']] as const) if (params.get(name)) snap.stats.weather = { ...snap.stats.weather, [key]: Number(params.get(name)) };
    return { t: s.t, snap };
  })); // prettier-ignore

  // Made up, only to look at H6: the south third of the fire burns weakly in damp forest, the middle third weakly in grass.
  if (params.get('demo') === 'fuels') {
    document.title = 'CHANGED VALUES: three fuels';
    for (const { snap } of snaps) {
      const { grid: g, arrivalTime, intensity } = snap.fire;
      const reached = [...arrivalTime.keys()].filter((k: number) => snap.time - arrivalTime[k] >= 0 && snap.time - arrivalTime[k] < 900).map((k: number) => Math.floor(k / g.nx));
      const low = Math.min(...reached);
      const third = (Math.max(...reached) - low + 1) / 3;
      for (let k = 0; k < arrivalTime.length; k++) {
        const part = Math.floor((Math.floor(k / g.nx) - low) / third);
        if (part < 2) intensity[k] = Math.min(intensity[k], 1500);
        if (part < 1) snap.moisture[k] = 25;
        if (part === 1) (view as any).fuel.type[k] = 2;
      }
    }
  }

  let at = 0;
  const show = (i: number): void => {
    at = i;
    map.update(encodeValue(snaps[i]!.snap));
    el('time').textContent = `${Math.round(snaps[i]!.t / 60)} min`;
    (el('slider') as HTMLInputElement).value = String(i);
    (el('go') as HTMLSelectElement).value = String(i);
  };
  const look = (kind: string): void => {
    const s = snaps[at]!.snap;
    const c = fireCentroid(s.fire, s.time) ?? { x: 0, y: 0 };
    let best = -1;
    let x = c.x;
    let y = c.y;
    // The hottest place that the front has just reached, seen from the side of the wind.
    const g = s.fire.grid;
    for (let k = 0; k < g.nx * g.ny; k++) {
      const age = s.time - s.fire.arrivalTime[k];
      const now = age >= 0 ? s.fire.intensity[k] * Math.exp(-age / 40) : 0;
      if (now <= best) continue;
      best = now;
      x = g.x0 + (k % g.nx) * g.cellSize;
      y = g.y0 + Math.floor(k / g.nx) * g.cellSize;
    }
    const rig = (view as any).rig;
    const stand = (ex: number, ey: number, up: number, az: number, down: number): void => {
      const z = (view as any).hf.heightAt(ex, ey) + up;
      const a = (az * Math.PI) / 180;
      const d = (down * Math.PI) / 180;
      rig.controls.target.set(ex + 300 * Math.sin(a) * Math.cos(d), z - 300 * Math.sin(d), -(ey + 300 * Math.cos(a) * Math.cos(d)));
      rig.camera.position.set(ex, z, -ey);
      rig.controls.update();
    };
    const eye5 = params.get('eye')?.split(',').map(Number);
    if (kind === 'free' && eye5?.length === 5) return stand(eye5[0]!, eye5[1]!, eye5[2]!, eye5[3]!, eye5[4]!);
    if (kind === 'level' && eye5?.length === 5) {
      const a = (eye5[3]! * Math.PI) / 180;
      rig.setMode('ground', { user: [eye5[0]!, eye5[1]!], lookAt: [eye5[0]! + 200 * Math.sin(a), eye5[1]! + 200 * Math.cos(a)] });
      (view as any).vegetation?.setNearCull(24); // as SceneView.setViewMode
      return;
    }
    if (kind === 'smoke' && s.atmosphere) {
      // On the ground in the thickest smoke that lies at least 250 m from the flames, looking to the fire.
      const f = smokeFromAir(s.atmosphere, (view as any).atmBase);
      const burning = fireLight(s.fire, s.time);
      if (f && burning) {
        let most = -1;
        let at: [number, number] = [c.x, c.y];
        for (let i = 0; i < f.nx * f.ny; i++) {
          const px = f.place[0] + (((i % f.nx) + 0.5) * f.place[2]) / f.nx;
          const py = f.place[1] + ((Math.floor(i / f.nx) + 0.5) * f.place[3]) / f.ny;
          const [fx, fy] = nearestFire(burning, px, py);
          const loss = Math.hypot(px - fx, py - fy) < 250 ? 0 : lossAt(f, px, py, (view as any).hf.heightAt(px, py) + 4);
          if (loss > most) [most, at] = [loss, [px, py]];
        }
        const [fx, fy] = nearestFire(burning, ...at);
        return stand(...at, Number(params.get('high') ?? 4), (Math.atan2(fx - at[0], fy - at[1]) * 180) / Math.PI, Number(params.get('down') ?? -4));
      }
    }
    if (kind === 'under') {
      const from = (s.stats.weather.windDir10 * Math.PI) / 180;
      const way = Number(params.get('far') ?? 900);
      return stand(c.x - way * Math.sin(from), c.y - way * Math.cos(from), Number(params.get('high') ?? 12), s.stats.weather.windDir10, Number(params.get('down') ?? -4));
    }
    const ground = (view as any).hf.heightAt(x, y) as number;
    const [far, high] = kind === 'near' ? [Number(params.get('far') ?? 120), Number(params.get('high') ?? 38)] : kind === 'inside' ? [420, 160] : [2100, 900];
    // From the side of the middle of the area: there is ground under the camera.
    const angle = params.get('from') ? (Number(params.get('from')) * Math.PI) / 180 : Math.atan2(-x, -y);
    const ex = x + far * Math.sin(angle);
    const ey = y + far * Math.cos(angle);
    const eye = Math.max(ground + high, (view as any).hf.heightAt(ex, ey) + 12);
    rig.controls.target.set(x, ground + (kind === 'near' ? 6 : kind === 'inside' ? 60 : 250), -y);
    rig.camera.position.set(ex, eye, -ey);
    rig.controls.update();
  };

  const names = map.looks();
  const chosen = new Set((params.get('looks') ?? EVERYTHING.join()).split(',').filter(Boolean));
  for (const l of names.filter((n) => n.built)) {
    const label = document.createElement('label');
    const box = document.createElement('input');
    box.type = 'checkbox';
    box.checked = chosen.has(l.id);
    box.onchange = () => {
      if (box.checked) chosen.add(l.id);
      else chosen.delete(l.id);
      map.setLooks([...chosen]);
    };
    label.append(box, ` ${l.id.toUpperCase()} ${l.name}`);
    el('looks').append(label);
  }
  map.setLooks([...chosen]);
  if (params.get('detail')) map.setLookDetail(Number(params.get('detail')));
  const slider = el('slider') as HTMLInputElement;
  slider.max = String(snaps.length - 1);
  slider.oninput = () => show(Number(slider.value));
  const wanted = Number(params.get('t') ?? snaps[snaps.length - 1]!.t);
  show(snaps.reduce((b, s, i) => (Math.abs(s.t - wanted) < Math.abs(snaps[b]!.t - wanted) ? i : b), 0));
  look(params.get('view') ?? 'near');
  for (const k of ['near', 'inside', 'under', 'smoke', 'wide']) el(`v-${k}`).onclick = () => look(k);
  let playing: ReturnType<typeof setInterval> | null = null;
  el('play').onclick = () => {
    if (playing) {
      clearInterval(playing);
      playing = null;
    } else playing = setInterval(() => show((at + 1) % snaps.length), 1500);
    el('play').textContent = playing ? 'Stop' : 'Play';
  };
  const pick = (id: string, value: string, done: (v: string) => void): void => {
    const box = el(id) as HTMLSelectElement;
    box.value = value;
    box.onchange = () => done(box.value);
  };
  for (const [i, s] of snaps.entries()) (el('go') as HTMLSelectElement).add(new Option(`minute ${Math.round(s.t / 60)}`, String(i)));
  pick('go', String(at), (v) => (show(Number(v)), look('near')));
  pick('size', params.get('size') ?? '', setSize);
  pick('detail', params.get('detail') ?? '', (v) => map.setLookDetail(v === '' ? null : Number(v)));
  el('hour').oninput = () => (setHour(Number((el('hour') as HTMLInputElement).value)), show(at));
  if (params.get('bar') === '0') el('bar').style.display = 'none';

  const f = (v: number | null | undefined): string => (v === null || v === undefined ? '-' : v.toFixed(1));
  let measuring = false;
  // Today, flames (then with J1, J2, J4), smoke (then with J5), both without and with the smoke over the front (H4), everything of the page.
  const MEASURED: any[] = [[], ['g4', 'h1'], ['g4', 'h1', 'j1', 'j2', 'j4'], ['g9', 'h6', 'h7', 'j7'], ['g9', 'h6', 'h7', 'j5', 'j7'], ['g4', 'h1', 'g9', 'h6', 'h7', 'j7'], ['g4', 'h1', 'h4', 'g9', 'h6', 'h7', 'j7'], ['g4', 'h1', 'j1', 'j2', 'j4', 'h4', 'g9', 'h6', 'h7', 'j5', 'j7'], EVERYTHING];
  setInterval(() => {
    if (measuring) return;
    const s = map.lookStats();
    const q = map.stats() as { fps: number };
    say(s ? `drawn: ${s.drawn.join(' ') || 'today'} | ${f(s.fps ?? q.fps)} pictures/s | card: scene ${f(s.sceneMs)} ms, volume ${f(s.marchMs)} ms, joining ${f(s.composeMs)} ms | detail ${s.detail}, ${s.volume?.width}x${s.volume?.height} | ready after ${f(s.volume?.readyMs)} ms, data ${f(s.volume?.dataMs)} ms` : `today | ${q.fps} pictures/s`);
  }, 500);

  const measure = async (): Promise<unknown> => {
    measuring = true;
    const out: unknown[] = [];
    const info = (view as any).renderer.getContext();
    const ext = info.getExtension('WEBGL_debug_renderer_info');
    const card = ext ? String(info.getParameter(ext.UNMASKED_RENDERER_WEBGL)) : 'unknown';
    try {
      for (const kind of params.get('views')?.split(',') ?? ['near', 'smoke', 'inside', 'wide']) {
        look(kind);
        for (const detail of [0, 2]) {
          say(`Measuring ${kind}, detail ${detail} ...`);
          for (const c of await map.measureLooks(Number(params.get('frames') ?? 40), MEASURED, detail)) out.push({ view: kind, detail, ...c });
        }
      }
    } finally {
      map.setLookDetail((el('detail') as HTMLSelectElement).value === '' ? null : Number((el('detail') as HTMLSelectElement).value));
      measuring = false;
    }
    const cv = (view as any).renderer.domElement as HTMLCanvasElement;
    const result = { card, minute: Math.round(snaps[at]!.t / 60), picture: `${cv.width}x${cv.height}`, readyMs: map.lookStats()?.volume?.readyMs ?? null, lines: out };
    (window as any).__looksMeasured = result;
    el('result').textContent = JSON.stringify(result, null, 1);
    (el('result') as HTMLElement).style.display = 'block';
    return result;
  };
  // One set of looks against another, in turn, so that other work of the computer falls on both. First: how long the page waits while the plants are made.
  const measureTrees = async (): Promise<unknown> => {
    measuring = true;
    const sets = (params.get('sets') ?? 'g15.g17.j11.j15~g15.g17.j11.j15.k2').split('~').map((s) => s.split('.') as any);
    const counts = (): any => ({ ...view.scene.getObjectByName('look-plants')?.userData.counts });
    const frame = (): Promise<number> => new Promise((done) => requestAnimationFrame(done));
    const lines: any[] = [];
    const making = { seconds: 0, longestWait: 0, over33: 0, already: !!counts().place };
    try {
      say('Making the plants ...');
      map.setLooks(sets[0]);
      for (let i = 0; i < 120; i++) await frame();
      map.setLooks(sets[sets.length - 1]);
      const from = performance.now();
      for (let last = await frame(); !counts().place && last - from < 120e3; ) {
        const now = await frame();
        making.longestWait = Math.max(making.longestWait, now - last);
        if (now - last > 33.5) making.over33++;
        last = now;
      }
      making.seconds = (performance.now() - from) / 1000;
      for (const kind of params.get('views')?.split(',') ?? ['']) {
        if (kind) look(kind);
        for (let n = 0; n < Number(params.get('repeat') ?? 6); n++) for (const set of sets) {
          say(`Measuring ${kind} ${n + 1}: ${set.join(' ')} ...`);
          const [cost] = await map.measureLooks(Number(params.get('frames') ?? 40), [set], 0);
          map.setLooks(set);
          for (let i = 0; i < 3; i++) await frame();
          lines.push({ view: kind || 'shown', ...cost, plants: counts() });
        } // prettier-ignore
      }
    } finally {
      measuring = false;
    }
    const middle = (v: number[]): number => v.sort((a, b) => a - b)[v.length >> 1] ?? NaN;
    const short = [...new Set(lines.map((l) => `${l.view} ${l.looks.join(' ')}`))].map((key) => {
      const of = lines.filter((l) => `${l.view} ${l.looks.join(' ')}` === key);
      const { calls, triangles, close, simple, far } = of[of.length - 1].plants;
      return { set: key, sceneMs: middle(of.map((l) => l.sceneMs)), sceneMsAll: of.map((l) => l.sceneMs), frameMs: middle(of.map((l) => l.frameMs)), cpuMs: middle(of.map((l) => l.cpuMs)), calls, triangles, close, simple, far };
    });
    const cv = view.renderer.domElement as HTMLCanvasElement;
    const result = { run: packed.run, picture: `${cv.width}x${cv.height}`, place: counts().place, longestPieceMs: counts().longest, making, short };
    (window as any).__treesMeasured = result;
    el('result').textContent = JSON.stringify(result, null, 1);
    (el('result') as HTMLElement).style.display = 'block';
    return result;
  };
  el('measure').onclick = () => void measure();
  el('trees').onclick = () => void measureTrees();
  (window as any).__looksPage = { map, view, show, look, measure, measureTrees };
  if (params.get('measure')) void measure();
}

main().catch((e: unknown) => say(String((e as Error)?.stack ?? e)));
