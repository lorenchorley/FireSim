// What the Model card and the Statistics screen ask of the page itself.

/** `navigator.hardwareConcurrency` and `deviceMemory`; null where the browser does not say. */
export function phone() {
  return { cores: navigator.hardwareConcurrency ?? null, memoryGb: navigator.deviceMemory ?? null };
}
