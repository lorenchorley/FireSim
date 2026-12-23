import { describe, expect, it } from 'vitest';
import type { ToWorker } from '../src/sim/protocol';
import { FRAME_OVERHEAD_BYTES } from './engine';
import { Intake } from './intake';

const EACH = 1000;
/** Room for `n` messages of EACH bytes. */
const room = (n: number): Intake => new Intake(n * (EACH + FRAME_OVERHEAD_BYTES));
type Type = ToWorker['type'];

describe('Intake', () => {
  /**
   * What:  three messages of each kind that the simulation records, with room for two.
   * Why:   a client could fill the memory with fires and changes, a few bytes at a time.
   * ELI18: The simulation remembers each fire and each change. There is a limit. The host refuses more.
   */
  it.each<Type>(['ignite', 'edit', 'removeEdit', 'removeIgnition', 'setOption', 'setQuality'])('Intake refuses a recorded message (%s) when there is no room left', (type) => {
    // Arrange
    const intake = room(2);
    // Act
    const taken = [1, 2, 3].map(() => intake.take(type, EACH, true));
    // Assert
    expect(taken).toEqual([true, true, false]);
  });

  /**
   * What:  ten questions or rewinds to a simulation that is ready, with room for one message.
   * Why:   a long session in which the user asks many questions would stop answering.
   * ELI18: A question to a ready simulation is answered at once. Nothing is kept. There is no limit.
   */
  it.each<Type>(['explain', 'rewind'])('Intake counts nothing for a message (%s) when the simulation is ready and does not record it', (type) => {
    // Arrange
    const intake = room(1);
    // Act
    const taken = Array.from({ length: 10 }, () => intake.take(type, EACH, true));
    // Assert
    expect(taken.every(Boolean)).toBe(true);
  });

  /**
   * What:  two questions or rewinds during the spin-up, with room for one.
   * Why:   what waits for the end of the spin-up would have no limit.
   * ELI18: The simulation is not ready. Messages wait in a line. The line has a maximum length.
   */
  it.each<Type>(['explain', 'rewind'])('Intake counts a message (%s) when it waits for the spin-up', (type) => {
    // Arrange
    const intake = room(1);
    // Act
    const taken = [1, 2].map(() => intake.take(type, EACH, false));
    // Assert
    expect(taken).toEqual([true, false]);
  });

  /**
   * What:  run, pause and init with a full budget.
   * Why:   a user at the limit could not stop the run or start another scenario.
   * ELI18: The limit is reached. The user can still start, stop and begin again.
   */
  it.each<Type>(['run', 'pause', 'init'])('Intake takes %s when there is no room left', (type) => {
    // Arrange
    const intake = room(1);
    intake.take('edit', EACH, true);
    // Act
    const taken = intake.take(type, 1e9, false);
    // Assert
    expect(taken).toBe(true);
  });

  /**
   * What:  a full budget after a reset.
   * Why:   the changes of one scenario would count against the next one.
   * ELI18: A new scenario starts. The old changes are gone. All the room is free again.
   */
  it('Intake has all its room again when another scenario starts', () => {
    // Arrange
    const intake = room(1);
    intake.take('edit', EACH, true);
    // Act
    intake.reset();
    // Assert
    expect(intake.take('edit', EACH, true)).toBe(true);
  });
});
