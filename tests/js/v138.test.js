'use strict';
// v1.38 "sound gone in the middle of a video":
//  - YouTube answers the ad-free params (eAFgAQ, v1.37) with playerConfig.audioConfig.muteOnStart: true (the context
//    of its muted feed previews). The flag is removed from the replies of the videos whose request we changed, and
//    from the page's own first player response (watch HTML fetched with pp=); feed previews ("YAHI…") are left alone;
//  - sound guard: a muted main video on the watch page is unmuted through the player and the element (on 'playing'
//    and on 'volumechange'), never during an ad, never after a touch (the user's mute), at most 6 times per video;
//  - remote rules: from 1.38 the key is noAdParams; "playerParams" stays "" in the rules for 1.37.0.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('fs');
const path = require('path');
const { load, fakeMedia, fire } = require('./helpers');

const ROOT = path.join(__dirname, '..', '..');
const VID = 'abcdefghijk';
const WATCH = '/watch?v=' + VID;
const PLAYER_HTML = '<ytm-app><div id="movie_player" class="html5-video-player"><video class="video-stream"></video></div></ytm-app>';

function pr(id, mute) {
  return {
    responseContext: { a: 1 }, playabilityStatus: { status: 'OK' },
    streamingData: { adaptiveFormats: [{ itag: 140, mimeType: 'audio/mp4' }] },
    videoDetails: { videoId: id, lengthSeconds: '600' },
    playerConfig: { audioConfig: Object.assign({ loudnessDb: -3 }, mute ? { muteOnStart: true } : {}) }
  };
}
function body(id, params) {
  return { context: { client: { clientName: 'MWEB' } }, videoId: id, playbackContext: { contentPlaybackContext: {} }, params };
}

test('v1.38: muteOnStart is removed from the reply of a video asked for ad-free, kept elsewhere', async () => {
  const { w } = await load();
  const t = w.ytl._;
  // the page serialises the request: ours now
  assert.equal(JSON.parse(w.JSON.stringify(body('vidA1234567', 'ygU'))).params, t.NOAD_PARAMS);
  const a = w.JSON.parse(JSON.stringify(pr('vidA1234567', true)));
  assert.equal('muteOnStart' in a.playerConfig.audioConfig, false);
  assert.equal(a.playerConfig.audioConfig.loudnessDb, -3, 'the rest of audioConfig stays');
  // a video we never asked for (a preview, another tab's data): its flag stays
  const b = w.JSON.parse(JSON.stringify(pr('other123456', true)));
  assert.equal(b.playerConfig.audioConfig.muteOnStart, true);
  assert.ok(t.reqStats().unmuteStart >= 1);
});

test('v1.38: get_watch (playerRequest) and the streamed/Response.json path lose the flag too', async () => {
  const { w } = await load();
  const inner = body('vidB1234567', 'x'); delete inner.context;
  w.JSON.stringify({ context: { client: {} }, playerRequest: inner, watchNextRequest: { videoId: 'vidB1234567' } });
  const r = w.JSON.parse(JSON.stringify([{ page: 'watch', pad: 'x'.repeat(150) }, { playerResponse: pr('vidB1234567', true) }]));
  assert.equal('muteOnStart' in r[1].playerResponse.playerConfig.audioConfig, false);
  // prefetched player response inside get_watch / resolve_url
  const pf = w.JSON.parse(JSON.stringify({ responseContext: {}, endpoint: { watchEndpoint: { unserializedPrefetchData: { playerResponse: pr('vidB1234567', true) } } } }));
  assert.equal('muteOnStart' in pf.endpoint.watchEndpoint.unserializedPrefetchData.playerResponse.playerConfig.audioConfig, false);
});

test('v1.38: YouTube feed previews (YAHI params) keep their params and their muted start', async () => {
  const { w } = await load();
  const t = w.ytl._;
  const out = JSON.parse(w.JSON.stringify(body('prev1234567', 'YAHIAQE%3D')));
  assert.equal(out.params, 'YAHIAQE%3D');
  assert.ok(t.reqStats().preview >= 1);
  const r = w.JSON.parse(JSON.stringify(pr('prev1234567', true)));
  assert.equal(r.playerConfig.audioConfig.muteOnStart, true);
});

test('v1.38: the page\'s own first player response (watch HTML) loses the flag; with the request side off nothing is noted', async () => {
  let r = await load({ path: WATCH });
  r.w.ytInitialPlayerResponse = pr(VID, true);
  assert.equal('muteOnStart' in r.w.ytInitialPlayerResponse.playerConfig.audioConfig, false);
  // after the first response, a later parse of an unknown video keeps it
  assert.equal(r.w.JSON.parse(JSON.stringify(pr('zzz12345678', true))).playerConfig.audioConfig.muteOnStart, true);
  // request side off (noAdParams ""): requests untouched, not noted, the flag (if any) stays
  r = await load({ remote: { schema: 1, version: 9, hide: [], noAdParams: '' } });
  assert.equal(JSON.parse(r.w.JSON.stringify(body('offA1234567', 'p'))).params, 'p');
  assert.equal(r.w.JSON.parse(JSON.stringify(pr('offA1234567', true))).playerConfig.audioConfig.muteOnStart, true);
});

async function watchEnv() {
  const env = await load({ path: WATCH, body: PLAYER_HTML });
  const { w } = env;
  let now = 5000000;
  w.Date.now = () => now;
  env.tick = (ms) => { now += ms; };
  env.v = w.document.querySelector('video');
  env.p = w.document.getElementById('movie_player');
  let pMuted = false;
  env.p.isMuted = () => pMuted;
  env.p.unMute = () => { pMuted = false; env.unMutes = (env.unMutes || 0) + 1; };
  env.setPlayerMuted = (x) => { pMuted = x; };
  env.playerMuted = () => pMuted;
  env.tick(10000);   // no recent touch
  return env;
}

test('v1.38 sound guard: muted in the middle of playback is undone through the player and the element', async () => {
  const env = await watchEnv();
  const { w, v } = env;
  const st = fakeMedia(v, { duration: 600, currentTime: 120 });
  fire(w, v, 'playing');
  // the player puts its muted state back on the element mid-video (format switch, background quality)
  env.setPlayerMuted(true); st.muted = true;
  fire(w, v, 'volumechange');
  await new Promise((r) => setTimeout(r, 5));
  assert.equal(st.muted, false);
  assert.equal(env.playerMuted(), false, 'player state agrees (no re-mute)');
  assert.ok(env.calls.some((c) => c[0] === 'log' && c[1] === 'unmute'));
  // starting muted: unmuted on 'playing' (player API too), every time, not once per video
  st.muted = true; env.setPlayerMuted(true);
  fire(w, v, 'playing');
  assert.equal(st.muted, false);
  assert.equal(env.playerMuted(), false);
  st.muted = true;
  fire(w, v, 'playing');
  assert.equal(st.muted, false, 'second time in the same video as well');
});

test('v1.38 sound guard: never during an ad, never against the user, capped per video, volume untouched', async () => {
  const env = await watchEnv();
  const { w, v, p } = env;
  const st = fakeMedia(v, { duration: 600, currentTime: 50, volume: 0.4 });
  fire(w, v, 'playing');
  // ad: the fallback mutes on purpose and the guard keeps out
  p.classList.add('ad-showing');
  fire(w, v, 'playing');
  assert.equal(st.muted, true);
  fire(w, v, 'volumechange');
  await new Promise((r) => setTimeout(r, 5));
  assert.equal(st.muted, true, 'ad stays muted');
  p.classList.remove('ad-showing');
  env.tick(400); fire(w, v, 'timeupdate');
  assert.equal(st.muted, false, 'ad end restores');
  assert.equal(st.volume, 0.4, 'volume is never touched');
  // a mute right after a touch is the user's: stays for this video
  w.document.dispatchEvent(new w.Event('touchstart'));
  st.muted = true;
  fire(w, v, 'volumechange');
  fire(w, v, 'playing');
  await new Promise((r) => setTimeout(r, 5));
  assert.equal(st.muted, true, 'user mute kept');
  // cap: 6 per video
  const env2 = await watchEnv();
  const st2 = fakeMedia(env2.v, { duration: 600, currentTime: 50 });
  let fixes = 0;
  for (let i = 0; i < 10; i++) { st2.muted = true; fire(env2.w, env2.v, 'playing'); if (!st2.muted) fixes++; }
  assert.equal(fixes, 6);
});

test('v1.38 sound guard: feed previews (not the watch page) are left muted', async () => {
  const env = await load({ path: '/', body: '<video class="video-stream"></video>' });
  const v = env.w.document.querySelector('video');
  const st = fakeMedia(v, { duration: 30, muted: true });
  fire(env.w, v, 'playing');
  fire(env.w, v, 'volumechange');
  await new Promise((r) => setTimeout(r, 5));
  assert.equal(st.muted, true);
});

test('v1.38 native: watch page asked with pp= renames muteOnStart; rules key noAdParams; 1.37 key kept off', () => {
  const logic = fs.readFileSync(path.join(ROOT, 'app/src/main/java/com/google/android/youtube/pro/Logic.java'), 'utf8');
  assert.match(logic, /NOAD_RULE_KEY = "noAdParams"/);
  assert.match(logic, /MUTE_START_KEY = "muteOnStart"/);
  const wpf = fs.readFileSync(path.join(ROOT, 'app/src/main/java/com/google/android/youtube/pro/webview/WatchPageFilter.java'), 'utf8');
  assert.match(wpf, /watchRenameKeys\(adKeys,/);
  assert.match(wpf, /KeyRenameStream\(raw, keys\)/);
  assert.match(wpf, /strip\(new String\(body, cs\), keys\)/);
  const rr = fs.readFileSync(path.join(ROOT, 'app/src/main/java/com/google/android/youtube/pro/RemoteRules.java'), 'utf8');
  assert.match(rr, /o\.has\(Logic\.NOAD_RULE_KEY\)/);
  assert.doesNotMatch(rr, /o\.getString\("playerParams"\)/, 'this version never follows the 1.37 key');
  const head = fs.readFileSync(path.join(ROOT, 'src/js/00-head-config.js'), 'utf8');
  assert.match(head, /r\.noAdParams = rr\.noAdParams/);
  assert.doesNotMatch(head, /r\.playerParams = /);
  // the published rules keep 1.37.0 off until users move on
  const rules = JSON.parse(fs.readFileSync(path.join(ROOT, 'rules/rules.json'), 'utf8'));
  assert.equal(rules.playerParams, '');
  assert.notEqual(rules.noAdParams, '', 'noAdParams must not switch 1.38 off by accident');
});
