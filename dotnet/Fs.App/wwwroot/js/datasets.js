// The browser calls of the Data sets screen (src/ui/screens/datasets.ts): the list's scroll and the sort menu.
export function scrollOf(el) { return el?.scrollTop ?? 0; }

export function setScroll(el, top) { if (el) el.scrollTop = top; }

/** A press outside the open sort menu closes it. */
export function watchOutside(menu, button, dotnet) {
  const down = (e) => {
    if (!menu.contains(e.target) && !button.contains(e.target)) void dotnet.invokeMethodAsync('OutsideSort');
  };
  document.addEventListener('pointerdown', down, true);
  return { dispose: () => document.removeEventListener('pointerdown', down, true) };
}
