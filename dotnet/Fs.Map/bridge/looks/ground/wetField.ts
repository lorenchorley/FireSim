/**
 * How wet the rain has made the ground of each cell, 0 to 1 (0 to 255), out of the simulated moisture of the dead fuel (J13). Pure.
 * The model lets dry air, sun, night and dew move this moisture only so far; what lies above comes from its rain memory. So the
 * ground is wet only where simulated rain has fallen through the crowns, and it dries as the model says.
 */

/** Dead fuel moisture (%) where wet ground begins to show, and where it is fully wet. */
export const WET_FROM = 32;
export const WET_FULL = 60;

export function wetField(moisture: ArrayLike<number>): Uint8Array<ArrayBuffer> {
  const out = new Uint8Array(moisture.length);
  for (let k = 0; k < out.length; k++) {
    const v = (moisture[k]! - WET_FROM) / (WET_FULL - WET_FROM);
    out[k] = v > 0 ? Math.round(255 * Math.min(1, v)) : 0;
  }
  return out;
}
