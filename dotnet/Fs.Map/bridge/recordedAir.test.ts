import { describe, expect, it } from 'vitest';
import { SliceRecorder, sliceLineKey } from '../../../src/render/slice/sliceRecorder';
import { makeSliceData } from '../../../src/render/slice/testing';
import type { SliceData } from '../../../src/render/slice/types';
import { recordedAirDue, timeThatReadsTheRecording } from '../../e2e/recordedAir';

// A run of the browser spec that failed: the engine made no picture between 7500 and 7680, and the history keeps the air of 7500.
const PICTURES = [7200, 7260, 7440, 7500, 7680, 7800];

/** The slice of the air of the picture at `t`: the wind says which one it is. */
const sliceOfPicture = (t: number): SliceData =>
  makeSliceData({ kind: 'prognostic', columns: 4, rows: 3, a: [0, 0], b: [300, 0], zMin: 0, zMax: 200, topAsl: 200, ground: () => 0, modelGround: () => 0, wind: () => [t / 1000, 0, 0], airTime: t, shownTime: t });

/** The recorder of the map after it was given every picture. */
function recorded(): { rec: SliceRecorder; line: SliceData['line'] } {
  const rec = new SliceRecorder();
  const line = sliceOfPicture(0).line;
  rec.setLine(sliceLineKey(line));
  for (const t of PICTURES) if (rec.arrive(t)) rec.store(sliceOfPicture(t), t);
  return { rec, line };
}

describe('recordedAirDue', () => {
  /** What:  the answer for a time two minutes after a keyframe, before the next picture.
   *  Why:   the spec asked for recorded air there, and failed about every second run although no air was lost.
   *  ELI18: The simulation made no new picture yet. The map already shows the newest air, so there is nothing newer to read. */
  it('recordedAirDue asks for no recorded air when the newest picture is the keyframe that the picture on screen carries (D7)', () => {
    // Arrange
    const { rec, line } = recorded();
    // Act
    const due = recordedAirDue(PICTURES, 7620, 7500);
    // Assert
    expect([due, rec.read(line, 7620, 'prognostic', 7500, null)?.recordedAt ?? null]).toEqual([null, null]);
  });

  /** What:  the answer for every half minute of the recording, against the real recorder.
   *  Why:   a rule that says "nothing due" too often would let a recorder that lost pictures pass the browser spec.
   *  ELI18: The rule and the recorder must always name the same picture. */
  it('recordedAirDue names the picture that the recorder reads when any time of the recording is shown (D7)', () => {
    // Arrange
    const { rec, line } = recorded();
    const shown = Array.from({ length: 21 }, (_, i) => 7200 + 30 * i);
    const keyframe = (t: number): number => Math.floor(t / 300) * 300;
    // Act
    const due = shown.map((t) => recordedAirDue(PICTURES, t, keyframe(t)));
    // Assert
    expect(due).toEqual(shown.map((t) => rec.read(line, t, 'prognostic', keyframe(t), null)?.recordedAt ?? null));
  });

  /** What:  the answer when the recorder missed the picture at 7440.
   *  Why:   the corrected rule must still find a real loss, or a kept line could record nothing without a failing test.
   *  ELI18: We take one picture away from the recorder. The rule must see that it is missing. */
  it('recordedAirDue differs from what the recorder reads when the recorder missed a picture (D7)', () => {
    // Arrange
    const rec = new SliceRecorder();
    const line = sliceOfPicture(0).line;
    rec.setLine(sliceLineKey(line));
    for (const t of PICTURES) if (t !== 7440 && rec.arrive(t)) rec.store(sliceOfPicture(t), t);
    // Act
    const due = recordedAirDue(PICTURES, 7470, 7200);
    // Assert
    expect(due).not.toBe(rec.read(line, 7470, 'prognostic', 7200, null)?.recordedAt ?? null);
  });
});

describe('timeThatReadsTheRecording', () => {
  /** What:  the time that is chosen near 7620, where nothing has to be read.
   *  Why:   the spec would look at pictures that prove nothing about the recording.
   *  ELI18: The test needs a moment where the recording is really used. This function finds the nearest one. */
  it('timeThatReadsTheRecording gives a time whose picture needs the recording when the wanted time does not (D7)', () => {
    // Arrange
    const wanted = 7620;
    // Act
    const t = timeThatReadsTheRecording(PICTURES, wanted);
    // Assert
    expect([-45, 0, 45].map((d) => recordedAirDue(PICTURES, t + d, Math.floor((t + d) / 300) * 300))).not.toContain(null);
  });
});
