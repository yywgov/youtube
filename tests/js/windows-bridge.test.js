'use strict';
// Windows app (windows/): its window.YTL bridge (windows/src/YiWei.Windows/web/bridge.js) runs in front of the
// same shared page script. The app replaces the two placeholders with JSON string literals of the config and
// the rules, then registers bridge + script as one document-start script.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const vm = require('vm');
const { JSDOM } = require('jsdom');
const { SRC, sleep } = require('./helpers');

const BRIDGE = fs.readFileSync(path.join(__dirname, '..', '..', 'windows', 'src', 'YiWei.Windows', 'web', 'bridge.js'), 'utf8');

async function loadWin(opts) {
  opts = opts || {};
  const dom = new JSDOM('<!doctype html><html><head></head><body></body></html>', {
    url: opts.url || 'https://m.youtube.com/', runScripts: 'outside-only', pretendToBeVisual: true
  });
  const w = dom.window;
  const posted = [];
  w.chrome = { webview: { postMessage: (m) => posted.push(JSON.parse(JSON.stringify(m))) } };
  w.HTMLMediaElement.prototype.pause = function () {};
  w.HTMLMediaElement.prototype.play = function () { return Promise.resolve(); };
  const cfg = Object.assign({ sponsorBlock: true, hideWatched: true, perfCss: true, appName: '一维视频' }, opts.cfg || {});
  const code = BRIDGE.split('__YTL_CONFIG__').join(JSON.stringify(JSON.stringify(cfg)))
    .split('__YTL_RULES__').join(JSON.stringify(JSON.stringify(opts.rules || {}))) + '\n;\n' + SRC;
  new vm.Script(code, { filename: 'windows-bridge+ytlite.js' }).runInContext(dom.getInternalVMContext());
  if (w.document.readyState === 'loading') await new Promise((r) => w.document.addEventListener('DOMContentLoaded', () => setTimeout(r, 0)));
  return { w, posted };
}

test('windows bridge: the shared script starts on it and reads the config', async () => {
  const { w } = await loadWin({ cfg: { amoled: false, nextSource: 'channel' } });
  assert.strictEqual(w.__ytl, true);
  assert.ok(w.ytl && typeof w.ytl.play === 'function');
  assert.strictEqual(JSON.parse(w.YTL.getConfig()).nextSource, 'channel');
  assert.strictEqual(w.ytl._.selfCheck(true).bridge, true);
});

test('windows bridge: calls reach the app as {m, a} messages', async () => {
  const { w, posted } = await loadWin();
  w.YTL.mediaState('playing', 1200, 1);
  w.YTL.fetchSegments('dQw4w9WgXcQ');
  w.YTL.log('t', 'x');
  const last = posted.slice(-3);
  assert.deepStrictEqual(last[0], { m: 'mediaState', a: ['playing', 1200, 1] });
  assert.deepStrictEqual(last[1], { m: 'fetchSegments', a: ['dQw4w9WgXcQ'] });
  assert.deepStrictEqual(last[2], { m: 'log', a: ['t', 'x'] });
});

test('windows bridge: phone-only methods are absent, so the script skips them (no moon button)', async () => {
  const { w } = await loadWin();
  ['openTools', 'setPortrait', 'setAtTop', 'showKeyboard'].forEach((m) => assert.strictEqual(typeof w.YTL[m], 'undefined', m));
  assert.strictEqual(w.YTL.isMetered(), false);
  assert.strictEqual(typeof w.YTL.isOnline(), 'boolean');
  await sleep(50);
  assert.strictEqual(w.document.getElementById('ytl-tools'), null);
});

test('windows bridge: remote rules handed over at start', async () => {
  const { w } = await loadWin({ rules: { schema: 1, version: 7, hide: ['.ytlw-test-rule'] } });
  assert.strictEqual(JSON.parse(w.YTL.getRemoteRules()).version, 7);
});

test('windows bridge: toasts are drawn in the page, static', async () => {
  const { w } = await loadWin();
  w.YTL.toast('已加入稍后观看');
  const t = w.document.getElementById('ytlw-toast');
  assert.ok(t);
  assert.strictEqual(t.textContent, '已加入稍后观看');
  assert.ok(!/transition|animation|backdrop/.test(t.style.cssText), 'no animation / blur (v1.35.1 rule)');
});

test('windows bridge: nothing on other sites', async () => {
  const { w } = await loadWin({ url: 'https://accounts.google.com/' });
  assert.strictEqual(w.YTL, undefined);
  assert.strictEqual(w.__ytl, undefined);
});
