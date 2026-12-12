'use strict';
// v1.36.2: ColorOS (user's OPPO Find X7 Ultra) puts a black plate behind any icon whose background is transparent
// (the 1.36.0 adaptive icon and the 1.36.1 legacy PNG alike). The adaptive icon is back with an opaque white
// background layer, the folded-ribbon triangle as foreground inside the safe zone, and the themed (monochrome) layer.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('fs');
const path = require('path');
const zlib = require('zlib');

const ROOT = path.join(__dirname, '../..');
const RES = path.join(ROOT, 'app/src/main/res');
const DENS = { mdpi: 1, hdpi: 1.5, xhdpi: 2, xxhdpi: 3, xxxhdpi: 4 };

function png(file) {
  const b = fs.readFileSync(file);
  let off = 8, w = 0, h = 0, type = 0;
  const idat = [];
  while (off < b.length) {
    const len = b.readUInt32BE(off), kind = b.toString('latin1', off + 4, off + 8), data = b.subarray(off + 8, off + 8 + len);
    if (kind === 'IHDR') { w = data.readUInt32BE(0); h = data.readUInt32BE(4); type = data[9]; assert.equal(data[8], 8); assert.equal(data[12], 0); }
    if (kind === 'IDAT') idat.push(data);
    off += 12 + len;
  }
  assert.equal(type, 6, file + ' RGBA');
  const raw = zlib.inflateSync(Buffer.concat(idat)), stride = w * 4, out = Buffer.alloc(h * stride);
  for (let y = 0; y < h; y++) {
    const f = raw[y * (stride + 1)], line = raw.subarray(y * (stride + 1) + 1, (y + 1) * (stride + 1));
    for (let x = 0; x < stride; x++) {
      const a = x >= 4 ? out[y * stride + x - 4] : 0, up = y ? out[(y - 1) * stride + x] : 0, c = x >= 4 && y ? out[(y - 1) * stride + x - 4] : 0;
      let v = line[x];
      if (f === 1) v += a; else if (f === 2) v += up; else if (f === 3) v += (a + up) >> 1;
      else if (f === 4) { const p = a + up - c, pa = Math.abs(p - a), pb = Math.abs(p - up), pc = Math.abs(p - c); v += pa <= pb && pa <= pc ? a : pb <= pc ? up : c; }
      out[y * stride + x] = v & 255;
    }
  }
  return { w, h, px: (x, y) => Array.from(out.subarray((y * w + x) * 4, (y * w + x) * 4 + 4)) };
}

test('v1.36.2 icon: adaptive-icon with an opaque white background, foreground and monochrome', () => {
  const colors = fs.readFileSync(path.join(RES, 'values/colors.xml'), 'utf8');
  assert.match(colors, /<color name="icon_bg">#FFFFFF<\/color>/);
  for (const n of ['app_icon.xml', 'app_icon_round.xml']) {
    const x = fs.readFileSync(path.join(RES, 'mipmap-anydpi-v26', n), 'utf8');
    assert.match(x, /<adaptive-icon /);
    assert.match(x, /<background android:drawable="@color\/icon_bg" \/>/, n + ' background must be a solid colour');
    assert.doesNotMatch(x, /<background[^>]*transparent/);
    assert.match(x, /<foreground android:drawable="@mipmap\/ic_launcher_fg" \/>/);
    assert.match(x, /<monochrome android:drawable="@drawable\/ic_launcher_monochrome" \/>/);
  }
  const m = fs.readFileSync(path.join(RES, 'drawable/ic_launcher_monochrome.xml'), 'utf8');
  assert.match(m, /android:viewportWidth="108"/);
  const pts = [...m.matchAll(/([\d.]+),([\d.]+)/g)].map((q) => [+q[1], +q[2]]);
  assert.ok(pts.length > 30);
  for (const [x, y] of pts) assert.ok(Math.hypot(x - 54, y - 54) <= 33, 'monochrome inside the 66 dp safe zone: ' + x + ',' + y);
});

test('v1.36.2 icon: foreground triangle inside the safe zone, optically centred, not too small', () => {
  for (const [d, k] of Object.entries(DENS)) {
    const fg = png(path.join(RES, `mipmap-${d}`, 'ic_launcher_fg.png'));
    assert.equal(fg.w, Math.round(108 * k), d);
    let rOpaque = 0, rAny = 0, x0 = 1e9, x1 = -1, y0 = 1e9, y1 = -1;
    for (let y = 0; y < fg.h; y++) for (let x = 0; x < fg.w; x++) {
      const a = fg.px(x, y)[3], r = Math.hypot((x + 0.5) / k - 54, (y + 0.5) / k - 54);
      if (a > 3) rAny = Math.max(rAny, r);
      if (a > 127) { rOpaque = Math.max(rOpaque, r); x0 = Math.min(x0, x); x1 = Math.max(x1, x); y0 = Math.min(y0, y); y1 = Math.max(y1, y); }
    }
    assert.ok(rAny <= 33, d + ' shadow inside the safe zone ' + rAny);
    assert.ok(rOpaque / 33 >= 0.8 && rOpaque / 33 <= 0.9, d + ' artwork fills 80-90 % of the safe zone ' + rOpaque);
    const cx = (x0 + x1 + 1) / 2 / k - 54, cy = (y0 + y1 + 1) / 2 / k - 54;
    assert.ok(cx > 0.5 && cx < 3.5, d + ' bbox nudged right for optical centring ' + cx);
    assert.ok(Math.abs(cy) < 1, d + ' vertically centred ' + cy);
  }
});

test('v1.36.2 icon: legacy PNGs are a white plate (rounded square / circle) with the triangle', () => {
  for (const [d, k] of Object.entries(DENS)) {
    for (const n of ['app_icon.png', 'app_icon_round.png']) {
      const lg = png(path.join(RES, `mipmap-${d}`, n));
      const c = Math.round(3 * k) + 1;                       // just inside the plate's top-left, away from the art
      const p = lg.px(Math.round(lg.w / 2), c + Math.round(k));
      assert.deepEqual(p, [255, 255, 255, 255], d + ' ' + n + ' white plate at the top edge');
      assert.equal(lg.px(0, 0)[3], 0, d + ' ' + n + ' transparent corner');
      const mid = lg.px(Math.round(lg.w * 0.45), Math.round(lg.h / 2));
      assert.ok(mid[0] > 120 && mid[1] < 90 && mid[3] === 255, d + ' ' + n + ' red triangle in the middle ' + mid);
    }
  }
});

test('v1.36.2: in-app icon and splash keep the bare transparent PNG, never the white plate', () => {
  const u = fs.readFileSync(path.join(ROOT, 'app/src/main/java/com/google/android/youtube/pro/Ui.java'), 'utf8');
  assert.match(u, /getDrawableForDensity\(R\.mipmap\.app_icon_bare,/);
  assert.match(fs.readFileSync(path.join(RES, 'drawable-v31/splash_icon.xml'), 'utf8'), /@mipmap\/app_icon_bare/);
  for (const d of Object.keys(DENS)) {
    const b = png(path.join(RES, `mipmap-${d}`, 'app_icon_bare.png'));
    assert.equal(b.px(Math.round(b.w / 2), 1)[3], 0, d + ' bare PNG has no plate');
  }
});

test('v1.36.2 changelog: white plate instead of black, themed icon back', () => {
  const c = fs.readFileSync(path.join(ROOT, 'CHANGELOG.md'), 'utf8');
  const s = c.slice(c.indexOf('## v1.36.2'), c.indexOf('## v1.36.1'));
  assert.match(s, /黑色底板/);
  assert.match(s, /白色/);
  assert.match(s, /主题图标/);
});
