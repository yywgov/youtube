'use strict';
// v1.35.1 performance hotfix: the page never blurs or animates for liquid glass; simple is the default
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('fs');
const path = require('path');
const { load } = require('./helpers');

test('v1.35.1: no backdrop-filter, no will-change, no lens, no spring anywhere in the page stylesheet', async () => {
  for (const glass of [true, false]) {
    const { w } = await load({ path: '/', cfg: { glass } });
    const css = w.document.getElementById('ytl-css').textContent;
    assert.ok(!/backdrop-filter/.test(css), 'backdrop-filter is gone');
    assert.ok(!/will-change/.test(css), 'no will-change layers');
    assert.ok(!/ytl-lens|--ytl-spring|linear\(0,/.test(css), 'no lens / spring easing');
    assert.ok(!/blur\(/.test(css), 'no blur at all');
    assert.equal(w.document.getElementById('ytl-lens'), null);
  }
});

test('v1.35.1: glass rules on the bars and player buttons are flat (no shadow, no transition, no transform)', async () => {
  const { w } = await load({ path: '/', cfg: { glass: true } });
  const css = w.document.getElementById('ytl-css').textContent;
  for (const m of css.matchAll(/([^{}]+)\{([^{}]*)\}/g)) {
    if (!m[1].includes('data-ytl-glass')) continue;
    assert.ok(!/transition|animation|transform|scale:|filter/.test(m[2]), 'glass rule animates/filters: ' + m[1].slice(0, 80));
    if (/player-control|icon-button/.test(m[1])) assert.ok(!/box-shadow/.test(m[2]), 'player buttons have no shadow');
  }
  assert.ok(css.includes('html[data-ytl-glass][data-ytl-glass][data-ytl-glass] ytm-pivot-bar-renderer{background:var(--ytl-g-bar)'));
  // the video element and its player containers are never filtered or transformed by us
  assert.ok(!/(^|[\s,>])(video|\.html5-video-player|\.html5-video-container)[^{,]*\{[^}]*(filter|transform|will-change)/.test(css));
});

test('v1.35.1: page defaults to simple; the glass hooks that ran per pointer move are gone', async () => {
  const { w } = await load({ path: '/' });
  assert.ok(!w.document.documentElement.hasAttribute('data-ytl-glass'));
  assert.equal(w.ytl._.placeLens, undefined);
  assert.equal(w.ytl._.glassDown, undefined);
  const src = fs.readFileSync(path.join(__dirname, '..', '..', 'app', 'src', 'main', 'assets', 'ytlite.js'), 'utf8');
  assert.ok(!/backdrop-filter|ytl-lens|glassPaint/.test(src));
});

test('v1.35.1 contract: simple by default, schema 4 resets the choice, video path untouched', () => {
  const J = path.join(__dirname, '..', '..', 'app', 'src', 'main', 'java', 'com', 'google', 'android', 'youtube', 'pro');
  const model = fs.readFileSync(path.join(J, 'PrefsModel.java'), 'utf8');
  assert.match(model, /SCHEMA = 4;/);
  assert.match(model, /case Prefs\.GLASS_UI:[^\n]*\n\s*return false;/);
  assert.match(model, /from < 4\)[\s\S]{0,400}s\.remove\(Prefs\.GLASS_UI\)/);
  const main = fs.readFileSync(path.join(J, 'MainActivity.java'), 'utf8');
  assert.ok(!/setLayerType/.test(main), 'WebView keeps the default layer type');
  // window blur only lives in sheet / dialog code, never on the main window
  assert.ok(!/blurBehind|setBlurBehindRadius|FLAG_BLUR_BEHIND/.test(main));
});
