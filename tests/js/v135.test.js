'use strict';
// v1.35: liquid glass hardening contracts (Java side, read as text: jsdom cannot run Android code)
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('fs');
const path = require('path');

const SRC = path.join(__dirname, '../../app/src/main/java/com/google/android/youtube/pro');
const read = (f) => fs.readFileSync(path.join(SRC, f), 'utf8');

test('v1.35 blur ramp: queued steps are voided by a newer ramp and by dismiss', () => {
  const g = read('Glass.java');
  assert.match(g, /final int gen = cancelBlur\(w\);/);
  assert.match(g, /if \(rampGen\(w\) == gen\) blurBehind\(w, px\)/);
  const u = read('Ui.java');
  const really = u.slice(u.indexOf('private void reallyDismiss()'));
  assert.match(really.slice(0, 400), /Glass\.cancelBlur\(getWindow\(\)\)/);
  assert.match(really.slice(0, 400), /Glass\.unwatchBlur\(getContext\(\), blurWatch\)/);
});

test('v1.35 blur watch: API 31 guarded, every add has a remove', () => {
  const g = read('Glass.java');
  const watch = g.slice(g.indexOf('public static Object watchBlur'), g.indexOf('public static void unwatchBlur'));
  assert.match(watch, /SDK_INT < 31\) return null/);
  const unwatch = g.slice(g.indexOf('public static void unwatchBlur'));
  assert.match(unwatch.slice(0, 400), /SDK_INT < 31\) return/);
  const u = read('Ui.java');
  assert.equal((u.match(/Glass\.watchBlur\(/g) || []).length, (u.match(/Glass\.unwatchBlur\(/g) || []).length);
});

test('v1.35 resume: a changed "remove animations" / glass state is pushed to the page', () => {
  const m = read('MainActivity.java');
  const res = m.slice(m.indexOf('protected void onResume()'), m.indexOf('private String lastLook;'));
  assert.match(res, /Prefs\.glassOn\(this\) \+ "\|" \+ Prefs\.animationsOff\(this\)/);
  assert.match(res, /js\("ytl\.cfg\(" \+ Prefs\.jsConfig\(this\) \+ "\)"\)/);
});

test('v1.35 knob: no new shader per frame while it swells', () => {
  const g = read('Glass.java');
  const draw = g.slice(g.indexOf('public static final class Knob'), g.indexOf('public static final class Track'));
  assert.doesNotMatch(draw, /hi\.setShader\(new /);
});
