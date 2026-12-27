// The few things of the screens that only the page can do: history, keys, focus, storage, position, files.

// What the debug statistics read of the page's past, so it is recorded from the start: uncaught errors and long tasks.
const errors = [];
let longTasks = null;
window.addEventListener('error', (e) => errors.push(`error: ${e.message}${e.filename ? ` (${e.filename.split('/').pop()}:${e.lineno})` : ''}`));
window.addEventListener('unhandledrejection', (e) => errors.push(`unhandled rejection: ${e.reason?.message ?? String(e.reason)}`));
try {
  const seen = [];
  new PerformanceObserver((list) => {
    for (const e of list.getEntries()) seen.push([e.startTime, e.duration]);
    if (seen.length > 128) seen.splice(0, seen.length - 128);
  }).observe({ type: 'longtask' });
  longTasks = seen;
} catch { /* the browser does not report long tasks */ }

/** `longTasks` is null when the browser does not report them ("not available", not "none"). */
export function pageRecord() {
  const m = performance.memory;
  return {
    errors: errors.slice(),
    longTasks: longTasks ? longTasks.slice() : null,
    nowMs: performance.now(),
    heap: m && typeof m.usedJSHeapSize === 'number' ? { usedBytes: m.usedJSHeapSize, totalBytes: m.totalJSHeapSize ?? null, limitBytes: m.jsHeapSizeLimit ?? null } : null,
    hidden: document.hidden,
    tzOffsetMin: -new Date().getTimezoneOffset(),
  };
}

export function start(dotnet) {
  window.fsBoot?.step('settings');
  const call = (name, ...args) => void dotnet.invokeMethodAsync(name, ...args).catch(() => {});
  window.addEventListener('popstate', () => call('OnPopState'));
  // Cordova-style hardware Back event; without it a native shell maps Back to goBack(), which arrives as popstate.
  document.addEventListener('backbutton', () => call('OnHardwareBack'));
  document.addEventListener('keydown', (e) => {
    if (e.key === 'Escape' && !e.defaultPrevented) {
      e.preventDefault();
      call('OnEscape');
    } else if (e.key === 'Tab') {
      // Keep the focus inside the top-most modal dialog.
      const dialogs = document.querySelectorAll('.modal[aria-modal="true"]');
      const dialog = dialogs[dialogs.length - 1];
      if (!dialog) return;
      const items = [...dialog.querySelectorAll('button, [href], input, select, textarea')].filter((x) => !x.disabled);
      if (!items.length) return;
      e.preventDefault();
      const i = items.indexOf(document.activeElement);
      items[(i + (e.shiftKey ? items.length - 1 : 1) + items.length) % items.length].focus();
    }
  });
  const dark = matchMedia('(prefers-color-scheme: dark)');
  dark.addEventListener('change', () => call('OnSystemTheme', dark.matches));
  return dark.matches;
}

/** The app is on screen: what main.ts does after start. */
export function booted() {
  window.fsBoot?.done();
  document.querySelector('.boot-splash')?.remove();
  document.documentElement.classList.add('booted');
}

export function loadPrefs(prefix) {
  const all = {};
  try {
    for (let i = 0; i < localStorage.length; i++) {
      const k = localStorage.key(i);
      if (k && k.startsWith(prefix)) all[k] = localStorage.getItem(k);
    }
  } catch { /* storage refused: preferences stay in memory */ }
  return all;
}

export function setPref(key, value) {
  try { localStorage.setItem(key, value); } catch { /* kept in memory */ }
}

export function removePref(key) {
  try { localStorage.removeItem(key); } catch { /* kept in memory */ }
}

export function pushGuard() { history.pushState({ firesim: 'guard' }, ''); }
export function historyBack() { history.back(); }

export function applyAppearance(theme, highContrast, themeColor) {
  const root = document.documentElement;
  root.dataset.theme = theme;
  root.style.colorScheme = theme;
  if (highContrast) root.dataset.contrast = 'high';
  else delete root.dataset.contrast;
  document.querySelector('meta[name="theme-color"]')?.setAttribute('content', themeColor);
}

let savedFocus = [];
export function saveFocus() { savedFocus.push(document.activeElement); }

/** Back to where the focus was; when that control is gone, to the screen's own home. */
export function restoreFocus() {
  const el = savedFocus.pop();
  if (el?.isConnected && !el.closest('[inert]')) {
    el.focus({ preventScroll: true });
    if (document.activeElement === el) return;
  }
  document.querySelector('.stage [data-focus-home]')?.focus({ preventScroll: true });
}

export function focusFirst(scope, selector) {
  requestAnimationFrame(() => document.querySelector(scope)?.querySelector(selector)?.focus({ preventScroll: true }));
}

/** Keeps the chosen chip of a scrolling row in view (sideways only). */
export function scrollChosen(row) {
  const c = row?.querySelector('label.chip.is-selected');
  if (!c) return;
  const pad = 12;
  if (c.offsetLeft - pad < row.scrollLeft) row.scrollLeft = c.offsetLeft - pad;
  else if (c.offsetLeft + c.offsetWidth + pad > row.scrollLeft + row.clientWidth) row.scrollLeft = c.offsetLeft + c.offsetWidth + pad - row.clientWidth;
}

/** Pointer and arrow keys of the compass rose; reports the direction in steps of 5 degrees. */
export function rose(dial, dotnet) {
  let dragging = false;
  const report = (e) => {
    const r = dial.querySelector('svg').getBoundingClientRect();
    const dx = e.clientX - (r.left + r.width / 2);
    const dy = e.clientY - (r.top + r.height / 2);
    if (Math.hypot(dx, dy) < r.width * 0.08) return;
    const deg = Math.round((Math.atan2(dx, -dy) * 180) / Math.PI / 5) * 5;
    void dotnet.invokeMethodAsync('OnDirection', ((deg % 360) + 360) % 360);
  };
  dial.addEventListener('pointerdown', (e) => {
    dragging = true;
    dial.setPointerCapture?.(e.pointerId);
    report(e);
    e.preventDefault();
  });
  dial.addEventListener('pointermove', (e) => dragging && report(e));
  dial.addEventListener('pointerup', () => (dragging = false));
  dial.addEventListener('pointercancel', () => (dragging = false));
  dial.addEventListener('keydown', (e) => {
    if (/^(Arrow(Up|Down|Left|Right)|Page(Up|Down))$/.test(e.key)) e.preventDefault();
  });
}

export function position() {
  return new Promise((resolve) => {
    if (!navigator.geolocation) return resolve(null);
    navigator.geolocation.getCurrentPosition(
      (p) => resolve({ lat: p.coords.latitude, lon: p.coords.longitude, accuracyM: p.coords.accuracy, heading: Number.isFinite(p.coords.heading) ? p.coords.heading : null }),
      () => resolve(null),
      { enableHighAccuracy: true, timeout: 15000, maximumAge: 30000 },
    );
  });
}

// A fix or why there is none (src/ui/location.ts).
export function fix() {
  return new Promise((resolve) => {
    const none = (failure) => resolve({ failure, lat: 0, lon: 0, accuracyM: 0, heading: null, time: 0 });
    if (!navigator.geolocation) return none('unsupported');
    navigator.geolocation.getCurrentPosition(
      (p) => resolve({ failure: null, lat: p.coords.latitude, lon: p.coords.longitude, accuracyM: p.coords.accuracy, heading: Number.isFinite(p.coords.heading) ? p.coords.heading : null, time: p.timestamp }),
      (e) => none(e.code === e.PERMISSION_DENIED ? 'denied' : e.code === e.TIMEOUT ? 'timeout' : 'unavailable'),
      { enableHighAccuracy: true, timeout: 30000, maximumAge: 30000 },
    );
  });
}

export async function readText() {
  try {
    if (typeof navigator.clipboard?.readText !== 'function') return { ok: false, text: null };
    const text = await navigator.clipboard.readText();
    // The parser reads 4000 characters, and a Blazor Server message holds 32 kB.
    return { ok: true, text: typeof text === 'string' ? text.slice(0, 5000).replace(/[\uD800-\uDBFF]$/, '') : '' };
  } catch {
    return { ok: false, text: null };
  }
}

export async function copyText(text) {
  try {
    if (navigator.clipboard?.writeText) {
      await navigator.clipboard.writeText(text);
      return true;
    }
  } catch { /* fall through */ }
  try {
    const ta = document.createElement('textarea');
    ta.value = text;
    ta.readOnly = true;
    ta.style.cssText = 'position:fixed;left:-9999px;top:0;opacity:0';
    document.body.appendChild(ta);
    ta.select();
    const ok = document.execCommand('copy');
    ta.remove();
    return ok;
  } catch {
    return false;
  }
}

export async function saveFile(name, mimeType, stream) {
  const url = URL.createObjectURL(new Blob([await stream.arrayBuffer()], { type: mimeType }));
  const a = document.createElement('a');
  a.href = url;
  a.download = name;
  a.click();
  setTimeout(() => URL.revokeObjectURL(url), 10000);
}
