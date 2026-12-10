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

const WEB = path.join(__dirname, '..', '..', 'windows', 'src', 'YiWei.Windows', 'web');
const BRIDGE = fs.readFileSync(path.join(WEB, 'bridge.js'), 'utf8');
const DESKTOP_CSS = fs.readFileSync(path.join(WEB, 'desktop.css'), 'utf8');

async function loadWin(opts) {
  opts = opts || {};
  const dom = new JSDOM(opts.html || '<!doctype html><html><head></head><body></body></html>', {
    url: opts.url || 'https://m.youtube.com/', runScripts: 'outside-only', pretendToBeVisual: true
  });
  const w = dom.window;
  const posted = [];
  w.chrome = { webview: { postMessage: (m) => posted.push(JSON.parse(JSON.stringify(m))) } };
  w.HTMLMediaElement.prototype.pause = function () {};
  w.HTMLMediaElement.prototype.play = function () { return Promise.resolve(); };
  const cfg = Object.assign({ sponsorBlock: true, hideWatched: true, perfCss: true, appName: '一维视频' }, opts.cfg || {});
  const code = BRIDGE.split('__YTL_CONFIG__').join(JSON.stringify(JSON.stringify(cfg)))
    .split('__YTL_RULES__').join(JSON.stringify(JSON.stringify(opts.rules || {})))
    .split('__YTLW_DESKTOP_CSS__').join(JSON.stringify(DESKTOP_CSS)) + '\n;\n' + SRC;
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

// ---------- win-v1.0.2: desktop parts ----------

const CARD = '<ytm-rich-grid-renderer><div class="rich-grid-renderer-contents"><ytm-rich-item-renderer><ytm-media-item>' +
  '<a href="/watch?v=dQw4w9WgXcQ"><h3 class="media-item-headline">Never Gonna Give You Up</h3></a>' +
  '<div class="media-item-metadata"><a href="/@RickAstleyYT">Rick Astley</a></div><ytm-menu-renderer><button>⋮</button></ytm-menu-renderer>' +
  '</ytm-media-item></ytm-rich-item-renderer></div></ytm-rich-grid-renderer>';

function key(w, k, extra) {
  const e = new w.KeyboardEvent('keydown', Object.assign({ key: k, bubbles: true, cancelable: true }, extra || {}));
  (extra && extra.target ? extra.target : w.document.body).dispatchEvent(e);
  return e;
}

test('windows desktop: the desktop stylesheet is in the page and the bridge says desktop', async () => {
  const { w } = await loadWin();
  const st = w.document.getElementById('ytlw-desktop');
  assert.ok(st, 'desktop.css injected');
  assert.ok(/grid-template-columns/.test(st.textContent));
  assert.ok(!/backdrop-filter\s*:\s*blur/.test(st.textContent), 'never blurs');
  assert.strictEqual(w.YTL.desktop, true);
});

test('windows desktop: right click on a video card opens the quick menu (same as a long press)', async () => {
  const { w, posted } = await loadWin({ html: '<!doctype html><html><head></head><body><ytm-app>' + CARD + '</ytm-app></body></html>' });
  await sleep(30);
  const h = w.document.querySelector('.media-item-headline');
  const ev = new w.MouseEvent('contextmenu', { bubbles: true, cancelable: true, button: 2 });
  h.dispatchEvent(ev);
  const m = posted.filter((p) => p.m === 'cardMenu');
  assert.strictEqual(m.length, 1);
  assert.strictEqual(JSON.parse(m[0].a[0]).id, 'dQw4w9WgXcQ');
  assert.strictEqual(ev.defaultPrevented, true, 'no browser menu on a card');
  // elsewhere the page keeps its own menu
  const ev2 = new w.MouseEvent('contextmenu', { bubbles: true, cancelable: true, button: 2 });
  w.document.body.dispatchEvent(ev2);
  assert.strictEqual(ev2.defaultPrevented, false);
  assert.strictEqual(posted.filter((p) => p.m === 'cardMenu').length, 1);
});

test('windows desktop: right click does nothing when the card menu is switched off', async () => {
  const { w, posted } = await loadWin({ cfg: { longPress: false }, html: '<!doctype html><html><head></head><body><ytm-app>' + CARD + '</ytm-app></body></html>' });
  await sleep(30);
  const ev = new w.MouseEvent('contextmenu', { bubbles: true, cancelable: true, button: 2 });
  w.document.querySelector('.media-item-headline').dispatchEvent(ev);
  assert.strictEqual(posted.filter((p) => p.m === 'cardMenu').length, 0);
  assert.strictEqual(ev.defaultPrevented, false);
});

test('windows desktop: player keys on a watch page (K / Space, J / L, M, F) and never while typing', async () => {
  const { w } = await loadWin({ url: 'https://m.youtube.com/watch?v=dQw4w9WgXcQ',
    html: '<!doctype html><html><head></head><body><ytm-app><div id="player-container-id"><video></video></div><input id="q"></ytm-app></body></html>' });
  const v = w.document.querySelector('video');
  let paused = true;
  Object.defineProperty(v, 'paused', { get: () => paused, configurable: true });
  Object.defineProperty(v, 'duration', { get: () => 300, configurable: true });
  w.HTMLMediaElement.prototype.play = function () { paused = false; return Promise.resolve(); };
  w.HTMLMediaElement.prototype.pause = function () { paused = true; };
  const calls = [];
  w.ytl.seekBy = (s) => calls.push(s);
  assert.ok(key(w, 'k').defaultPrevented);
  assert.strictEqual(paused, false);
  key(w, ' ');
  assert.strictEqual(paused, true);
  key(w, 'K');
  assert.strictEqual(paused, false);
  key(w, 'j'); key(w, 'l');
  assert.deepStrictEqual(calls, [-10, 10]);
  assert.strictEqual(v.muted, false);
  key(w, 'm');
  assert.strictEqual(v.muted, true);
  // typing in the search box: nothing happens, the letter goes in
  const e = key(w, 'm', { target: w.document.getElementById('q') });
  assert.strictEqual(v.muted, true);
  assert.strictEqual(e.defaultPrevented, false);
  // with Ctrl / Alt: not a player key
  key(w, 'k', { ctrlKey: true });
  assert.strictEqual(paused, false);
  // F asks for fullscreen on the player box
  let asked = null;
  w.Element.prototype.requestFullscreen = function () { asked = this; return Promise.resolve(); };
  key(w, 'f');
  assert.strictEqual(asked && asked.id, 'player-container-id');
});

test('windows desktop: player keys leave other pages alone', async () => {
  const { w } = await loadWin({ url: 'https://m.youtube.com/', html: '<!doctype html><html><head></head><body><video></video></body></html>' });
  const e = key(w, ' ');
  assert.strictEqual(e.defaultPrevented, false, 'Space scrolls the home page as usual');
});

test('windows desktop: Esc, Ctrl + L and the mouse side buttons go to the app', async () => {
  const { w, posted } = await loadWin();
  key(w, 'Escape');
  assert.deepStrictEqual(posted.slice(-1)[0], { m: 'escape', a: [] });
  const e = key(w, 'l', { ctrlKey: true });
  assert.strictEqual(e.defaultPrevented, true);
  assert.deepStrictEqual(posted.slice(-1)[0], { m: 'pasteLink', a: [] });
  const down = new w.MouseEvent('mousedown', { bubbles: true, cancelable: true, button: 3 });
  w.document.body.dispatchEvent(down);
  assert.strictEqual(down.defaultPrevented, true);
  w.document.body.dispatchEvent(new w.MouseEvent('mouseup', { bubbles: true, cancelable: true, button: 3 }));
  w.document.body.dispatchEvent(new w.MouseEvent('mouseup', { bubbles: true, cancelable: true, button: 4 }));
  const nav = posted.filter((p) => p.m === 'navBack' || p.m === 'navForward').map((p) => p.m);
  assert.deepStrictEqual(nav, ['navBack', 'navForward'], 'once each, on release');
  // left button untouched
  const left = new w.MouseEvent('mousedown', { bubbles: true, cancelable: true, button: 0 });
  w.document.body.dispatchEvent(left);
  assert.strictEqual(left.defaultPrevented, false);
});

test('android (no desktop flag on its bridge): a right click / the WebView long-press menu event opens nothing new', async () => {
  const { load } = require('./helpers');
  const { w, calls } = await load({ path: '/', body: CARD });
  await sleep(30);
  const ev = new w.MouseEvent('contextmenu', { bubbles: true, cancelable: true, button: 2 });
  w.document.querySelector('.media-item-headline').dispatchEvent(ev);
  assert.strictEqual(calls.filter((c) => c[0] === 'cardMenu').length, 0, 'Android keeps its long press only');
  assert.strictEqual(ev.defaultPrevented, false);
});

test('windows bridge: a setting value with a comment end inside does not break the bridge', async () => {
  const { w } = await loadWin({ cfg: { blockWords: ['*/', '"); alert(1); ("', '</script>'] } });
  assert.strictEqual(w.__ytl, true);
  assert.deepStrictEqual(JSON.parse(w.YTL.getConfig()).blockWords, ['*/', '"); alert(1); ("', '</script>']);
  ['__YTL_CONFIG__', '__YTL_RULES__', '__YTLW_DESKTOP_CSS__'].forEach((p) => assert.strictEqual(BRIDGE.split(p).length, 2, p + ' exactly once'));
});
