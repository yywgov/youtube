'use strict';
// v1.37 "click to play" speed:
//  - request side: the player request (/youtubei/v1/player body, get_watch's playerRequest) asks for an ad-free
//    player through its params field, set while the page serialises the body (JSON.stringify), so the reply has no
//    ad slots and the video server has no ad-slot backoff to hold the first media bytes for (the 4–24 s black player);
//  - fetch replies the script rewrites are handed over at header time and renamed while they stream (get_watch
//    sends the small player response before the big watch-next part; waiting for the whole text held the player).
const test = require('node:test');
const assert = require('node:assert/strict');
const { load, sleep } = require('./helpers');

function playerBody(extra) {
  return Object.assign({
    context: { client: { clientName: 'MWEB', clientVersion: '2.20261215.00.00' } },
    videoId: 'dQw4w9WgXcQ',
    playbackContext: { contentPlaybackContext: { html5Preference: 'HTML5_PREF_WANTS' } },
    params: 'ygULQ2V2eFp2U0pM'
  }, extra || {});
}

test('v1.37 request side: a player request body gets the ad-free params when the page serialises it', async () => {
  const { w } = await load();
  const t = w.ytl._;
  assert.equal(t.playerParams(), t.NOAD_PARAMS);
  assert.match(t.NOAD_PARAMS, /^[A-Za-z0-9_-]+$/);
  const out = JSON.parse(w.JSON.stringify(playerBody()));
  assert.equal(out.params, t.NOAD_PARAMS);
  assert.equal(out.videoId, 'dQw4w9WgXcQ');
  assert.deepEqual(out.playbackContext, playerBody().playbackContext);
  // get_watch: { playerRequest: {...}, watchNextRequest: {...} }
  // get_watch (what m.youtube.com sends for a tap): the innertube context sits on the outer body only
  const inner = playerBody(); delete inner.context;
  const gw = JSON.parse(w.JSON.stringify({ context: playerBody().context, playerRequest: inner, watchNextRequest: { videoId: 'dQw4w9WgXcQ', params: 'keep' } }));
  assert.equal(gw.playerRequest.params, t.NOAD_PARAMS);
  assert.equal(gw.watchNextRequest.params, 'keep');
  assert.ok(t.reqStats().set >= 2);
});

test('v1.37 request side: anything that is not a player request is serialised untouched', async () => {
  const { w } = await load();
  const cases = [
    { params: 'x', videoId: 'a' },                                   // no playbackContext
    { videoId: 'a', playbackContext: {}, params: 'x' },              // no innertube context
    { browseId: 'FEwhat_to_watch', params: 'x', context: {} },
    [1, 2, { playbackContext: 1 }], 'text', 42, null
  ];
  for (const c of cases) assert.equal(w.JSON.stringify(c), JSON.stringify(c));
  // replacer / indent arguments still reach the real JSON.stringify
  assert.equal(w.JSON.stringify({ a: 1, b: 2 }, ['a'], 1), JSON.stringify({ a: 1, b: 2 }, ['a'], 1));
  assert.equal(w.JSON.stringify.__ytl, true);
});

test('v1.37 request side: remote rules can replace the value or turn it off; bad values are ignored', async () => {
  // v1.38: the key is noAdParams; the 1.37.0 key playerParams (kept "" in the rules for 1.37.0) is ignored
  let r = await load({ remote: { schema: 1, version: 9, hide: [], noAdParams: '' } });
  assert.equal(r.w.ytl._.playerParams(), '');
  assert.equal(JSON.parse(r.w.JSON.stringify(playerBody())).params, 'ygULQ2V2eFp2U0pM');
  r = await load({ remote: { schema: 1, version: 9, hide: [], noAdParams: 'eAFgAQ' } });
  assert.equal(JSON.parse(r.w.JSON.stringify(playerBody())).params, 'eAFgAQ');
  r = await load({ remote: { schema: 1, version: 9, hide: [], noAdParams: 'bad value"}' } });
  assert.equal(r.w.ytl._.playerParams(), r.w.ytl._.NOAD_PARAMS);
  r = await load({ remote: { schema: 1, version: 9, hide: [], playerParams: '' } });
  assert.equal(r.w.ytl._.playerParams(), r.w.ytl._.NOAD_PARAMS);
});

test('v1.37 stream rename: any chunking gives the same text as renaming the whole reply', async () => {
  const { w } = await load();
  const t = w.ytl._;
  const text = '[{"playerResponse":{"adSlots":[1],"playerAds":[2],"x":"adSlots"}},' +
    '{"response":{"adPlacements":[{"adBreakHeartbeatParams":"q"}],"y":"\\"adSlots\\""}}]';
  const want = t.stripText(text);
  assert.notEqual(want, text);
  assert.match(want, /"adSlots_ytl"/);
  for (let size = 1; size <= 17; size++) {
    let carry = '', out = '';
    for (let i = 0; i < text.length; i += size) {
      const r = t.renameChunk(carry + text.slice(i, i + size), false);
      out += r.out; carry = r.rest;
    }
    out += t.renameChunk(carry, true).out;
    assert.equal(out, want, 'chunk size ' + size);
  }
  // nothing to rename: the text goes out unchanged, only the last few characters wait for the next chunk
  const r = t.renameChunk('{"videoDetails":{"title":"abc"}}', false);
  assert.equal(r.out + r.rest, '{"videoDetails":{"title":"abc"}}');
  assert.ok(r.rest.length < 30);
});

test('v1.37 fetch: a get_watch reply is handed over before its body has finished, renamed as it streams', async () => {
  const enc = new TextEncoder();
  let release;
  const gate = new Promise((r) => { release = r; });
  const parts = ['[{"playerResponse":{"playabilityStatus":{"status":"OK"},"adSl', 'ots":[1]}},', '{"response":{"contents":"big"}}]'];
  const { w } = await load({
    before(win) {
      Object.assign(win, { Response, Headers, TransformStream, TextEncoder, TextDecoder, ReadableStream });
      win.fetch = function () {
        const body = new ReadableStream({
          async start(ctl) {
            ctl.enqueue(enc.encode(parts[0]));
            ctl.enqueue(enc.encode(parts[1]));
            await gate;                      // the watch-next part is still on its way
            ctl.enqueue(enc.encode(parts[2]));
            ctl.close();
          }
        });
        const res = new Response(body, { status: 200, headers: { 'content-type': 'application/json', 'content-length': '999' } });
        Object.defineProperty(res, 'url', { value: 'https://m.youtube.com/youtubei/v1/get_watch?prettyPrint=false' });
        return Promise.resolve(res);
      };
    }
  });
  const res = await Promise.race([w.fetch('/youtubei/v1/get_watch?prettyPrint=false', { method: 'POST' }), sleep(500).then(() => null)]);
  assert.ok(res, 'fetch resolved while the body was still streaming');
  assert.equal(res.url, 'https://m.youtube.com/youtubei/v1/get_watch?prettyPrint=false');
  assert.equal(res.headers.get('content-length'), null);
  const reader = res.body.getReader();
  const dec = new TextDecoder();
  let first = '';
  while (!/\}\},/.test(first)) { const c = await reader.read(); first += dec.decode(c.value, { stream: true }); }
  assert.match(first, /"adSlots_ytl":\[1\]/);           // the player part is out (and clean) before the rest exists
  release();
  let rest = '';
  for (;;) { const c = await reader.read(); if (c.done) break; rest += dec.decode(c.value, { stream: true }); }
  assert.equal(first + rest, parts.join('').replace('"adSlots"', '"adSlots_ytl"'));
});

test('v1.37 request side: the page script and the native watch-page fetch use the same built-in value', () => {
  const fs = require('fs');
  const path = require('path');
  const root = path.join(__dirname, '../..');
  const js = fs.readFileSync(path.join(root, 'src/js/07-ad-removal.js'), 'utf8').match(/var NOAD_PARAMS = '([^']+)'/)[1];
  const java = fs.readFileSync(path.join(root, 'app/src/main/java/com/google/android/youtube/pro/Logic.java'), 'utf8')
    .match(/NOAD_PARAMS = "([^"]+)"/)[1];
  assert.equal(js, java);
  const wpf = fs.readFileSync(path.join(root, 'app/src/main/java/com/google/android/youtube/pro/webview/WatchPageFilter.java'), 'utf8');
  assert.match(wpf, /Logic\.watchFetchUrl\(url, playerParams\)/);  // v1.38: also picks the rename keys
  const rr = fs.readFileSync(path.join(root, 'app/src/main/java/com/google/android/youtube/pro/RemoteRules.java'), 'utf8');
  assert.match(rr, /applyPlayerParams\(s\)/);
  assert.match(rr, /applyPlayerParams\(body\)/);
});
