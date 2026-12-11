'use strict';
// v1.36: launcher icon B (transparent, irregular) and the native visual polish (read as files / text:
// jsdom cannot run Android code).
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('fs');
const path = require('path');
const zlib = require('zlib');

const ROOT = path.join(__dirname, '../..');
const RES = path.join(ROOT, 'app/src/main/res');
const SRC = path.join(ROOT, 'app/src/main/java/com/google/android/youtube/pro');
const read = (f) => fs.readFileSync(path.join(SRC, f), 'utf8');
const DENS = { mdpi: 1, hdpi: 1.5, xhdpi: 2, xxhdpi: 3, xxxhdpi: 4 };

/** Minimal PNG reader: 8-bit RGBA, not interlaced (what the icon script writes). */
function png(file) {
  const b = fs.readFileSync(file);
  assert.equal(b.toString('latin1', 1, 4), 'PNG', file);
  let off = 8, w = 0, h = 0, depth = 0, type = 0, inter = 0;
  const idat = [];
  while (off < b.length) {
    const len = b.readUInt32BE(off), kind = b.toString('latin1', off + 4, off + 8), data = b.subarray(off + 8, off + 8 + len);
    if (kind === 'IHDR') { w = data.readUInt32BE(0); h = data.readUInt32BE(4); depth = data[8]; type = data[9]; inter = data[12]; }
    if (kind === 'IDAT') idat.push(data);
    off += 12 + len;
  }
  assert.equal(depth, 8, file + ' bit depth');
  assert.equal(type, 6, file + ' must be RGBA (transparent)');
  assert.equal(inter, 0, file + ' interlaced');
  const raw = zlib.inflateSync(Buffer.concat(idat));
  const bpp = 4, stride = w * bpp, out = Buffer.alloc(h * stride);
  for (let y = 0; y < h; y++) {
    const f = raw[y * (stride + 1)], line = raw.subarray(y * (stride + 1) + 1, (y + 1) * (stride + 1));
    for (let x = 0; x < stride; x++) {
      const a = x >= bpp ? out[y * stride + x - bpp] : 0, up = y ? out[(y - 1) * stride + x] : 0,
        c = x >= bpp && y ? out[(y - 1) * stride + x - bpp] : 0;
      let v = line[x];
      if (f === 1) v += a; else if (f === 2) v += up; else if (f === 3) v += (a + up) >> 1;
      else if (f === 4) { const p = a + up - c, pa = Math.abs(p - a), pb = Math.abs(p - up), pc = Math.abs(p - c); v += pa <= pb && pa <= pc ? a : pb <= pc ? up : c; }
      out[y * stride + x] = v & 255;
    }
  }
  return { w, h, alpha: (x, y) => out[(y * w + x) * 4 + 3] };
}

function maxRadius(img, minAlpha) {
  const c = (img.w - 1) / 2;
  let r = 0;
  for (let y = 0; y < img.h; y++) for (let x = 0; x < img.w; x++) if (img.alpha(x, y) > minAlpha) r = Math.max(r, Math.hypot(x - c, y - c));
  return r;
}

test('v1.36 icon: adaptive icon has a transparent background, the B foreground and a monochrome layer', () => {
  for (const f of ['app_icon.xml', 'app_icon_round.xml']) {
    const x = fs.readFileSync(path.join(RES, 'mipmap-anydpi-v26', f), 'utf8');
    assert.match(x, /<background android:drawable="@android:color\/transparent" \/>/);
    assert.match(x, /<foreground android:drawable="@mipmap\/ic_launcher_fg" \/>/);
    assert.match(x, /<monochrome android:drawable="@drawable\/ic_launcher_monochrome" \/>/);
  }
  assert.ok(!fs.existsSync(path.join(RES, 'drawable/ic_launcher_bg.xml')), 'old red tile background is gone');
  assert.ok(!/icon_bg/.test(fs.readFileSync(path.join(RES, 'values/colors.xml'), 'utf8')));
  const man = fs.readFileSync(path.join(ROOT, 'app/src/main/AndroidManifest.xml'), 'utf8');
  assert.match(man, /android:icon="@mipmap\/app_icon"/);
  assert.match(man, /android:roundIcon="@mipmap\/app_icon_round"/);
});

test('v1.36 icon: every density, transparent corners, artwork inside the 66 dp safe zone', () => {
  for (const [d, k] of Object.entries(DENS)) {
    const fg = png(path.join(RES, `mipmap-${d}`, 'ic_launcher_fg.png'));
    assert.equal(fg.w, Math.round(108 * k), d);
    assert.equal(fg.h, fg.w);
    for (const [x, y] of [[0, 0], [fg.w - 1, 0], [0, fg.h - 1], [fg.w - 1, fg.h - 1], [Math.floor(fg.w / 2), 0]]) assert.equal(fg.alpha(x, y), 0, d + ' corner');
    const dp = fg.w / 108;
    assert.ok(maxRadius(fg, 127) / dp <= 33.5, d + ' opaque part within the 33 dp safe radius');
    assert.ok(maxRadius(fg, 5) / dp <= 36.5, d + ' shadow within the 72 dp visible circle');
    assert.ok(maxRadius(fg, 127) / dp >= 30, d + ' drawn large (fills the safe zone)');
    for (const name of ['app_icon.png', 'app_icon_round.png']) {
      const lg = png(path.join(RES, `mipmap-${d}`, name));
      assert.equal(lg.w, Math.round(48 * k), d + ' ' + name);
      assert.equal(lg.alpha(0, 0), 0, d + ' ' + name + ' transparent');
      assert.equal(lg.alpha(lg.w - 1, lg.h - 1), 0);
    }
  }
});

test('v1.36 icon: monochrome is the B silhouette in three facets, inside the safe zone', () => {
  const x = fs.readFileSync(path.join(RES, 'drawable/ic_launcher_monochrome.xml'), 'utf8');
  assert.match(x, /android:viewportWidth="108"/);
  const paths = [...x.matchAll(/pathData="([^"]+)"/g)].map((m) => m[1]);
  assert.equal(paths.length, 3);
  for (const p of paths) for (const m of p.matchAll(/([\d.]+),([\d.]+)/g)) {
    assert.ok(Math.hypot(+m[1] - 54, +m[2] - 54) <= 33.5, 'point ' + m[0] + ' outside the safe zone');
  }
});

// WCAG relative luminance contrast
function lum(c) { return [16, 8, 0].map((s) => ((c >> s) & 255) / 255).map((v) => (v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4)).reduce((t, v, i) => t + v * [0.2126, 0.7152, 0.0722][i], 0); }
function contrast(a, b) { const x = lum(a), y = lum(b); return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05); }
function token(u, name) { const m = u.match(new RegExp('\\b' + name + ' = 0x([0-9A-Fa-f]{8})')); assert.ok(m, name); return parseInt(m[1].slice(2), 16); }

test('v1.36 polish: dark-mode contrast of the tokens', () => {
  const u = read('Ui.java');
  const s1 = [token(u, 'SURFACE_1_DARK'), token(u, 'SURFACE_1_BLACK')], s2 = [token(u, 'SURFACE_2_DARK'), token(u, 'SURFACE_2_BLACK')],
    s3 = [token(u, 'SURFACE_3_DARK'), token(u, 'SURFACE_3_BLACK')], bg = [token(u, 'BG'), 0];
  for (const c of [token(u, 'ACCENT_HI'), token(u, 'DEFAULT_ACCENT'), token(u, 'ACCENT_LO'), token(u, 'ACCENT_PRESSED_HI'), token(u, 'ACCENT_PRESSED_LO')]) {
    assert.ok(contrast(0xFFFFFF, c) >= 4.5, 'white label on ' + c.toString(16));
  }
  for (const b of [...s1, ...s2, ...s3]) assert.ok(contrast(token(u, 'HINT'), b) >= 4.5, 'hint on ' + b.toString(16));
  for (const b of [...s1, ...s2, ...bg]) assert.ok(contrast(token(u, 'TEXT_TERTIARY'), b) >= 4.5, 'tertiary on ' + b.toString(16));
  for (const b of [...s1, ...s2, ...s3]) assert.ok(contrast(token(u, 'TEXT_2'), b) >= 4.5, 'secondary on ' + b.toString(16));
  for (const b of [...s2]) assert.ok(contrast(token(u, 'HANDLE'), b) >= 3, 'handle on ' + b.toString(16));
  // red ink is text only on sheets (surface 2) and the snack bar; on surface 3 it only tints icons / outlines
  for (const b of [...s1, ...s2, token(u, 'SNACK')]) assert.ok(contrast(token(u, 'ACCENT_INK'), b) >= 4.5, 'red ink text on ' + b.toString(16));
  for (const b of s3) assert.ok(contrast(token(u, 'ACCENT_INK'), b) >= 3, 'red ink icon on ' + b.toString(16));
});

test('v1.36 polish: brand-red fills are static gradients, a picked colour stays flat', () => {
  const u = read('Ui.java');
  const fill = u.slice(u.indexOf('public static GradientDrawable accentFill('), u.indexOf('public static GradientDrawable accentFillH('));
  assert.match(fill, /if \(fill != DEFAULT_ACCENT\) return round\(/);
  assert.doesNotMatch(fill, /Animator|Shader|invalidate/);
  assert.match(u.slice(u.indexOf('public static android.widget.Button filledButton'), u.indexOf('public static android.widget.Button textButton')), /accentFill\(c, dp\(c, 24\), true\)/);
  assert.match(read('Updater.java'), /Ui\.accentFillH\(a, dp\(a, 3\)\)/);
  assert.match(read('PlayerTools.java'), /Ui\.accentFill\(a, dp\(8\), false\)/);
});

test('v1.36 icon in the app: drawn bare (no black adaptive plate) in the update sheet and on the about page', () => {
  const u = read('Ui.java');
  const f = u.slice(u.indexOf('public static android.graphics.drawable.Drawable appIcon('), u.indexOf('/** Same red, left to right'));
  assert.match(f, /R\.mipmap\.ic_launcher_fg/);
  assert.match(f, /18f \/ 108f/);
  assert.match(read('Updater.java'), /ic\.setImageDrawable\(Ui\.appIcon\(a\)\)/);
  assert.match(read('SettingsPage.java'), /iv\.setImageDrawable\(Ui\.appIcon\(a\)\)/);
  assert.doesNotMatch(read('Updater.java') + read('SettingsPage.java'), /loadIcon\(/);
});

test('v1.36 polish: touch targets and alignment', () => {
  const m = read('MainActivity.java');
  const fs1 = m.slice(m.indexOf('b.setImageResource(R.drawable.ic_tune_white)'), m.indexOf('fsTools = b;'));
  assert.match(fs1, /new FrameLayout\.LayoutParams\(dp\(48\), dp\(48\)/);
  assert.match(fs1, /InsetDrawable/);
  const u = read('Ui.java');
  assert.match(u, /t\.setPadding\(dp\(c, 32\), dp\(c, 20\), dp\(c, 32\), dp\(c, 8\)\)/);   // group title = row text
  const s = read('SettingsPage.java');
  assert.match(s, /l\.setPadding\(dp\(16\), dp\(12\), dp\(16\), dp\(12\)\);/);
});

test('v1.36 polish: the page script still has no backdrop-filter, endless animation or filter on the video', () => {
  const js = fs.readFileSync(path.join(ROOT, 'app/src/main/assets/ytlite.js'), 'utf8');
  assert.doesNotMatch(js, /backdrop-filter/);
  assert.doesNotMatch(js, /animation[^;{}]*infinite/);
  assert.doesNotMatch(js, /video[^{}]*\{[^}]*filter\s*:/);
});
