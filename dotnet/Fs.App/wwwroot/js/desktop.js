// What the desktop engine's screens take from the page (lane U6).
export function navigatorLike() {
  const n = navigator;
  return {
    userAgent: n.userAgent ?? null,
    maxTouchPoints: n.maxTouchPoints ?? null,
    deviceMemory: typeof n.deviceMemory === 'number' ? n.deviceMemory : null,
    mobileHint: typeof n.userAgentData?.mobile === 'boolean' ? n.userAgentData.mobile : null,
  };
}

/** The words of a problem must not be left out of sight above the Build button; the box they are about takes the keyboard. */
export function pointAt(row, box) {
  row?.scrollIntoView({ block: 'center' });
  box?.focus({ preventScroll: true });
}
