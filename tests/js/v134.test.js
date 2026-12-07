'use strict';
// v1.34: liquid glass look (html[data-ytl-glass]), the bottom-navigation lens and the spring easing
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('fs');
const path = require('path');
const { load } = require('./helpers');

const PIVOT = '<ytm-app><ytm-pivot-bar-renderer style="position:fixed;bottom:0;left:0;right:0">' +
  '<ytm-pivot-bar-item-renderer><div class="pivot-bar-item-tab pivot-w2w" aria-selected="true"></div></ytm-pivot-bar-item-renderer>' +
  '<ytm-pivot-bar-item-renderer><div class="pivot-bar-item-tab pivot-subs" aria-selected="false"></div></ytm-pivot-bar-item-renderer>' +
  '<ytm-pivot-bar-item-renderer><div class="pivot-bar-item-tab pivot-library" aria-selected="false"></div></ytm-pivot-bar-item-renderer>' +
  '</ytm-pivot-bar-renderer></ytm-app>';

/** jsdom has no layout: give each tab a box (90 px wide, side by side). */
function boxes(w) {
  const items = [...w.document.querySelectorAll('ytm-pivot-bar-item-renderer')];
  items.forEach((el, i) => { el.getBoundingClientRect = () => ({ left: i * 90, top: 700, width: 90, height: 48, right: i * 90 + 90, bottom: 748 }); });
  w.document.querySelector('ytm-pivot-bar-renderer').getBoundingClientRect = () => ({ left: 0, top: 700, width: 270, height: 48, right: 270, bottom: 748 });
  return items;
}

test('v1.34 glass: on by default, off with the simple setting (Java sends glass=false)', async () => {
  const on = await load({ path: '/', cfg: { glass: true } });
  assert.ok(on.w.document.documentElement.hasAttribute('data-ytl-glass'));
  const off = await load({ path: '/', cfg: { glass: false } });
  assert.ok(!off.w.document.documentElement.hasAttribute('data-ytl-glass'));
  // switching at run time (settings applied) adds / removes it
  off.w.ytl.cfg({ glass: true });
  assert.ok(off.w.document.documentElement.hasAttribute('data-ytl-glass'));
  off.w.ytl.cfg({ glass: false });
  assert.ok(!off.w.document.documentElement.hasAttribute('data-ytl-glass'));
});

test('v1.34 glass CSS: backdrop filters only behind html[data-ytl-glass], never on the video, light theme handled', async () => {
  const { w } = await load({ path: '/' });
  const css = w.document.getElementById('ytl-css').textContent;
  for (const m of css.matchAll(/([^{}]+)\{([^{}]*backdrop-filter[^{}]*)\}/g)) {
    const sels = m[1].split(',').map((s) => s.trim()).filter(Boolean);
    for (const s of sels) assert.ok(/^html\[data-ytl-glass\]/.test(s), 'backdrop filter outside glass: ' + s);
  }
  assert.ok(!/(^|[\s,>])video[^{,]*\{[^}]*(filter|backdrop)/.test(css), 'the video element is never filtered');
  assert.ok(/html:not\(\[dark\]\):not\(\[data-ytl-dark\]\)\{--ytl-g-bar:rgba\(255,255,255/.test(css), 'light glass tokens');
  assert.ok(/--ytl-spring:linear\(0,/.test(css), 'spring easing as linear()');
  // pure black still wins outside glass, glass outranks it inside (3 attribute selectors)
  assert.ok(css.includes('html[data-ytl-glass][data-ytl-glass][data-ytl-glass] ytm-pivot-bar-renderer{'));
});

test('v1.34 spring easing: starts at 0, overshoots once, settles at 1', async () => {
  const { w } = await load({ path: '/' });
  const s = w.ytl._.springLinear(0.55, 24);
  const pts = /^linear\((.*)\)$/.exec(s)[1].split(',').map(Number);
  assert.equal(pts.length, 25);
  assert.equal(pts[0], 0);
  assert.equal(pts[pts.length - 1], 1);
  const max = Math.max(...pts);
  assert.ok(max > 1.05 && max < 1.25, 'overshoot ' + max);
});

test('v1.34 lens: placed on the selected tab, travels to a tapped one, removed with glass off', async () => {
  const { w } = await load({ path: '/', body: PIVOT, cfg: { glass: true } });
  const items = boxes(w);
  w.ytl._.placeLens(true);
  const lens = w.document.getElementById('ytl-lens');
  assert.ok(lens, 'lens added');
  assert.equal(lens.parentNode.tagName, 'YTM-PIVOT-BAR-RENDERER');
  assert.equal(lens.style.width, '82px');
  assert.equal(lens.style.transform, 'translateX(4px)');
  assert.equal(lens.style.opacity, '1');
  // a tap moves it at once (before the page changes its own selection) and marks the swell
  w.ytl._.placeLens(true, items[2]);
  assert.equal(lens.style.transform, 'translateX(184px)');
  assert.ok(lens.hasAttribute('data-ytl-moving'));
  // nothing changed: no layout read, nothing moves
  let reads = 0;
  items[0].getBoundingClientRect = () => { reads++; return { left: 0, top: 700, width: 90, height: 48 }; };
  w.ytl._.placeLens(false);
  w.ytl._.placeLens(false);
  assert.ok(reads <= 1, 'layout read only once per change');
  w.ytl.cfg({ glass: false });
  w.ytl._.placeLens(false);
  assert.equal(w.document.getElementById('ytl-lens'), null);
});

test('v1.34 lens: page-type fallback when YouTube marks no tab, none on a watch page', async () => {
  const body = PIVOT.replace(/ aria-selected="(true|false)"/g, '');
  const home = await load({ path: '/', body });
  assert.equal(home.w.ytl._.pivotIndex(home.w.document.querySelectorAll('ytm-pivot-bar-item-renderer')), 0);
  const subs = await load({ path: '/feed/subscriptions', body });
  assert.equal(subs.w.ytl._.pivotIndex(subs.w.document.querySelectorAll('ytm-pivot-bar-item-renderer')), 1);
  const watch = await load({ path: '/watch?v=abcdefghijk', body });
  assert.equal(watch.w.ytl._.pivotIndex(watch.w.document.querySelectorAll('ytm-pivot-bar-item-renderer')), -1);
});

test('v1.34 contract: the glass setting key, its row and its native pieces exist', async () => {
  const J = path.join(__dirname, '..', '..', 'app', 'src', 'main', 'java', 'com', 'google', 'android', 'youtube', 'pro');
  const prefs = fs.readFileSync(path.join(J, 'Prefs.java'), 'utf8');
  const glass = fs.readFileSync(path.join(J, 'Glass.java'), 'utf8');
  const settings = fs.readFileSync(path.join(J, 'SettingsPage.java'), 'utf8');
  assert.ok(/GLASS_UI = "glassUi"/.test(prefs));
  assert.ok(/on\(c, GLASS_UI\) && !animationsOff\(c\) && !powerSaving\(c\)/.test(prefs), 'glass falls back with no animations / battery saver');
  assert.ok(settings.includes('dyn("界面效果"') && settings.includes('"液态玻璃（默认）", "简洁"'));
  // real blur only through the window manager on Android 12+, AGSL only on 13+, each behind its version check
  assert.ok(/SDK_INT < 31\) return false;[\s\S]*isCrossWindowBlurEnabled/.test(glass));
  assert.ok(/SDK_INT < 33\) return null;[\s\S]*new android\.graphics\.RuntimeShader/.test(glass));
});
