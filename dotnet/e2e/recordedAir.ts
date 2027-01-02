// What the Air slice has to show at a time inside a recording, from the pictures that the recorder was given. The browser spec
// judges the real map with it; Fs.Map/bridge/recordedAir.test.ts judges it against the real recorder.

/** Air that is newer than the picture's own by this much (s) or less is no gain: the recorder leaves the picture its own air. */
const TIE_S = 0.5;
/** The history keeps the air of the first picture of every window of this length (s). */
const KEYFRAME_S = 300;
/** A tap on the timeline lands this near (s) to the time asked. */
const TAP_S = 45;

/** The newest of `pictures` (s, ascending) at or before `shown`, or null. */
const newestAt = (pictures: readonly number[], shown: number): number | null => pictures.filter((t) => t <= shown + TIE_S).at(-1) ?? null;

/**
 * The time of the recorded air that the slice has to read at `shown`, or null when the picture's own air is as new as the newest
 * picture. The engine skips pictures when it makes too many per second of real time, so that can be minutes after a keyframe and not
 * only at one: with pictures at 7500 and 7680, the picture at 7620 carries the air of 7500, which is all there is.
 */
export function recordedAirDue(pictures: readonly number[], shown: number, pictureAir: number | null): number | null {
  const newest = newestAt(pictures, shown);
  return newest !== null && newest > (pictureAir ?? -Infinity) + TIE_S ? newest : null;
}

/** The time nearest to `wanted` where the slice has to read the recording wherever the tap lands; `wanted` itself when there is none. */
export function timeThatReadsTheRecording(pictures: readonly number[], wanted: number): number {
  const readsIt = (shown: number): boolean => {
    const newest = newestAt(pictures, shown);
    if (newest === null) return false;
    const first = pictures.find((t) => Math.floor(t / KEYFRAME_S) === Math.floor(newest / KEYFRAME_S));
    return newest !== first;
  };
  let best = wanted;
  let off = Infinity;
  const last = pictures.at(-1) ?? 0;
  for (let t = Math.ceil((pictures[0] ?? 0) / 15) * 15; t + TAP_S < last; t += 15) {
    let all = true;
    for (let d = -TAP_S; d <= TAP_S && all; d += 15) all = readsIt(t + d);
    if (all && Math.abs(t - wanted) < off) [best, off] = [t, Math.abs(t - wanted)];
  }
  return best;
}
