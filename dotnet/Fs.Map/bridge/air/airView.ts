/**
 * The air views and the playback on top of a map of bridge.ts: particles in the air, the strip of the averaged section, the
 * map of the difference of two runs, and the playback of a stored run. One object per map, made on first use.
 *
 * The particles move inside the drawing of a frame, at the exact time that frame shows. C# is called for a frame of a stored
 * run and a few times a second with the clock, never once per drawn frame.
 */
import type { AtmosphereView, SimSnapshot } from '../../../../src/core/types';
import { airHas, airKind } from '../../../../src/core/airView';
import { decodeValue } from '../../../../src/sim/remote/codec';
import type { SceneViewApi } from '../../../../src/render/api';
import type { LayerState } from '../../../../src/render/layers';
import { StreakBatch } from '../../../../src/render/streaks';
import { AirPair } from './airField';
import { differenceField, differenceScale, type DifferenceMap } from './differenceField';
import { HEIGHT_BANDS, AirParticles, type HeightBand } from './particles';
import { ParticleLayer } from './particleLayer';
import { RunPlayer } from './runPlayer';
import { insideOf, type SceneInside } from './sceneInside';

interface DotNet {
  invokeMethodAsync(method: string, ...args: unknown[]): Promise<unknown>;
}

/** The most particles that can be asked for. */
export const MAX_PARTICLES = 24_000;
/** From this size of the map on (CSS pixels) the whole number of particles is drawn. */
const FULL_MAP_PX = 500_000;
/** How often the clock is told to .NET while playing (ms). */
const CLOCK_MS = 250;
/** The map alone, for the difference of two runs: nothing that belongs to one run only. */
const BARE: Partial<LayerState> = { overlay: 'none', vegetation: false, imagery: false, flames: false, smoke: false, embers: false, wind: 'off', windGlyphs: false, isochroneMinutes: 0, insightMarkers: false, overlayOpacity: 0.92 };

/** What .NET is told about the air on the map. */
export interface AirFacts {
  /** The 3-D map is there: the 2-D map has no height to draw the air in. */
  map3d: boolean;
  /** 'prognostic' (the air calculated step by step, with the heat of the fire), 'diagnosed' (the forecast wind bent by the ground), 'surface', 'none'. */
  kind: string;
  /** Three-dimensional wind to carry particles. */
  wind: boolean;
  smoke: boolean;
}

export interface ParticleReport {
  count: number;
  band: string;
  /** Simulated seconds per second of the watcher; the fire clock is faster than that when `slower`. */
  rate: number;
  slower: boolean;
  /** Mean time to move all particles once (ms), on the processor. */
  stepMs: number;
  /** Frames drawn per second and the slowest twentieth of them (ms), over the last seconds. */
  fps: number | null;
  frameP95Ms: number | null;
}

export function attachAir(view: SceneViewApi, is3d: boolean, dotnet: DotNet | null) {
  const inside: SceneInside | null = is3d ? insideOf(view) : null;
  let snap: SimSnapshot | null = inside?.snap ?? null;
  let pair: AirPair | null = null;
  let disposed = false;

  // ── particles ──
  let particles: AirParticles | null = null;
  let layer: ParticleLayer | null = null;
  let on = false;
  let wasWind: LayerState['wind'] = 'off';
  let lastWall = 0;
  let fresh = true;
  let stepMs = 0;

  const focus = (): number => view.cameraState?.()?.distance ?? 1000;
  const still = (): boolean => inside?.motionQuery?.matches ?? false;

  const setPair = (before: SimSnapshot | null, after: SimSnapshot | null): void => {
    const time = (s: SimSnapshot, a: AtmosphereView): number => a.time ?? s.time;
    pair = after?.atmosphere
      ? AirPair.of(before?.atmosphere, before?.atmosphere ? time(before, before.atmosphere) : 0, after.atmosphere, time(after, after.atmosphere), inside?.atmBase ?? 0)
      : null;
    particles?.setAir(pair);
    fresh ||= still();
  };

  /** Called by three.js at the start of every drawn frame: the shown time of the frame is known. */
  const beforeFrame = (): void => {
    if (!inside || !on || !particles || !layer || !pair) return;
    const now = performance.now();
    const wall = Math.min(0.1, Math.max(0, (now - lastWall) / 1000));
    lastWall = now;
    if (still()) {
      if (fresh) {
        particles.trace(inside.displayTime);
        layer.commit(inside.u.uDpr!.value as number, focus(), true);
        fresh = false;
      }
      return;
    }
    if (inside.heldStill) return;
    particles.step(wall, inside.displayTime);
    layer.commit(inside.u.uDpr!.value as number, focus(), fresh);
    fresh = false;
    stepMs += (performance.now() - now - stepMs) * 0.05;
    inside.dirty = true; // the next frame
  };

  const showParticles = (want: boolean, band: HeightBand, count: number): void => {
    if (!inside) return;
    if (want && !particles) {
      particles = new AirParticles(MAX_PARTICLES);
      layer = new ParticleLayer(particles, inside.u);
      inside.scene.add(layer.mesh);
      inside.scene.onBeforeRender = beforeFrame;
      setPair(null, snap);
    }
    if (want !== on) {
      on = want;
      // The old wind lines on the ground would lie over the new ones: they come back when the particles are switched off.
      if (want) {
        wasWind = inside.layers.wind;
        view.setLayers({ wind: 'off' });
      } else if (inside.layers.wind === 'off') view.setLayers({ wind: wasWind });
    }
    if (particles && inside.hf) {
      const hf = inside.hf;
      particles.setGround((x, y) => hf.heightAt(x, y), hf.maxElevation);
      // Fewer on a small map, so that the ground stays visible between them.
      const { clientWidth, clientHeight } = inside.renderer.domElement;
      particles.setBand(HEIGHT_BANDS.includes(band) ? band : 'all', count * Math.min(1, (clientWidth * clientHeight) / FULL_MAP_PX));
      fresh = true;
    }
    if (layer) layer.mesh.visible = on;
    lastWall = performance.now();
    inside.dirty = true;
  };

  // ── the strip of the section ──
  let strip: StreakBatch | null = null;
  const showStrip = (corners: number[] | null): void => {
    if (!inside) return;
    if (strip) strip.mesh.visible = false;
    inside.dirty = true;
    const hf = inside.hf;
    if (!corners || corners.length < 6 || !hf) return;
    const n = corners.length / 2;
    const per = 40;
    if (!strip || strip.capacity < n * per) {
      strip = new StreakBatch({ capacity: n * per, widthPx: 4, tailAlpha: 1, shared: inside.u, outline: true, fog: false, depthBiasM: 30 });
      strip.mesh.name = 'air-section-strip';
      strip.mesh.renderOrder = 6;
      inside.scene.add(strip.mesh);
    }
    const vex = inside.u.uVex!.value as number;
    let s = 0;
    const put = (to: Float32Array, x: number, y: number): void => {
      to[s * 3] = x;
      to[s * 3 + 1] = (hf.heightAt(x, y) + 6) * vex;
      to[s * 3 + 2] = -y;
    };
    for (let e = 0; e < n; e++) {
      const [ax, ay] = [corners[e * 2]!, corners[e * 2 + 1]!];
      const [bx, by] = [corners[((e + 1) % n) * 2]!, corners[((e + 1) % n) * 2 + 1]!];
      for (let k = 0; k < per; k++, s++) {
        put(strip.a, ax + ((bx - ax) * k) / per, ay + ((by - ay) * k) / per);
        put(strip.b, ax + ((bx - ax) * (k + 1)) / per, ay + ((by - ay) * (k + 1)) / per);
        const inDomain = hf.contains(ax + ((bx - ax) * k) / per, ay + ((by - ay) * k) / per);
        strip.c.set([1, 1, 1, inDomain ? 1 : 0], s * 4);
      }
    }
    strip.widthPx = 4 * (inside.u.uDpr!.value as number);
    strip.commit(s);
    strip.mesh.visible = true;
  };

  // ── the difference of two runs ──
  let difference: DifferenceMap | null = null;
  let before: { layers: Partial<LayerState>; plain: boolean } | null = null;
  const setTime = (t: number): void => {
    if (inside) Object.assign(inside, { displayTime: t, timeFrom: t, timeTo: t, timeT0: performance.now(), timeDur: 1 });
  };
  const paintDifference = (): void => {
    if (!difference) return;
    inside?.terrainLayer?.setOverlay(differenceField(difference), differenceScale(difference.kind), false);
    setTime(-1); // before the fire: the glowing edge belongs to one run only
  };
  const showDifference = (map: DifferenceMap | null): void => {
    if (!inside) return;
    if (map && !before) {
      const l = inside.layers;
      const kept = Object.fromEntries(Object.keys(BARE).map((k) => [k, l[k as keyof LayerState]])) as Partial<LayerState>;
      before = { layers: kept, plain: view.plainGround ?? false };
      base.setLayers(BARE);
      view.setPlainGround?.(true);
    }
    difference = map;
    paintDifference();
    if (!map && before) {
      setTime(snap?.time ?? 0);
      base.setLayers(before.layers);
      inside.terrainLayer?.setOverlay(null, null, false);
      view.setPlainGround?.(before.plain);
      if (before.layers.overlay && before.layers.overlay !== 'none') {
        base.setLayers({ overlay: 'none' }); // a change of overlay is what repaints it
        base.setLayers({ overlay: before.layers.overlay });
      }
      before = null;
    }
    inside.dirty = true;
  };

  // ── the map's own operations, followed ──
  const base = { update: view.update.bind(view), setScenario: view.setScenario.bind(view), setLayers: view.setLayers.bind(view) };
  view.update = (s: SimSnapshot): void => {
    const last = snap;
    base.update(s);
    snap = s;
    setPair(last, s);
    paintDifference();
  };
  view.setScenario = (...args: Parameters<SceneViewApi['setScenario']>): void => {
    base.setScenario(...args);
    snap = null;
    pair = null;
    particles?.setAir(null);
    if (particles && inside?.hf) {
      const hf = inside.hf;
      particles.setGround((x, y) => hf.heightAt(x, y), hf.maxElevation);
    }
    showStrip(null);
    paintDifference();
  };
  view.setLayers = (partial: Partial<LayerState>): void => {
    base.setLayers(partial);
    paintDifference();
  };

  // ── playback ──
  const player = new RunPlayer<SimSnapshot>({
    show(frame, from, to, ms, isNew): void {
      if (isNew) view.update(frame);
      if (!inside) return;
      // The view's own clock, set to run at the speed of the playback instead of catching up in its own time.
      inside.displayTime = from;
      inside.timeFrom = from;
      inside.timeTo = ms > 0 ? to : from;
      inside.timeT0 = performance.now();
      inside.timeDur = Math.max(1, ms);
      inside.dirty = true;
    },
    need: (after, time, round) => void dotnet?.invokeMethodAsync('OnNeed', after, time, player.speed, round),
  });
  let raf = 0;
  let lastTold = -Infinity;
  let toldPlaying = false;
  const tell = (now: number, time: number): void => {
    lastTold = now;
    toldPlaying = player.playing;
    void dotnet?.invokeMethodAsync('OnClock', time, player.playing, player.waiting, player.finished);
  };
  const loop = (): void => {
    raf = 0;
    if (disposed) return;
    const now = performance.now();
    const t = player.tick(now);
    if (now - lastTold >= CLOCK_MS || toldPlaying !== player.playing) tell(now, t);
    if (player.playing) {
      if (inside) inside.dirty = true; // the full rate of the screen, not the 30 frames of a running simulation
      raf = requestAnimationFrame(loop);
    }
  };
  const run = (): void => {
    if (!raf && !disposed) raf = requestAnimationFrame(loop);
  };

  return {
    facts: (): AirFacts => {
      const a = snap?.atmosphere ?? null;
      return { map3d: !!inside, kind: airKind(a), wind: airHas(a, 'wind'), smoke: airHas(a, 'smoke') };
    },
    particles: (want: boolean, band: HeightBand, count: number): void => showParticles(want, band, count),
    particleReport: (): ParticleReport | null => {
      if (!particles || !on) return null;
      const f = view.frameStats?.();
      const s = particles.stats;
      return { count: s.count, band: s.band, rate: s.rate, slower: s.slower, stepMs, fps: f?.fps10 ?? null, frameP95Ms: f?.frameP95Ms ?? null };
    },
    /** Places of the first `n` particles, for the tests: [x, y, z above sea level, strength, height above the model's ground]. */
    sample: (n: number): number[][] => {
      if (!particles || !pair) return [];
      const p = particles;
      const a = pair;
      return Array.from({ length: Math.min(n, p.count) }, (_, i) => {
        const [x, y, z] = p.position(i);
        return [x, y, z, p.now[i * 2]!, z - a.groundAt(x, y)];
      });
    },
    strip: showStrip,
    /** frame: a DifferenceMap; null brings the map back as it was. */
    difference: (frame: Uint8Array | null): void => showDifference(frame ? (decodeValue(frame) as DifferenceMap) : null),

    seek(time: number): void {
      player.seek(time, performance.now());
      tell(performance.now(), time);
      run();
    },
    push(frame: Uint8Array, round: number): void {
      const m = decodeValue(frame) as { type?: string; snapshot?: SimSnapshot };
      const s = m.type === 'snapshot' ? m.snapshot! : (m as unknown as SimSnapshot);
      player.push(s.time, s, round, performance.now());
      run();
    },
    end(round: number): void {
      player.end(round);
      run();
    },
    play(): void {
      player.play(performance.now());
      run();
    },
    pause(): void {
      player.pause(performance.now());
      run();
    },
    speed(value: number): void {
      player.setSpeed(value, performance.now());
      run();
    },

    dispose(): void {
      if (disposed) return;
      disposed = true;
      if (raf) cancelAnimationFrame(raf);
      Object.assign(view, base);
      if (inside) inside.scene.onBeforeRender = () => undefined;
      layer?.dispose();
      strip?.dispose();
    },
  };
}

export type AirViewHandle = ReturnType<typeof attachAir>;
