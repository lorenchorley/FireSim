// The few things of the Setup and Settings screens that only the page can do (src/ui/screens/setup.ts): the events of the
// paste box, the site photos, and the two facts about the device.

/**
 * The box of "paste a Google Maps link or coordinates". A one-line box shows line breaks as spaces, so the pasted text is
 * passed along: "name / address / link" needs them.
 */
// What crosses to C#: the parser reads 4000 characters, and a Blazor Server message holds 32 kB, so more would cut the
// connection. A half of a surrogate pair at the end is dropped.
const head = (s) => (s === null || s.length <= 5000 ? s : s.slice(0, 5000).replace(/[\uD800-\uDBFF]$/, ''));

export function pasteBox(input, dotnet) {
  let pasted = null;
  const call = (name, ...args) => void dotnet.invokeMethodAsync(name, ...args).catch(() => {});
  input.addEventListener('paste', (e) => {
    pasted = e.clipboardData?.getData('text/plain') ?? '';
  });
  input.addEventListener('input', (e) => {
    const fromPaste = e.inputType === 'insertFromPaste' || e.inputType === 'insertFromDrop';
    call('OnBoxInput', head(input.value), fromPaste, head(pasted));
    pasted = null;
  });
  input.addEventListener('change', () => call('OnBoxChange'));
  input.addEventListener('keydown', (e) => {
    if (e.key !== 'Enter' || e.isComposing) return; // Enter that confirms an IME word is not "done"
    e.preventDefault();
    call('OnBoxEnter', head(input.value));
    input.blur();
  });
}

export function setValue(input, value) {
  input.value = value;
}

export function focus(element) {
  element.focus();
}

/**
 * Site photos: each bundled imagery.jpg is 1125 x 1125 px. A card's photo is fetched only when the card scrolls near the
 * view, decoded straight to the thumbnail's size and drawn on a canvas that already has its final size. Without
 * createImageBitmap it falls back to a lazy <img>.
 */
export function siteThumbs(scroller) {
  const load = (host) => {
    const url = host.dataset.thumb;
    // The picture takes the place of the icon; the icon is hidden, not removed (Blazor owns it).
    const show = (picture) => {
      for (const child of host.children) child.style.display = 'none';
      host.append(picture);
    };
    const w = Math.max(1, host.clientWidth || 160);
    const hgt = Math.max(1, host.clientHeight || 96);
    const dpr = Math.min(3, window.devicePixelRatio || 1);
    const fallback = () => {
      const img = document.createElement('img');
      Object.assign(img, { src: url, alt: '', loading: 'lazy', decoding: 'async' });
      show(img);
    };
    if (typeof createImageBitmap !== 'function') return fallback();
    void fetch(url)
      .then((r) => (r.ok ? r.blob() : Promise.reject(new Error(String(r.status)))))
      .then(async (blob) => {
        const bmp = await createImageBitmap(blob, { resizeWidth: Math.round(w * dpr), resizeQuality: 'medium' });
        const cw = Math.round(w * dpr);
        const ch = Math.round(hgt * dpr);
        const scale = Math.max(cw / bmp.width, ch / bmp.height);
        const dw = bmp.width * scale;
        const dh = bmp.height * scale;
        const c = document.createElement('canvas');
        c.width = cw;
        c.height = ch;
        c.setAttribute('aria-hidden', 'true');
        c.getContext('2d')?.drawImage(bmp, (cw - dw) / 2, (ch - dh) / 2, dw, dh);
        bmp.close();
        show(c);
      })
      .catch(fallback);
  };
  const hosts = scroller.querySelectorAll('[data-thumb]');
  if (typeof IntersectionObserver !== 'function') return hosts.forEach(load);
  const io = new IntersectionObserver(
    (entries) => {
      for (const e of entries) {
        if (!e.isIntersecting) continue;
        io.unobserve(e.target);
        load(e.target);
      }
    },
    { root: scroller, rootMargin: '0px 60px' },
  );
  hosts.forEach((h) => io.observe(h));
}

/** Cores and memory (GB); null when the browser does not say (src/render/qualityGuess.ts). */
export function deviceFacts() {
  const known = (v) => (typeof v === 'number' && v > 0 ? v : null);
  return { cores: known(navigator.hardwareConcurrency), memoryGb: known(navigator.deviceMemory) };
}

export function deviceTimeZone() {
  return { zone: Intl.DateTimeFormat().resolvedOptions().timeZone ?? '', offsetMinutes: -new Date().getTimezoneOffset() };
}
