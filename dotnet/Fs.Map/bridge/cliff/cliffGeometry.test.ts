import { describe, expect, it } from 'vitest';
import { drawnHeight, fitRim, maskOf, rimEdges, skirtOf, vertexNormals } from './cliffGeometry';

/** A mesh of 3 x 2 points, 20 m apart, the second square split the other way. Heights: z = x + 2 y. */
const ground = {
  positions: new Float32Array([0, 0, 0, 20, 0, 20, 40, 0, 40, 0, 20, 40, 20, 20, 60, 40, 20, 80]),
  index: [0, 1, 4, 0, 4, 3, 1, 2, 4, 2, 5, 4],
};
/** A square of 10 m with a point in the middle: four triangles, counter-clockwise from above. */
const fan = {
  positions: new Float32Array([0, 0, 0, 10, 0, 0, 10, 10, 0, 0, 10, 0, 5, 5, 0]),
  triangles: [0, 1, 4, 1, 2, 4, 2, 3, 4, 3, 0, 4],
  rim: new Uint8Array([255, 255, 255, 255, 0]),
};

describe('maskOf', () => {
  /** What:  the mask has 255 in the texel of each replaced square and 0 elsewhere.
   *  Why:   without it the wrong ground squares are cut out and the map has holes.
   *  ELI18: The mask tells the map which squares not to draw. Only the listed squares are marked. */
  it('maskOf marks only the listed squares when corners are given (MAP hole)', () => {
    // Arrange
    const grid = { nx: 4, ny: 3, cellSize: 10, x0: 0, y0: 0 };
    // Act
    const mask = maskOf([1, 6], grid); // squares (1, 0) and (2, 1)
    // Assert
    expect([...mask]).toEqual([0, 255, 0, 0, 0, 255]);
  });
});

describe('drawnHeight', () => {
  /** What:  the height comes from the triangle that holds the point, for both ways of splitting a square.
   *  Why:   a wrong height leaves a step between the wall and the ground.
   *  ELI18: The function reads the height of the ground that you see. It is correct in each triangle. */
  it('drawnHeight gives the plane of the triangle when the point is in either split (MAP rim)', () => {
    // Arrange
    const height = drawnHeight(ground.positions, ground.index);
    // Act
    const got = [height(5, 2), height(5, 15), height(25, 2), height(38, 18)];
    // Assert
    expect(got).toEqual([9, 35, 29, 74]);
  });
});

describe('fitRim', () => {
  /** What:  a point of weight 255 goes to the drawn height, one of weight 0 stays, one between goes part of the way.
   *  Why:   the wall would float above or sink under the coarse ground at its border.
   *  ELI18: The border of the wall moves to the ground. The inside of the wall does not move. */
  it('fitRim moves a point by its weight when the drawn ground differs (MAP rim)', () => {
    // Arrange
    const positions = new Float32Array([0, 0, 100, 1, 0, 100, 2, 0, 100]);
    const rim = new Uint8Array([255, 51, 0]);
    // Act
    const out = fitRim(positions, rim, [100, 100, 100], () => 90);
    // Assert
    expect([out[2], out[5], out[8]]).toEqual([90, 98, 100]);
  });
});

describe('rimEdges and skirtOf', () => {
  /** What:  the rim of a fan of four triangles is its four outer edges.
   *  Why:   a skirt on inner edges would show as blades inside the wall.
   *  ELI18: The function finds the outer border of the wall. It does not return inner lines. */
  it('rimEdges returns the outer edges only when the mesh is closed inside (MAP skirt)', () => {
    // Arrange
    const { triangles, rim } = fan;
    // Act
    const edges = rimEdges(triangles, rim);
    // Assert
    expect(edges).toEqual([0, 1, 1, 2, 2, 3, 3, 0]);
  });

  /** What:  the skirt hangs one new point under each rim point and two triangles under each edge.
   *  Why:   without it a gap shows the sky between the wall and the ground.
   *  ELI18: A short wall goes down below the border. It hides small holes. */
  it('skirtOf hangs a wall of the given depth when there are rim edges (MAP skirt)', () => {
    // Arrange
    const edges = rimEdges(fan.triangles, fan.rim);
    // Act
    const skirt = skirtOf(fan.positions, edges, 5, 5);
    // Assert
    expect([skirt.from.length, skirt.triangles.length / 3, skirt.positions[2]]).toEqual([4, 8, -5]);
  });
});

describe('vertexNormals', () => {
  /** What:  a flat mesh seen from above has normals straight up, of length 1.
   *  Why:   a wrong sense makes the walls black in daylight.
   *  ELI18: The normal tells the light where the surface looks. For a flat floor it looks up. */
  it('vertexNormals point up when the triangles turn counter-clockwise (same light)', () => {
    // Arrange
    const { positions, triangles } = fan;
    // Act
    const n = vertexNormals(positions, triangles);
    // Assert
    expect([...n]).toEqual([0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1]);
  });
});
