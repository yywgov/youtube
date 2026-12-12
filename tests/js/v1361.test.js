'use strict';
// v1.36.1: no adaptive icon (ColorOS masked the transparent background layer black). v1.36.2 replaced that with a
// white adaptive background (v1362.test.js); the splash inset and the 1.36.1 changelog stay. Read as files.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('fs');
const path = require('path');

const ROOT = path.join(__dirname, '../..');
const RES = path.join(ROOT, 'app/src/main/res');
const SRC = path.join(ROOT, 'app/src/main');

function walk(dir, out = []) {
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    const p = path.join(dir, e.name);
    if (e.isDirectory()) walk(p, out); else out.push(p);
  }
  return out;
}

// v1.36.2 brought the adaptive icon back with a white background layer: the old 'no adaptive icon' test moved
// to v1362.test.js as the opposite rule.

test('v1.36.1 icon: Android 12+ splash insets the legacy PNG to the old safe-zone size', () => {
  const st = fs.readFileSync(path.join(RES, 'values-v31/styles.xml'), 'utf8');
  assert.match(st, /windowSplashScreenAnimatedIcon">@drawable\/splash_icon</);
  const x = fs.readFileSync(path.join(RES, 'drawable-v31/splash_icon.xml'), 'utf8');
  assert.match(x, /<inset /);
  assert.match(x, /android:drawable="@mipmap\/app_icon_bare"/);   // v1.36.2: the bare PNG, never the white plate
  const pct = +x.match(/android:inset="([\d.]+)%"/)[1];
  assert.ok(Math.abs(pct - ((108 - 48 * 81 / 61) / 2 / 108) * 100) < 0.2, 'inset ' + pct);
});

test('v1.36.1 changelog says the themed icon is gone', () => {
  const c = fs.readFileSync(path.join(ROOT, 'CHANGELOG.md'), 'utf8');
  const s = c.slice(c.indexOf('1.36.1'), c.indexOf('## v1.36.0'));
  assert.match(s, /主题图标/);
});
