// What the page can read of this device, for the debug statistics (from the probes of src/ui/deviceInfo.ts). It only
// reads; DeviceInfo.cs says what the answers mean. Nothing leaves the device.

/** Calls `dotnet.OnHidden` when the app goes to the background, and keeps Tab inside `el`. */
export function watch(el, dotnet) {
  if (!el) return { dispose: () => {} }; // the screen was closed before this script had loaded
  const hidden = () => { if (document.hidden) void dotnet.invokeMethodAsync('OnHidden').catch(() => {}); };
  const tab = (e) => {
    if (e.key !== 'Tab') return;
    const focusable = [...el.querySelectorAll('button:not([disabled]), [href], input:not([disabled]), textarea, [tabindex]:not([tabindex="-1"])')].filter((x) => !x.closest('[hidden]') && x.offsetParent !== null);
    if (!focusable.length) return;
    const first = focusable[0];
    const last = focusable[focusable.length - 1];
    const active = document.activeElement;
    if (e.shiftKey && (active === first || !el.contains(active))) {
      e.preventDefault();
      last.focus();
    } else if (!e.shiftKey && (active === last || !el.contains(active))) {
      e.preventDefault();
      first.focus();
    }
  };
  document.addEventListener('visibilitychange', hidden);
  el.addEventListener('keydown', tab);
  return { dispose: () => { document.removeEventListener('visibilitychange', hidden); el.removeEventListener('keydown', tab); } };
}

export function selectAll(box) {
  box.focus();
  box.select();
}

export function now() {
  const nav = navigator;
  const data = nav.userAgentData;
  const media = (q) => {
    try { return matchMedia(q).matches; } catch { return null; }
  };
  const num = (v) => (typeof v === 'number' && Number.isFinite(v) ? v : null);
  return {
    shell: window.chrome?.webview ? 'windows' : 'web',
    userAgent: typeof nav.userAgent === 'string' ? nav.userAgent : null,
    cores: num(nav.hardwareConcurrency),
    memoryGb: num(nav.deviceMemory),
    touchPoints: num(nav.maxTouchPoints),
    screenWidth: num(window.screen?.width),
    screenHeight: num(window.screen?.height),
    windowWidth: num(window.innerWidth),
    windowHeight: num(window.innerHeight),
    pixelRatio: num(window.devicePixelRatio),
    brands: (data?.brands ?? []).map((b) => ({ brand: b.brand, version: b.version })),
    hintsPresent: !!data,
    hintPlatform: data?.platform ?? null,
    reducedMotion: media('(prefers-reduced-motion: reduce)'),
    moreContrast: media('(prefers-contrast: more)'),
    darkScheme: media('(prefers-color-scheme: dark)'),
  };
}

/** The promise's value, or null when it is rejected or takes longer than `ms`. */
function within(p, ms) {
  if (!p) return Promise.resolve(null);
  return new Promise((resolve) => {
    const t = setTimeout(() => resolve(null), ms);
    p.then(
      (v) => { clearTimeout(t); resolve(v); },
      () => { clearTimeout(t); resolve(null); },
    );
  });
}

function moduleWorkers() {
  if (typeof Worker === 'undefined' || typeof Blob === 'undefined' || typeof URL === 'undefined') return false;
  let read = false;
  const url = URL.createObjectURL(new Blob([''], { type: 'text/javascript' }));
  try {
    const w = new Worker(url, { get type() { read = true; return 'module'; } });
    w.terminate();
  } catch { /* no workers from a blob here */ } finally {
    URL.revokeObjectURL(url);
  }
  return read;
}

function probeGl() {
  const none = { ok: false, compressed: [] };
  try {
    const gl = document.createElement('canvas').getContext('webgl2');
    if (!gl) return none;
    const dbg = gl.getExtension('WEBGL_debug_renderer_info');
    const text = (v) => (typeof v === 'string' && v ? v : null);
    return {
      ok: true,
      vendor: dbg ? text(gl.getParameter(dbg.UNMASKED_VENDOR_WEBGL)) : null,
      renderer: dbg ? text(gl.getParameter(dbg.UNMASKED_RENDERER_WEBGL)) : null,
      maxTextureSize: gl.getParameter(gl.MAX_TEXTURE_SIZE),
      floatTargets: !!gl.getExtension('EXT_color_buffer_float'),
      halfFloatTargets: !!gl.getExtension('EXT_color_buffer_half_float') || !!gl.getExtension('EXT_color_buffer_float'),
      floatLinear: !!gl.getExtension('OES_texture_float_linear'),
      compressed: [['WEBGL_compressed_texture_astc', 'ASTC'], ['WEBGL_compressed_texture_etc', 'ETC2'], ['WEBGL_compressed_texture_s3tc', 'S3TC']]
        .filter(([ext]) => !!gl.getExtension(ext))
        .map(([, name]) => name),
    };
  } catch {
    return none;
  }
}

async function probeGpu(ms) {
  const gpu = navigator.gpu;
  if (!gpu) return { present: false, adapter: null };
  const adapter = await within(gpu.requestAdapter?.(), ms);
  if (!adapter) return { present: true, adapter: null };
  const info = adapter.info ?? (await within(adapter.requestAdapterInfo?.(), ms)) ?? {};
  return { present: true, adapter: { vendor: info.vendor || null, architecture: info.architecture || null } };
}

/** The times of 31 animation frames, or null when frames do not come (the page is hidden). */
function frameTimes(ms) {
  return new Promise((resolve) => {
    const times = [];
    const timer = setTimeout(() => resolve(null), ms);
    const step = (t) => {
      times.push(t);
      if (times.length < 31) { requestAnimationFrame(step); return; }
      clearTimeout(timer);
      resolve(times);
    };
    requestAnimationFrame(step);
  });
}

// A wasm module with one SIMD instruction: it validates only where the engine has SIMD.
const SIMD_PROBE = new Uint8Array([0, 97, 115, 109, 1, 0, 0, 0, 1, 5, 1, 96, 0, 1, 123, 3, 2, 1, 0, 10, 10, 1, 8, 0, 65, 0, 253, 15, 253, 98, 11]);

const battery = (b) => (b ? { level: typeof b.level === 'number' && Number.isFinite(b.level) ? b.level : null, charging: !!b.charging } : null);
const storage = (s) => (s ? { usage: s.usage ?? null, quota: s.quota ?? null } : null);

/** The two slow facts that change while the app runs. */
export async function live(ms = 1000) {
  const [b, s] = await Promise.all([within(navigator.getBattery?.(), ms), within(navigator.storage?.estimate?.(), ms)]);
  return { battery: battery(b), storage: storage(s) };
}

export async function later(ms = 1000) {
  const data = navigator.userAgentData;
  const [hints, b, s, gpu, times] = await Promise.all([
    within(data?.getHighEntropyValues?.(['model', 'platformVersion', 'architecture', 'bitness', 'fullVersionList']), ms),
    within(navigator.getBattery?.(), ms),
    within(navigator.storage?.estimate?.(), ms),
    probeGpu(ms).catch(() => ({ present: true, adapter: null })),
    frameTimes(2 * ms).catch(() => null),
  ]);
  let simd = false;
  try { simd = !!WebAssembly.validate(SIMD_PROBE); } catch { /* no */ }
  let workers = false;
  try { workers = !!moduleWorkers(); } catch { /* no */ }
  const str = (k) => (hints && typeof hints[k] === 'string' ? hints[k] : null);
  return {
    hints: hints
      ? { model: str('model'), platformVersion: str('platformVersion'), architecture: str('architecture'), bitness: str('bitness'), fullVersionList: Array.isArray(hints.fullVersionList) ? hints.fullVersionList : [] }
      : null,
    battery: battery(b),
    storage: storage(s),
    frameTimes: times,
    gl: probeGl(),
    gpu,
    wasm: typeof WebAssembly !== 'undefined',
    simd,
    sharedArrayBuffer: typeof SharedArrayBuffer !== 'undefined',
    crossOriginIsolated: typeof crossOriginIsolated === 'boolean' ? crossOriginIsolated : null,
    offscreenCanvas: typeof OffscreenCanvas !== 'undefined',
    moduleWorkers: workers,
  };
}

/** For the picture settings: the name of the graphics chip (null when the browser hides it), and whether the system asks for less motion. */
export function picture() {
  let chip = null;
  try {
    const gl = document.createElement('canvas').getContext('webgl2');
    const info = gl?.getExtension('WEBGL_debug_renderer_info');
    const name = gl?.getParameter(info ? info.UNMASKED_RENDERER_WEBGL : gl.RENDERER);
    chip = typeof name === 'string' && name ? name : null;
    gl?.getExtension('WEBGL_lose_context')?.loseContext(); // a browser allows only a few at once
  } catch { /* no name */ }
  return { chip, calm: matchMedia('(prefers-reduced-motion: reduce)').matches };
}

/** For the sharpness on a phone: the window and the dots of the screen. */
export function screenFacts() {
  return { width: innerWidth, height: innerHeight, dpr: devicePixelRatio || 1 };
}
