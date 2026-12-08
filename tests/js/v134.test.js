'use strict';
// v1.34: liquid glass look (html[data-ytl-glass]); the page lens and spring easing were removed in v1.35.1
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('fs');
const path = require('path');
const { load } = require('./helpers');

test('v1.34 glass: attribute follows cfg.glass (Java sends the effective value)', async () => {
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

test('v1.34 contract: the glass setting key, its row and its native pieces exist', async () => {
  const J = path.join(__dirname, '..', '..', 'app', 'src', 'main', 'java', 'com', 'google', 'android', 'youtube', 'pro');
  const prefs = fs.readFileSync(path.join(J, 'Prefs.java'), 'utf8');
  const glass = fs.readFileSync(path.join(J, 'Glass.java'), 'utf8');
  const settings = fs.readFileSync(path.join(J, 'SettingsPage.java'), 'utf8');
  assert.ok(/GLASS_UI = "glassUi"/.test(prefs));
  assert.ok(/on\(c, GLASS_UI\) && !animationsOff\(c\) && !powerSaving\(c\)/.test(prefs), 'glass falls back with no animations / battery saver');
  assert.ok(settings.includes('dyn("界面效果"') && settings.includes('"液态玻璃", "简洁（默认）"'));
  // real blur only through the window manager on Android 12+, AGSL only on 13+, each behind its version check
  assert.ok(/SDK_INT < 31\) return false;[\s\S]*isCrossWindowBlurEnabled/.test(glass));
  assert.ok(/SDK_INT < 33\) return null;[\s\S]*new android\.graphics\.RuntimeShader/.test(glass));
});
