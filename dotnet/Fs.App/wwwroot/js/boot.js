// Before the first paint: the saved (or ?theme= / ?contrast=high) appearance, so a dark theme never flashes white.
// The inline script of index.html; load it in the <head> of every shell's page.
(function () {
  try {
    var q = new URLSearchParams(location.search);
    var s = {};
    try { s = JSON.parse(localStorage.getItem('firesim.settings') || '{}') || {}; } catch (e) { s = {}; }
    var theme = q.get('theme') || s.theme || 'system';
    var dark = theme === 'dark' || (theme !== 'light' && matchMedia('(prefers-color-scheme: dark)').matches);
    var root = document.documentElement;
    root.dataset.theme = dark ? 'dark' : 'light';
    root.style.colorScheme = dark ? 'dark' : 'light';
    if (q.get('contrast') === 'high' || s.highContrast === true) root.dataset.contrast = 'high';
    var meta = document.querySelector('meta[name="theme-color"]');
    if (meta) meta.setAttribute('content', dark ? '#e0a100' : '#fbbc04');
  } catch (e) { /* keep the page's defaults */ }
})();

// Start-up diagnostics (src/ui/bootDiagnostics.ts): which boot step runs, every uncaught error, and — if the app has not
// started after 15 s — the step it is stuck on, with Keep waiting, Reload and Show details, in place of an endless
// "Loading FireSim…". On a phone in the field this is the only debugging information there is. A shell that is not a web
// page sets window.fsPlatform before this script.
(function () {
  var BOOT_WATCHDOG_MS = 15000;
  var errors = [];
  var step = 'modules';
  var LABELS = { settings: 'reading your saved settings', modules: 'loading the simulation and 3-D modules', app: 'opening the first screen' };

  function describe(reason) {
    if (reason instanceof Error) return reason.name + ': ' + reason.message + (reason.stack ? '\n' + reason.stack.split('\n').slice(1, 4).join('\n') : '');
    try { return typeof reason === 'string' ? reason : JSON.stringify(reason); } catch (e) { return String(reason); }
  }

  window.addEventListener('error', function (e) {
    errors.push('error: ' + e.message + (e.filename ? ' (' + e.filename.split('/').pop() + ':' + e.lineno + ')' : ''));
  });
  window.addEventListener('unhandledrejection', function (e) { errors.push('unhandled rejection: ' + describe(e.reason)); });

  function webgl2() {
    try {
      var gl = document.createElement('canvas').getContext('webgl2');
      if (!gl) return 'no';
      var dbg = gl.getExtension('WEBGL_debug_renderer_info');
      var renderer = dbg ? String(gl.getParameter(dbg.UNMASKED_RENDERER_WEBGL)) : 'yes';
      var lose = gl.getExtension('WEBGL_lose_context');
      if (lose) lose.loseContext();
      return renderer;
    } catch (e) {
      return 'error';
    }
  }

  function diagnosticsText() {
    var lines = [
      'FireSim diagnostics — ' + new Date().toISOString(),
      'step: ' + step,
      'platform: ' + (window.fsPlatform || 'web') + ' (native: ' + Boolean(window.fsPlatform) + ')',
      'user agent: ' + navigator.userAgent,
      'module workers: ' + (typeof Worker !== 'undefined' ? 'yes' : 'no') + ' · WebGL2: ' + webgl2(),
      'memory: ' + (navigator.deviceMemory || '?') + ' GB · cores: ' + (navigator.hardwareConcurrency || '?'),
      'url: ' + location.href,
      'errors (' + errors.length + '):',
    ];
    return lines.concat(errors.length ? errors.map(function (e) { return '  ' + e; }) : ['  none']).join('\n');
  }

  function esc(s) {
    return s.replace(/[&<>"]/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]; });
  }

  function showStuck() {
    var splash = document.querySelector('.boot-splash');
    if (!splash) return;
    var box = document.createElement('div');
    box.className = 'boot-stuck';
    box.setAttribute('role', 'alert');
    box.innerHTML =
      '<p><strong>FireSim is taking longer than expected to start.</strong></p>' +
      '<p>Stuck while ' + esc(LABELS[step] || step) + '.</p>' +
      '<div class="boot-actions">' +
      '<button type="button" class="btn" data-act="wait">Keep waiting</button>' +
      '<button type="button" class="btn" data-act="reload">Reload</button>' +
      '<button type="button" class="btn" data-act="details">Show details</button>' +
      '</div><pre class="boot-details" hidden></pre>';
    splash.appendChild(box);
    var pre = box.querySelector('pre');
    box.addEventListener('click', function (e) {
      var button = e.target.closest('button');
      var act = button && button.dataset.act;
      if (act === 'reload') location.reload();
      else if (act === 'wait') box.remove();
      else if (act === 'details') {
        pre.hidden = false;
        pre.textContent = diagnosticsText();
        if (navigator.clipboard) navigator.clipboard.writeText(pre.textContent).catch(function () {});
      }
    });
  }

  var watchdog = setTimeout(showStuck, BOOT_WATCHDOG_MS);
  window.fsBoot = {
    step: function (name) { step = name; },
    done: function () { step = 'running'; clearTimeout(watchdog); },
    errors: function () { return errors.slice(); },
    text: diagnosticsText,
  };
})();
