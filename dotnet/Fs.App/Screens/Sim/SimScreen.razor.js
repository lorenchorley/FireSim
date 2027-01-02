// The part of the simulation screen only the page can do: measuring, map taps, finger drawing, the marks glued to the
// terrain, pointer drags on the timeline and the dock. From src/ui/screens/sim/simScreen.ts, scrubber.ts and sheet.ts.
// Decisions stay in C#: this file sends what happened and draws what it is told.

const PANEL_BODY_MIN = 64;

export function create(root, map, dotnet) {
  const offs = [];
  const listen = (target, type, fn, options) => {
    target.addEventListener(type, fn, options);
    offs.push(() => target.removeEventListener(type, fn, options));
  };
  const q = (sel) => root.querySelector(sel);
  const call = (name, ...args) => dotnet.invokeMethodAsync(name, ...args).catch((e) => console.error(e));
  let dead = false;
  let latest = null; // of the specs' hook
  const sceneHost = q('.scene-host');
  const annotations = q('svg.annotations');
  const drawLayer = q('.draw-layer');
  const crosshair = q('.crosshair');

  /** What C# last said about the screen. */
  let state = { tool: 'why', panelOpen: false, drawing: false, sheet: 'closed', menu: null, handedness: 'right', marks: [], brush: null, strokeColour: '#e02424' };

  // ───────────── visible map area ─────────────
  let colH = 136;
  let chipsAway = false;
  const shortLandscape = typeof matchMedia === 'function' ? matchMedia('(orientation: landscape) and (max-height: 540px)') : null;

  // The dock's detent heights (px) come from C# for the room measured here.
  let heights = null;
  let dockRoom = -1;
  let dockDrag = null;
  const room = () => {
    const dock = q('.dock');
    if (!dock) return window.innerHeight - 200;
    const pr = root.getBoundingClientRect();
    let top = q('.sim-topbar')?.getBoundingClientRect().bottom ?? pr.top + 100;
    const chip = q('.error-chip');
    if (chip && !chip.hidden) top = Math.max(top, chip.getBoundingClientRect().bottom);
    const scrubTop = q('.scrubber')?.getBoundingClientRect().top ?? pr.bottom - 64;
    return Math.max(56, scrubTop - top);
  };
  const paintDock = () => {
    const dock = q('.dock');
    if (dock && heights && !dockDrag?.moved) dock.style.height = `${heights[state.sheet]}px`;
  };
  const applyDetent = async () => {
    const r = room();
    if (r !== dockRoom) {
      dockRoom = r;
      const h = await call('DockHeights', r);
      if (dead || !h) return;
      heights = { closed: h[0], peek: h[1], half: h[2], full: h[3] };
    }
    paintDock();
  };
  const targetHeight = () => heights?.[state.sheet] ?? 56;

  const fitMenu = async (menu) => {
    const list = menu.el.querySelector('.menu-list');
    const items = [...list.children];
    let itemH = menu.itemH;
    let itemW = menu.itemW;
    if (!list.hidden) {
      for (const b of items) {
        itemH = Math.max(itemH, b.offsetHeight);
        itemW = Math.max(itemW, b.offsetWidth);
      }
    }
    const f = await call('FitMenu', items.length, menu.availH, menu.availW, itemH, itemW, menu.gap);
    if (dead || !f) return;
    list.style.setProperty('--rows', String(f.rows));
    list.style.setProperty('--cols', String(f.cols));
    list.style.maxHeight = f.scroll ? `${Math.max(96, Math.floor(menu.availH))}px` : '';
    list.classList.toggle('is-scroll', f.scroll);
  };

  const layoutInsets = async () => {
    if (dead) return;
    await applyDetent();
    if (dead) return;
    const host = sceneHost.getBoundingClientRect();
    const topBar = q('.sim-topbar');
    const scrubber = q('.scrubber');
    const errorChip = q('.error-chip');
    const fabColumn = q('.map-fabs');
    const panelHost = q('.panel-host');
    const dock = q('.dock');
    if (!host.width || !host.height || !topBar || !scrubber) return;
    let top = Math.max(0, topBar.getBoundingClientRect().bottom - host.top);
    errorChip.style.top = `${Math.round(top + 4)}px`;
    if (!errorChip.hidden) top = Math.max(top, errorChip.getBoundingClientRect().bottom - host.top);
    const strip = Math.max(0, host.bottom - scrubber.getBoundingClientRect().top);
    let bottom = strip;
    let band = strip;
    let left = 0;
    let right = 0;
    let slim = null;
    const cover = (r) => {
      if (r.width <= 0 || r.height <= 0) return;
      const fromBottom = host.bottom - r.top;
      if (r.width >= host.width * 0.6) {
        bottom = Math.max(bottom, fromBottom);
        band = Math.max(band, fromBottom);
      } else if (r.height < host.height * 0.4) {
        bottom = Math.max(bottom, fromBottom);
        slim = { x0: r.left - host.left, x1: r.right - host.left, fromBottom: Math.max(slim?.fromBottom ?? 0, fromBottom) };
      } else if (r.left + r.width / 2 < host.left + host.width / 2) left = Math.max(left, r.right - host.left);
      else right = Math.max(right, host.right - r.left);
    };
    const panelEl = panelHost.firstElementChild;
    if (!panelEl) chipsAway = false;
    else if (!chipsAway && shortLandscape?.matches) {
      const body = panelEl.querySelector('.panel-body');
      const chips = topBar.querySelector('.tb-wx');
      const pill = topBar.querySelector('.tb-pill');
      if (body && chips && pill && body.clientHeight < PANEL_BODY_MIN && chips.getBoundingClientRect().top >= pill.getBoundingClientRect().bottom - 2) chipsAway = true;
    }
    root.classList.toggle('chips-away', chipsAway);
    if (panelEl) cover(panelEl.getBoundingClientRect());
    else if (dock && !dock.hidden) {
      const sr = dock.getBoundingClientRect();
      const target = targetHeight();
      cover({ left: sr.left, right: sr.right, top: sr.bottom - target, width: sr.width, height: target });
    }
    map.setViewInsets({ top, bottom, left, right });
    const cx = host.width / 2 + Math.max(-host.width / 3, Math.min(host.width / 3, (left - right) / 2));
    const cy = host.height / 2 + Math.max(-host.height / 3, Math.min(host.height / 3, (top - bottom) / 2));
    crosshair.style.left = `${Math.round(cx)}px`;
    crosshair.style.top = `${Math.round(cy)}px`;
    root.style.setProperty('--menu-bottom', `${Math.round(band + 12)}px`);
    root.style.setProperty('--map-top', `${Math.round(top)}px`);

    const toolsEl = q('[data-menu="tools"]');
    const viewEl = q('[data-menu="view"]');
    if (!fabColumn || !toolsEl || !viewEl) return;
    const toolsFab = toolsEl.querySelector('.menu-fab');
    if (fabColumn.offsetHeight) colH = fabColumn.offsetHeight;
    const colSide = fabColumn.getBoundingClientRect();
    const colX = colSide.width ? colSide.left + colSide.width / 2 - host.left : state.handedness === 'left' ? 32 : host.width - 32;
    const colHalf = (colSide.width || 40) / 2 + 8;
    const bottomAtCol = Math.max(strip, band, slim && slim.x1 > colX - colHalf && slim.x0 < colX + colHalf ? slim.fromBottom : 0);
    const coverTop = host.height - bottomAtCol;
    const toolsR = toolsFab.getBoundingClientRect();
    const toolsTop = host.height - (band + 12) - (toolsR.height || 48);
    const toolsBeside = Math.abs(toolsR.left + toolsR.width / 2 - host.left - colX) < host.width / 3;
    let topAtCol = 0;
    for (const e of topBar.querySelectorAll('.tb-pill, .tb-wx > *')) {
      const r = e.getBoundingClientRect();
      if (r.width > 0 && r.height > 0 && r.right > host.left + colX - colHalf && r.left < host.left + colX + colHalf) topAtCol = Math.max(topAtCol, r.bottom - host.top);
    }
    if (!errorChip.hidden) topAtCol = Math.max(topAtCol, errorChip.getBoundingClientRect().bottom - host.top);
    const fitsAt = (t) => coverTop >= t + 8 + colH + 8 && (!toolsBeside || toolsTop >= t + 8 + colH + 8);
    const colBase = !fitsAt(top) && topAtCol < top && fitsAt(topAtCol) ? topAtCol : top;
    root.style.setProperty('--col-top', `${Math.round(colBase)}px`);
    const colBottom = colBase + 8 + colH;
    const colCovered = coverTop < colBottom + 8 && colX > left && colX < host.width - right;
    root.classList.toggle('fabs-crowded', colCovered);
    const crowded = !colCovered && toolsTop < colBottom + 8 && toolsBeside;
    root.classList.toggle('fab-crowded', crowded);

    const low = (r) => (r && r.width > 0 && r.height > 0 && r.width < host.width * 0.6 && r.height < host.height * 0.4 ? r : null);
    const slimDock = !dock || dock.hidden ? null : low(dock.getBoundingClientRect());
    const slimPanel = panelEl ? low(panelEl.getBoundingClientRect()) : null;
    const menus = [
      { el: toolsEl, upward: true, id: 'tools', itemH: 44, itemW: 176, gap: 8 },
      { el: viewEl, upward: false, id: 'view', itemH: 48, itemW: 196, gap: 0 },
    ];
    for (const m of menus) {
      const fab = m.el.querySelector('.menu-fab');
      const list = m.el.querySelector('.menu-list');
      const r = fab.getBoundingClientRect();
      if (!r.width || getComputedStyle(m.el).display === 'none') continue;
      const onLeft = r.left + r.width / 2 < host.left + host.width / 2;
      m.availH = m.upward ? r.top - host.top - top - 12 : host.bottom - bottom - r.top - 12;
      m.availW = onLeft ? host.right - (m.upward ? r.left : r.right) - 16 : (m.upward ? r.right : r.left) - host.left - 16;
      await fitMenu(m);
      list.style.bottom = '';
      if (m.upward && slimDock && state.menu === m.id) {
        const lr = list.getBoundingClientRect();
        if (lr.width > 0 && lr.right > slimDock.left && lr.left < slimDock.right && lr.bottom > slimDock.top) {
          const lift = Math.round(lr.bottom - slimDock.top + 6);
          list.style.bottom = `${lift}px`;
          m.availH -= lift;
          await fitMenu(m);
        }
      }
    }
    if (dead) return;

    const dialMeetsColumn = () => {
      if (state.menu !== 'tools') return false;
      const lr = toolsEl.querySelector('.menu-list').getBoundingClientRect();
      const cr = fabColumn.getBoundingClientRect();
      if (!lr.width || !cr.width) return root.classList.contains('dial-over-fabs');
      return lr.top < cr.bottom + 8 && lr.right > cr.left - 8 && lr.left < cr.right + 8;
    };
    root.classList.toggle('dial-over-fabs', dialMeetsColumn());

    const toolsVisible = toolsR.width > 0 && getComputedStyle(toolsEl).display !== 'none' && !crowded;
    const toolsOnLeft = toolsR.left + toolsR.width / 2 < host.left + host.width / 2;
    let colL = left;
    let colR = host.width - right;
    if (toolsVisible) {
      if (toolsOnLeft) colL = Math.max(colL, toolsR.right - host.left);
      else colR = Math.min(colR, toolsR.left - host.left);
    }
    // The credit line, the legend and the wind chip stand beside a low sheet or a low panel (the Air slice tool without a
    // line), not on top of it: there they would lie across the middle of the map.
    const beside = slimPanel ?? slimDock;
    if (beside) {
      const dl = beside.left - host.left;
      const dr = beside.right - host.left;
      if (dl - colL > colR - dr) colR = Math.min(colR, dl);
      else colL = Math.max(colL, dr);
    }
    const base = beside ? strip : bottom;
    const place = (el, above) => {
      if (!el) return 0;
      el.style.bottom = `${Math.round(base + 12 + above)}px`;
      el.style.left = `${Math.round(colL + 12)}px`;
      el.style.maxWidth = `${Math.max(0, Math.round(colR - colL - 24))}px`;
      return el.hidden ? 0 : el.getBoundingClientRect().height;
    };
    const creditH = place(q('.map-credit'), 0);
    const legend = q('.map-legend');
    if (legend) legend.style.top = 'auto';
    const legendH = place(legend, creditH ? creditH + 8 : 0);
    place(q('[data-testid="wind-detail"]'), (creditH ? creditH + 8 : 0) + (legendH ? legendH + 8 : 0));
  };

  let insetRaf = 0;
  let insetTimer;
  const scheduleInsets = () => {
    cancelAnimationFrame(insetRaf);
    insetRaf = requestAnimationFrame(layoutInsets);
    // Once more after the panel / dock animations (0.2–0.25 s) have settled.
    clearTimeout(insetTimer);
    insetTimer = setTimeout(layoutInsets, 320);
  };
  const insetRo = typeof ResizeObserver === 'function' ? new ResizeObserver(scheduleInsets) : null;
  const observed = new Set();
  const observe = () => {
    for (const sel of ['.panel-host', '.dock', '.sim-topbar', '.scrubber', '.error-chip', '.map-credit', '.map-legend']) {
      const el = q(sel);
      if (el && !observed.has(el)) {
        observed.add(el);
        insetRo?.observe(el);
      }
    }
  };
  insetRo?.observe(root);
  offs.push(() => {
    insetRo?.disconnect();
    cancelAnimationFrame(insetRaf);
    clearTimeout(insetTimer);
  });

  // ───────────── compass ─────────────
  let shownHeading = NaN;
  const syncCompass = () => {
    const needles = root.querySelectorAll('.compass-needle');
    const hd = Math.round(map.heading());
    if (hd === shownHeading || !needles.length) return;
    shownHeading = hd;
    for (const n of needles) n.style.transform = `rotate(${-hd}deg)`;
    const deg = ((hd % 360) + 360) % 360;
    const label = `Map faces ${deg}°. Turn the map north up`;
    q('[data-testid="compass"]')?.setAttribute('aria-label', label);
    const fab = q('[data-testid="compass-fab"]');
    if (!fab) return;
    fab.setAttribute('aria-label', label);
    const northUp = deg <= 2 || deg >= 358;
    if (fab.hidden !== northUp) {
      fab.hidden = northUp;
      scheduleInsets();
    }
  };
  const compassTimer = setInterval(syncCompass, 200);
  offs.push(() => clearInterval(compassTimer));

  // ───────────── map taps ─────────────
  const downs = new Map();
  const dismissing = new Set();
  let multi = false;
  listen(root, 'pointerdown', (e) => {
    if (!state.menu) return;
    const t = e.target;
    if (t?.closest?.('[data-menu]')) return;
    state.menu = null;
    call('OnMapDismissMenu');
    if (sceneHost.contains(t)) dismissing.add(e.pointerId);
  }, { capture: true });
  listen(sceneHost, 'pointerdown', (e) => {
    // (this capture listener runs before the view's own: a flick of the map is still gliding if this press stops it)
    // The time of the press itself, not of this call: on a busy map the two are seconds apart, and a short tap would count as a long one.
    downs.set(e.pointerId, { x: e.clientX, y: e.clientY, t: e.timeStamp, glide: map.gliding(), far: false });
    if (downs.size > 1) multi = true;
  }, { capture: true });
  listen(sceneHost, 'pointermove', (e) => {
    const d = downs.get(e.pointerId);
    if (d && !d.far && Math.hypot(e.clientX - d.x, e.clientY - d.y) > 12) d.far = true;
  }, { capture: true, passive: true });
  listen(sceneHost, 'pointerup', (e) => {
    const d = downs.get(e.pointerId);
    downs.delete(e.pointerId);
    const wasMulti = multi;
    if (downs.size === 0) multi = false;
    const dismissed = dismissing.delete(e.pointerId);
    if (!d || wasMulti || dismissed || d.glide || d.far) return;
    if (Math.hypot(e.clientX - d.x, e.clientY - d.y) > 12 || e.timeStamp - d.t > 700) return;
    const why = !state.panelOpen || state.tool === 'why';
    const marker = why ? map.pickMarker(e.clientX, e.clientY) : null;
    const ground = map.pickGround(e.clientX, e.clientY);
    if (marker || ground) call('OnMapTap', marker, ground);
  }, { capture: true });
  listen(sceneHost, 'pointercancel', (e) => void downs.delete(e.pointerId), { capture: true });
  listen(window, 'pointerup', (e) => void dismissing.delete(e.pointerId));
  listen(window, 'pointercancel', (e) => void dismissing.delete(e.pointerId));

  // ───────────── finger drawing (fire lines, fuel painting) ─────────────
  let stroke = null;
  const brushAt = (p) => {
    if (state.brush && p) map.setBrushPreview({ x: p[0], y: p[1], radius: state.brush.radius, colour: state.brush.colour });
  };
  listen(drawLayer, 'pointerdown', (e) => {
    drawLayer.setPointerCapture?.(e.pointerId);
    stroke = { screen: [[e.clientX, e.clientY]], local: [], id: e.pointerId };
    const p = map.pickGround(e.clientX, e.clientY);
    if (p) stroke.local.push(p);
    call('OnStrokeStart');
    brushAt(p);
    scheduleAnnotations();
    e.preventDefault();
  });
  listen(drawLayer, 'pointermove', (e) => {
    if (!stroke || e.pointerId !== stroke.id) return;
    const last = stroke.screen[stroke.screen.length - 1];
    if (Math.hypot(e.clientX - last[0], e.clientY - last[1]) < 6) return;
    stroke.screen.push([e.clientX, e.clientY]);
    const p = map.pickGround(e.clientX, e.clientY);
    if (p) stroke.local.push(p);
    brushAt(p);
    scheduleAnnotations();
  });
  const endStroke = () => {
    if (!stroke) return;
    const pts = stroke.local;
    stroke = null;
    call('OnStrokeEnd', pts);
    map.setBrushPreview(null);
    scheduleAnnotations();
  };
  listen(drawLayer, 'pointerup', endStroke);
  listen(drawLayer, 'pointercancel', endStroke);

  // ───────────── annotations (pending marks, why point, strokes) ─────────────
  const SVG = 'http://www.w3.org/2000/svg';
  const el = (name, attrs) => {
    const e = document.createElementNS(SVG, name);
    for (const [k, v] of Object.entries(attrs)) e.setAttribute(k, String(v));
    return e;
  };
  const strokeElements = (d, colour, width) => [
    el('path', { d, class: 'ann-stroke-casing', style: width ? `stroke-width:${width + 4}px;opacity:.35` : '' }),
    el('path', { d, class: 'ann-stroke', style: `stroke:${colour};${width ? `stroke-width:${width}px;opacity:.55` : ''}` }),
  ];
  const group = (cls, [x, y], children) => {
    const g = el('g', { class: cls, transform: `translate(${x},${y})` });
    g.append(...children);
    return g;
  };
  let annRaf = 0;
  let annKey = '';
  function scheduleAnnotations() {
    if (!annRaf && !dead) annRaf = requestAnimationFrame(drawAnnotations);
  }
  function drawAnnotations() {
    annRaf = 0;
    if (dead) return;
    const host = sceneHost.getBoundingClientRect();
    const project = (p) => {
      const c = map.projectToScreen(p[0], p[1]);
      return c ? [c[0] - host.left, c[1] - host.top] : null;
    };
    const r1 = (v) => Math.round(v * 2) / 2;
    const path = (pts) => pts.map(([x, y], i) => `${i ? 'L' : 'M'}${r1(x)},${r1(y)}`).join(' ');
    const marks = [];
    let live = false;
    if (stroke && stroke.screen.length > 1) marks.push({ kind: 'stroke', d: path(stroke.screen.map(([x, y]) => [x - host.left, y - host.top])), colour: state.strokeColour });
    for (const m of state.marks) {
      if (stroke && m.pending) continue;
      live = true;
      if (m.kind === 'pin' || m.kind === 'why') {
        const at = project(m.points[0]);
        if (at) marks.push({ kind: m.kind, at: m.kind === 'why' ? [r1(at[0]), r1(at[1])] : at, colour: m.colour });
      } else {
        const pts = m.points.map(project).filter(Boolean);
        if (pts.length < 2) continue;
        let width;
        if (m.radius) {
          const a = project(m.points[0]);
          const b = project([m.points[0][0] + m.radius, m.points[0][1]]);
          width = a && b ? Math.max(8, Math.round(2 * Math.hypot(b[0] - a[0], b[1] - a[1]))) : 8;
        }
        marks.push({ kind: 'stroke', d: path(pts), colour: m.colour, width });
      }
    }
    const key = JSON.stringify(marks);
    if (key !== annKey) {
      annKey = key;
      annotations.replaceChildren(...marks.flatMap((m) =>
        m.kind === 'stroke'
          ? strokeElements(m.d, m.colour, m.width)
          : m.kind === 'pin'
            ? [group('ann-pin', m.at, [el('circle', { r: 22, class: 'ann-pulse', style: `stroke:${m.colour}` }), el('circle', { r: 10, class: 'ann-pin-dot', style: `fill:${m.colour}` })])]
            : [group('ann-why', m.at, [el('circle', { r: 16, class: 'ann-why-ring' }), el('circle', { r: 5, class: 'ann-why-dot' })])]));
    }
    // Keep marks glued to the terrain while the camera moves.
    if (live || stroke) annRaf = requestAnimationFrame(drawAnnotations);
  }
  offs.push(() => cancelAnimationFrame(annRaf));

  // ───────────── round menus: arrows move between items, Tab-away collapses ─────────────
  const focusable = (list) => [...list.querySelectorAll('button:not([disabled])')].filter((b) => !b.closest('[hidden]'));
  listen(root, 'keydown', (e) => {
    const menu = e.target.closest?.('[data-menu]');
    if (!menu || state.menu !== menu.dataset.menu) return;
    if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp' && e.key !== 'Home' && e.key !== 'End') return;
    const all = focusable(menu.querySelector('.menu-list'));
    if (!all.length) return;
    e.preventDefault();
    const cur = all.indexOf(document.activeElement);
    const next = e.key === 'Home' ? 0 : e.key === 'End' ? all.length - 1 : cur < 0 ? (e.key === 'ArrowDown' ? 0 : all.length - 1) : (cur + (e.key === 'ArrowDown' ? 1 : all.length - 1)) % all.length;
    all[next].focus({ preventScroll: true });
  });
  listen(root, 'focusout', (e) => {
    const to = e.relatedTarget;
    if (!to) return;
    const menu = e.target.closest?.('[data-menu]');
    if (menu && state.menu === menu.dataset.menu && !menu.contains(to)) call('OnMapDismissMenu');
    const bar = q('.sim-topbar.has-popover');
    if (bar && bar.contains(e.target) && !bar.contains(to)) call('OnPopoverLeft');
  });

  // ───────────── keys and visibility ─────────────
  listen(document, 'keydown', (e) => {
    if (e.key !== ' ') return;
    const t = e.target;
    const tag = (t?.tagName ?? '').toUpperCase();
    // Space belongs to a field, a button or the control it was aimed at; else it plays or pauses.
    if (tag === 'INPUT' || tag === 'SELECT' || tag === 'TEXTAREA' || tag === 'BUTTON' || t?.isContentEditable) return;
    e.preventDefault();
    call('OnSpace');
  });
  listen(document, 'visibilitychange', () => call('OnVisibility', document.visibilityState === 'hidden'));

  // ───────────── timeline ─────────────
  let drag = null;
  let scrubRaf = 0;
  let scrubWidth = 0;
  const areaRect = () => {
    const r = q('.tl-area').getBoundingClientRect();
    return { left: r.left, width: Math.max(1, r.width) };
  };
  const slider = () => q('.tl-slider');
  const sendMove = () => {
    scrubRaf = 0;
    if (drag?.moved) call('ScrubMove', drag.x, drag.dy, drag.width);
    if (drag) drag.moved = false;
  };
  listen(root, 'pointerdown', (e) => {
    const s = e.target.closest?.('.tl-slider');
    if (!s || drag || (e.pointerType === 'mouse' && e.button !== 0)) return;
    const a = areaRect();
    drag = { id: e.pointerId, downY: e.clientY, x: e.clientX, dy: 0, width: a.width, moved: false };
    try {
      s.setPointerCapture(e.pointerId);
    } catch { /* move / up still arrive while the pointer stays over the slider */ }
    e.preventDefault();
    s.focus({ preventScroll: true });
    call('ScrubStart', e.clientX, a.left, a.width);
  });
  listen(root, 'pointermove', (e) => {
    if (!drag || e.pointerId !== drag.id) return;
    drag.x = e.clientX;
    drag.dy = e.clientY - drag.downY;
    drag.moved = true;
    if (!scrubRaf) scrubRaf = requestAnimationFrame(sendMove);
  });
  const finishScrub = (e) => {
    if (!drag || e.pointerId !== drag.id) return;
    const d = drag;
    drag = null;
    cancelAnimationFrame(scrubRaf);
    scrubRaf = 0;
    call('ScrubEnd', e.type === 'pointerup', e.clientX, e.clientY - d.downY, d.width);
  };
  for (const t of ['pointerup', 'pointercancel', 'lostpointercapture']) listen(root, t, finishScrub);
  listen(root, 'contextmenu', (e) => {
    if (e.target.closest?.('.tl-slider, .tl-step')) e.preventDefault();
  });
  listen(root, 'keydown', (e) => {
    // The timeline's keys move the time, not the page.
    if (e.target.closest?.('.tl-slider') && ['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown', 'PageUp', 'PageDown', 'Home', 'End'].includes(e.key)) e.preventDefault();
  });
  const scrubRo = typeof ResizeObserver === 'function'
    ? new ResizeObserver(() => {
        const w = Math.round(areaRect().width);
        if (w !== scrubWidth && w > 1) {
          scrubWidth = w;
          call('ScrubWidth', w);
        }
      })
    : null;
  offs.push(() => {
    scrubRo?.disconnect();
    cancelAnimationFrame(scrubRaf);
  });

  // ‹ › held down: step again and again.
  let hold = null;
  const stopHold = () => {
    if (!hold) return;
    clearTimeout(hold.timer);
    const h = hold;
    hold = null;
    // The click that follows a pointer release is ignored; a later key press is not.
    setTimeout(() => (h.button.fromPointer = false), 60);
  };
  const tickHold = () => {
    if (!hold || hold.button.disabled) return stopHold();
    call('Step', hold.dir, hold.repeat++);
    hold.timer = setTimeout(tickHold, 110);
  };
  listen(root, 'pointerdown', (e) => {
    const b = e.target.closest?.('.tl-step');
    if (!b || b.disabled || (e.pointerType === 'mouse' && e.button !== 0)) return;
    try {
      b.setPointerCapture(e.pointerId);
    } catch { /* the release is still seen on the button */ }
    b.fromPointer = true;
    hold = { button: b, dir: b.classList.contains('tl-step-prev') ? -1 : 1, repeat: 0, timer: 0 };
    call('Step', hold.dir, hold.repeat++);
    hold.timer = setTimeout(tickHold, 420);
  });
  for (const t of ['pointerup', 'pointercancel', 'lostpointercapture']) listen(root, t, stopHold);
  // A key press (Enter / Space) arrives as a click without a pointer; a pointer's click was handled on pointerdown.
  listen(root, 'click', (e) => {
    const b = e.target.closest?.('.tl-step');
    if (!b) return;
    if (b.fromPointer) {
      b.fromPointer = false;
      return;
    }
    call('Step', b.classList.contains('tl-step-prev') ? -1 : 1, 0);
  });
  offs.push(stopHold);

  // ───────────── dock drag ─────────────
  let stopTracking = null;
  const onDockMove = (e) => {
    const dock = q('.dock');
    if (!dockDrag || e.pointerId !== dockDrag.id) return;
    const dy = e.clientY - dockDrag.y;
    if (!dockDrag.moved && Math.abs(dy) > 8) {
      dockDrag.moved = true;
      dock.classList.add('dragging');
      root.classList.add('dragging-dock');
    }
    if (dockDrag.moved && heights) dock.style.height = `${Math.max(56, Math.min(heights.full, dockDrag.h - dy))}px`;
  };
  const onDockUp = async (e) => {
    if (!dockDrag || e.pointerId !== dockDrag.id) return;
    const d = dockDrag;
    const dock = q('.dock');
    dockDrag = null;
    stopTracking?.();
    dock.classList.remove('dragging');
    root.classList.remove('dragging-dock');
    if (!d.moved) return;
    // Swallow the click that follows a drag.
    const stop = (ev) => ev.stopPropagation();
    d.src.addEventListener('click', stop, { capture: true, once: true });
    setTimeout(() => d.src.removeEventListener('click', stop, { capture: true }), 60);
    state.sheet = await call('DockDragged', dock.getBoundingClientRect().height, e.type === 'pointercancel', dockRoom);
    paintDock();
  };
  listen(root, 'pointerdown', (e) => {
    const src = e.target.closest?.('.sheet-handle, .sheet-head');
    if (!src || (e.pointerType === 'mouse' && e.button !== 0)) return;
    dockDrag = { y: e.clientY, h: q('.dock').getBoundingClientRect().height, moved: false, id: e.pointerId, src };
    // Follow the pointer on the window and do not capture it: a plain tap must still reach the tab button under the finger.
    stopTracking?.();
    window.addEventListener('pointermove', onDockMove);
    window.addEventListener('pointerup', onDockUp);
    window.addEventListener('pointercancel', onDockUp);
    stopTracking = () => {
      window.removeEventListener('pointermove', onDockMove);
      window.removeEventListener('pointerup', onDockUp);
      window.removeEventListener('pointercancel', onDockUp);
      stopTracking = null;
    };
  });
  offs.push(() => stopTracking?.());

  return {
    /** The screen changed: what is open, what is marked. */
    setState(next) {
      const before = state;
      state = next;
      observe();
      const area = q('.tl-area');
      if (area && !scrubRo?.seen) {
        scrubRo?.observe(area);
        if (scrubRo) scrubRo.seen = true;
      }
      root.classList.toggle('panel-open', state.panelOpen);
      root.classList.toggle('drawing', state.drawing);
      root.classList.toggle('menu-open', state.menu !== null);
      if (state.menu !== 'tools') root.classList.remove('dial-over-fabs');
      // While the View card is open the column rises above the Tools button.
      q('.map-fabs')?.classList.toggle('view-open', state.menu === 'view');
      root.classList.toggle('hand-left', state.handedness === 'left');
      root.classList.toggle('hand-right', state.handedness === 'right');
      root.classList.toggle('sheet-full', state.sheet === 'full' && !state.panelOpen);
      root.classList.toggle('sheet-open', state.sheet !== 'closed' && !state.panelOpen);
      paintDock();
      scheduleInsets();
      scheduleAnnotations();
      syncCompass();
      // Portrait: a menu list rises above an open dock. Side columns: an open sheet fills the column where the wide lists
      // spread, so opening a menu puts the sheet away.
      if (state.menu && state.menu !== before.menu && state.sheet !== 'closed') {
        const host = sceneHost.getBoundingClientRect();
        const dockW = q('.dock')?.getBoundingClientRect().width ?? 0;
        if (host.width && dockW > 0 && dockW < host.width * 0.6) call('OnSideSheetInTheWay');
      }
    },
    /** The point under the crosshair. */
    pickCrosshair() {
      const r = crosshair.getBoundingClientRect();
      return map.pickGround(r.left + r.width / 2, r.top + r.height / 2);
    },
    /** Keep the time bubble on the screen near the ends. */
    placeBubble(fraction) {
      const bubble = q('.tl-bubble');
      if (!bubble) return;
      const a = areaRect();
      const bw = bubble.offsetWidth;
      const cx = a.left + fraction * a.width;
      const w = document.documentElement.clientWidth;
      let dx = 0;
      if (cx - bw / 2 < 6) dx = 6 - (cx - bw / 2);
      else if (cx + bw / 2 > w - 6) dx = w - 6 - (cx + bw / 2);
      bubble.style.setProperty('--bubble-dx', `${Math.round(dx)}px`);
    },
    focus(selector) {
      q(selector)?.focus({ preventScroll: true });
    },
    focusMenuItem(menu) {
      const list = q(`[data-menu="${menu}"] .menu-list`);
      if (!list) return;
      const all = focusable(list);
      (all.find((b) => b.getAttribute('aria-pressed') === 'true') ?? all[0])?.focus({ preventScroll: true });
    },
    scrollTop(selector) {
      const e = q(selector);
      if (e) e.scrollTop = 0;
    },
    pulse(selector) {
      const e = q(selector);
      if (!e || matchMedia('(prefers-reduced-motion: reduce)').matches) return;
      e.classList.remove('pulse');
      void e.offsetWidth; // restart the one-shot animation
      e.classList.add('pulse');
      e.addEventListener('animationend', () => e.classList.remove('pulse'), { once: true });
    },
    vibrate(pattern) {
      navigator.vibrate?.(pattern);
    },
    /**
     * The test hook of the browser specs: what the run shows, readable as `window.__firesim.session.state.get()`.
     * value: the small state; records: a frame with the whole records (SpecHook.Records); hook: the calls back.
     */
    publish(value, records, hook) {
      const w = window;
      if (value.speed === -1) value.speed = Infinity;
      const now = { ...value, ...map.decode(records) };
      const invoke = (name, ...args) => hook.invokeMethodAsync(name, ...args);
      latest = now;
      w.__firesim = {
        ...w.__firesim,
        session: w.__firesim?.session ?? {
          // The snapshot is the one the map holds (with its arrays): the small state only says that there is one.
          state: { get: () => ({ ...latest, snapshot: latest.snapshot && (w.__firesim.snapshot ?? latest.snapshot) }) },
          seek: (t) => call('DebugSeek', t),
          debugForcePace: (level) => call('DebugForcePace', level),
          play: () => invoke('Play'),
          pause: () => invoke('Pause'),
          scrub: (t) => invoke('Scrub', t),
          edit: (e) => invoke('EditWind', e.id, e.x, e.y, e.radius, e.speed, e.dir, e.time),
          setWindDirection: (id, dir) => invoke('SetWindDirection', id, dir),
          removeWindDirection: (id) => invoke('RemoveWindDirection', id),
          windWeather: () => latest.windWeather,
          visibleInsights: () => latest.visibleInsights,
          mapInsights: () => latest.mapInsights,
          controller: {
            setQuality: (tier) => invoke('SetQuality', tier),
            on: (event, cb) => (event === 'snapshot' ? map.tapSnapshots(cb) : undefined),
          },
        },
        app: { sim: { showLayer: (t) => invoke('ShowLayer', t.overlay ?? null, t.sceneKey ?? null) } },
      };
    },
    dispose() {
      dead = true;
      for (const off of offs) off();
      if (window.__firesim?.session) delete window.__firesim.session;
    },
  };
}
