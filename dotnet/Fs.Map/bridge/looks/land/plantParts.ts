/** What the looks that draw plants share: the leaf sheets as pictures for the graphics card, and meshes that are drawn many times. */
import * as THREE from 'three';
import { leafAtlas } from '../../../../../src/render/treeTextures';
import { landLeaves } from './landLeaves';
import type { PlantMesh } from './treeMaker';

export function sheet(img: { width: number; height: number; mips: { data: Uint8Array; width: number; height: number }[] }): THREE.DataTexture {
  const t = new THREE.DataTexture(img.mips[0]!.data as Uint8Array<ArrayBuffer>, img.width, img.height, THREE.RGBAFormat, THREE.UnsignedByteType);
  t.mipmaps = img.mips.map((m) => ({ data: m.data as Uint8Array<ArrayBuffer>, width: m.width, height: m.height }));
  t.minFilter = THREE.LinearMipmapLinearFilter;
  t.magFilter = THREE.LinearFilter;
  t.anisotropy = 4;
  t.needsUpdate = true;
  return t;
}

/** The sheet of leaves of today's trees (src/render/treeTextures.ts). */
export const todaySheet = (): THREE.DataTexture => sheet(leafAtlas());

/** The sheet of landLeaves.ts, in pieces: one step for each frame. */
export function* landSheet(): Generator<unknown, THREE.DataTexture> {
  return sheet(yield* landLeaves());
}

/** The same mesh with room for a list of plants. */
export function withPlants(base: THREE.BufferGeometry, room: number): THREE.InstancedBufferGeometry {
  const g = new THREE.InstancedBufferGeometry();
  for (const [name, a] of Object.entries(base.attributes)) if (name !== 'aPlant') g.setAttribute(name, a);
  g.setIndex(base.getIndex());
  g.setAttribute('aPlant', new THREE.InstancedBufferAttribute(new Float32Array(room), 1));
  g.instanceCount = 0;
  return g;
}

/** The card of a far plant: in three parts up its height, so that it bends on the same curve as its mesh (plantWind.ts), and after them the same card in one part. */
export function farCard(): THREE.BufferGeometry {
  const g = new THREE.PlaneGeometry(1, 1, 1, 3);
  g.setIndex([...g.getIndex()!.array, 0, 6, 1, 6, 7, 1]);
  return g;
}

/** Draws the card of farCard() in three parts, or in one when nothing bends. Returns its triangles. */
export function drawCard(card: THREE.BufferGeometry, bends: boolean): number {
  card.setDrawRange(bends ? 0 : 18, bends ? 18 : 6);
  return bends ? 6 : 2;
}

export function geometryOf(m: PlantMesh): THREE.BufferGeometry {
  const g = new THREE.BufferGeometry();
  g.setAttribute('position', new THREE.Float32BufferAttribute(m.pos, 3));
  g.setAttribute('normal', new THREE.Float32BufferAttribute(m.nor, 3));
  g.setAttribute('uv', new THREE.Float32BufferAttribute(m.uv, 2));
  g.setAttribute('aMat', new THREE.Float32BufferAttribute(m.mat, 4));
  g.setIndex(m.idx);
  return g;
}
