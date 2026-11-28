'use strict';
// v1.29: new-since-last-refresh dots (NewPipe feed highlight) and the "signed out by itself" bar
const test = require('node:test');
const assert = require('node:assert/strict');
const { load } = require('./helpers');

function card(id, title) {
  return '<ytm-rich-item-renderer id="c' + id + '"><a href="/watch?v=' + id + '">x</a><h3>' + title + '</h3>' +
    '<span class="YtmBadgeAndBylineRendererItemByline">C · 1K views · 2 天前</span></ytm-rich-item-renderer>';
}
const IDS = ['aaaaaaaaaa1', 'aaaaaaaaaa2', 'aaaaaaaaaa3', 'aaaaaaaaaa4', 'aaaaaaaaaa5'];
const BODY = '<ytm-app>' + IDS.map((id, i) => card(id, 'T' + i)).join('') + '</ytm-app>';

test('v1.29 after a refresh, only cards that were not on the last refreshes get the new dot', async () => {
  const r = await load({ path: '/?ytlr=abc', body: BODY,
    before: (w) => w.localStorage.setItem('ytl_home_hist', JSON.stringify([['aaaaaaaaaa1', 'zzzzzzzzzz9'], ['aaaaaaaaaa2']])) });
  r.w.ytl._.domPass(true);
  const d = r.w.document;
  const marked = IDS.filter((id) => d.getElementById('c' + id).hasAttribute('data-ytl-new'));
  assert.deepEqual(marked, ['aaaaaaaaaa3', 'aaaaaaaaaa4', 'aaaaaaaaaa5']);
  assert.equal(d.getElementById('caaaaaaaaaa3').getAttribute('data-ytl-new'), 'aaaaaaaaaa3');
  const css = r.w.document.getElementById('ytl-css').textContent;
  assert.match(css, /html\[data-ytl-page="home"\] \[data-ytl-new\] h3::before\{[^}]*background:var\(--ytl-dot\)/);
  assert.ok(!/\[data-ytl-new\][^{]*\{[^}]*(animation|transition)/.test(css), 'no motion on the dot');
});

test('v1.29 no dots on a normal load, when nothing or everything is new, or with the count off', async () => {
  const hist = (w) => w.localStorage.setItem('ytl_home_hist', JSON.stringify([['aaaaaaaaaa1']]));
  const plain = await load({ path: '/', body: BODY, before: hist });
  plain.w.ytl._.domPass(true);
  assert.equal(plain.w.document.querySelectorAll('[data-ytl-new]').length, 0, 'not a refresh');
  const all = await load({ path: '/?ytlr=1', body: BODY, before: (w) => w.localStorage.setItem('ytl_home_hist', JSON.stringify([['zzzzzzzzzz9']])) });
  all.w.ytl._.domPass(true);
  assert.equal(all.w.document.querySelectorAll('[data-ytl-new]').length, 0, 'everything new: no dots');
  const none = await load({ path: '/?ytlr=1', body: BODY, before: (w) => w.localStorage.setItem('ytl_home_hist', JSON.stringify([IDS])) });
  none.w.ytl._.domPass(true);
  assert.equal(none.w.document.querySelectorAll('[data-ytl-new]').length, 0, 'nothing new');
  const off = await load({ path: '/?ytlr=1', body: BODY, cfg: { refreshCount: false }, before: hist });
  off.w.ytl._.domPass(true);
  assert.equal(off.w.document.querySelectorAll('[data-ytl-new]').length, 0, 'count off: dots off');
});

test('v1.29 a recycled card drops the dot of the video it showed before', async () => {
  const r = await load({ path: '/?ytlr=abc', body: BODY,
    before: (w) => w.localStorage.setItem('ytl_home_hist', JSON.stringify([['aaaaaaaaaa1']])) });
  r.w.ytl._.domPass(true);
  const c = r.w.document.getElementById('caaaaaaaaaa2');
  assert.ok(c.hasAttribute('data-ytl-new'));
  c.querySelector('a').setAttribute('href', '/watch?v=bbbbbbbbbb1');
  r.w.ytl._.filterCards([c]);
  assert.ok(!c.hasAttribute('data-ytl-new'));
});

function signedLoad(path, before) {
  const lost = [];
  return load({ path, before: (w) => { w.YTL.loginLost = () => lost.push(1); if (before) before(w); } }).then((env) => Object.assign(env, { lost }));
}

test('v1.29 signed in before, signed out now on home: one "signed out" call, re-armed by signing in', async () => {
  const env = await signedLoad('/', (w) => w.localStorage.setItem('ytl_was_in', '1'));
  const { w } = env;
  w.ytl._.loginLostCheck(false);
  w.ytl._.loginLostCheck(false);
  assert.equal(env.lost.length, 1, 'once per loss');
  assert.equal(w.localStorage.getItem('ytl_was_in'), '0');
  w.ytl._.loginLostCheck(true);
  assert.equal(w.localStorage.getItem('ytl_was_in'), '1');
  w.ytl._.loginLostCheck(false);
  assert.equal(env.lost.length, 2);
});

test('v1.29 never signed in, or signed out on a watch page: no call', async () => {
  const fresh = await signedLoad('/');
  fresh.w.ytl._.loginLostCheck(false);
  assert.equal(fresh.lost.length, 0, 'signed out from the start: the first-run hint covers it');
  const watch = await signedLoad('/watch?v=aaaaaaaaaa1', (w) => w.localStorage.setItem('ytl_was_in', '1'));
  watch.w.ytl._.loginLostCheck(false);
  assert.equal(watch.lost.length, 0);
  assert.equal(watch.w.localStorage.getItem('ytl_was_in'), '1', 'still armed for the next list page');
});

test('v1.29 the bridge method exists in Java', async () => {
  const fs = require('fs'), path = require('path');
  const src = fs.readFileSync(path.join(__dirname, '..', '..', 'app', 'src', 'main', 'java', 'com', 'google', 'android', 'youtube', 'pro', 'webview', 'WebAppInterface.java'), 'utf8');
  assert.match(src, /@JavascriptInterface\s+public void loginLost\(\)/);
});
