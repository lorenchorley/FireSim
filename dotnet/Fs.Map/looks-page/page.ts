/**
 * The page that shows and measures the looks with recorded values of a run, in one file without a network (build-looks-page.mjs).
 * In the address, after #: looks=g4,g9  t=900 (nearest recorded time)  view=near|wide|inside  detail=0..3  night=1  measure=1  bar=0
 * size=1280x720 (pixels of the picture)  demo=fuels (changed values, to see the three colours of smoke)
 */
import { createMap } from '../bridge/bridge';
import type { SceneView } from '../../../src/render/SceneView';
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

const params = new URLSearchParams(location.hash.slice(1));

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
  map.setLayers({ insightMarkers: false, isochroneMinutes: 0, wind: 'off', embers: params.get('embers') !== '0', vegetation: params.get('trees') !== '0' } as any);
  view = (window as any).__firesim.view as SceneView;
  setSize(params.get('size') ?? '');
  // The recorded runs start at noon.
  const setNight = (on: boolean): void => view.setStartTime(scenario.startTime + (on ? 12 * 3600e3 : 0));
  if (params.get('night')) setNight(true);
  const snaps = await Promise.all(packed.snaps.map(async (s) => {
    const m = decodeValue(await open(s.data)) as any;
    return { t: s.t, snap: m.snapshot ?? m };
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
  const chosen = new Set((params.get('looks') ?? 'g4,g9,h1,h4,h6,h7,j7,g12,h11,j9').split(',').filter(Boolean));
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
  for (const k of ['near', 'inside', 'wide']) el(`v-${k}`).onclick = () => look(k);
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
  (el('night') as HTMLInputElement).checked = params.get('night') !== null;
  el('night').onchange = () => (setNight((el('night') as HTMLInputElement).checked), show(at));
  if (params.get('bar') === '0') el('bar').style.display = 'none';

  const f = (v: number | null | undefined): string => (v === null || v === undefined ? '-' : v.toFixed(1));
  let measuring = false;
  // Today, flames, smoke, both without and with the smoke over the front (H4), everything of the page.
  const MEASURED: any[] = [[], ['g4', 'h1'], ['g9', 'h6', 'h7', 'j7'], ['g4', 'h1', 'g9', 'h6', 'h7', 'j7'], ['g4', 'h1', 'h4', 'g9', 'h6', 'h7', 'j7'], names.filter((n) => n.built && !['h5', 'g3', 'g2', 'h10', 'g8'].includes(n.id)).map((n) => n.id)];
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
      for (const kind of ['near', 'inside', 'wide']) {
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
  el('measure').onclick = () => void measure();
  (window as any).__looksPage = { map, view, show, look, measure };
  if (params.get('measure')) void measure();
}

main().catch((e: unknown) => say(String((e as Error)?.stack ?? e)));
