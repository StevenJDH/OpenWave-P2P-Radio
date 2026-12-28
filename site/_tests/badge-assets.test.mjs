import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import assert from 'node:assert/strict';
import test from 'node:test';

const images = fileURLToPath(new URL('../assets/images/', import.meta.url));
const icons = fileURLToPath(new URL('../assets/icons/', import.meta.url));
const desktop = fileURLToPath(new URL('../../src/OpenWave.Desktop/Assets/', import.meta.url));

for (const [directory, filename] of [
  [images, 'openwave-listen.svg'],
  [images, 'openwave-listen-st.svg'],
  [images, 'openwave-listen-banner.svg'],
  [images, 'openwave-listen-banner-st.svg'],
  [images, 'openwave-listen-compact.svg'],
  [images, 'openwave-listen-compact-st.svg'],
  [icons, 'openwave-radio-tower.svg'],
]) {
  test(`${filename} is a shared vector-only asset`, () => {
    const svg = readFileSync(join(directory, filename), 'utf8');
    const packaged = readFileSync(join(desktop, filename), 'utf8');
    assert.equal(packaged, svg, 'Desktop preview must render exactly the hosted artwork');
    assert.match(svg, /<svg [^>]+viewBox=/);
    assert.match(svg, /#A7F3D0/);
    assert.match(svg, /M28\.99,60\.53 A30\.80,30\.80/); // Discover station tower
    assert.doesNotMatch(svg, /<image\b|data:image\/|<foreignObject\b|<script\b/i);
  });
}

test('button dimensions and SVG viewports match the expected artwork', () => {
  for (const [file, width, height, viewBox] of [
    ['openwave-listen.svg', 318, 75, '0 0 509 120'],
    ['openwave-listen-compact.svg', 329, 54, '0 0 329 54'],
  ]) {
    const svg = readFileSync(join(images, file), 'utf8');
    assert.match(svg, new RegExp(`width="${width}" height="${height}" viewBox="${viewBox}"`));
    assert.match(svg, /<!-- Outlined Inter lettering/);
  }
});
