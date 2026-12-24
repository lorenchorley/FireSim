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
