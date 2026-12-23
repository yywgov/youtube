  /* ---------- 7. ad removal ----------
   * The player only plays ads it is told about in the player response. The player response
   * is rebuilt from a whitelist of the fields playback / sign-in / history need (1); known ad
   * and promo fields go, unknown fields are kept unless they look like ads (stability first).
   * Ad keys are also renamed in raw text on every path the response can take:
   *   - watch HTML: renamed natively in shouldInterceptRequest (Java)
   *   - window.ytInitialPlayerResponse assignment (setter below)
   *   - JSON.parse of anything that looks like an innertube response (fast path first, 43)
   *   - fetch() + Response.text()/json() for /youtubei/v1/player|next|reel and pbj
   *   - XMLHttpRequest responseText/response (m.youtube.com uses XHR for /player)
   * This script is a document-start script, so all hooks exist before YouTube's code. */
  // built-in list == assets/adkeys.json == WatchPageFilter's fallback (279, contract test);
  // keys added to adkeys.json reach both layers from one place
  var AD_KEYS_BUILTIN = ['adPlacements', 'playerAds', 'adSlots', 'adBreakHeartbeatParams'];
  var AD_KEYS = AD_KEYS_BUILTIN.slice();
  for (var ak = 0; ak < extraAdKeys.length; ak++) if (AD_KEYS.indexOf(extraAdKeys[ak]) < 0) AD_KEYS.push(extraAdKeys[ak]);
  var AD_ALT = AD_KEYS.join('|');
  var AD_TEST = new RegExp('"(?:' + AD_ALT + ')"');
  var AD_SUB = new RegExp('"(' + AD_ALT + ')"', 'g');
  // navigation/resolve_url and get_watch can carry a whole prefetched player response (with its ad
  // keys) for the video a tapped link opens; uBlock added m.youtube.com to its resolve_url fix (2026-11); uBlock also prunes /youtubei/v1/playlist
  var PRUNE_URL = /\/youtubei\/v1\/(?:player|next|reel\/|navigation\/resolve_url|get_watch|playlist(?:\?|$))|[?&]pbj=1/;
  function toSet(a) { var o = {}; for (var i = 0; i < a.length; i++) o[a[i]] = true; return o; }
  // fields a player response keeps (playback, captions, storyboards, history/watch time, sign-in, end screen)
  var PR_KEEP = toSet([
    'responseContext', 'playabilityStatus', 'streamingData', 'heartbeatParams', 'playbackTracking', 'captions',
    'videoDetails', 'annotations', 'playerConfig', 'storyboards', 'microformat', 'cards', 'trackingParams',
    'attestation', 'messages', 'endscreen', 'frameworkUpdates', 'playerSettingsMenuData', 'cacheMetadata',
    'onResponseReceivedEndpoints', 'auxiliaryUi', 'playerCueRanges', 'playerCueRangeSet', 'interpreterSafeUrl',
    'serviceIntegrityDimensions', 'overlay', 'engagementPanels',
    'botguardData', 'playerOverlays', 'captionTracks', 'audioTracks', 'storyboard', 'thumbnail'
  ]);
  // fields that only carry ads / paid-promotion strip / Premium upsell
  var PR_DROP = toSet(AD_KEYS.concat(['paidContentOverlay', 'videoQualityPromoSupportedRenderers'],
    AD_KEYS.map(function (k) { return k + '_ytl'; })));
  var AD_LIKE_KEY = /^ads?$|^ad[A-Z_]|[a-z]Ads?(?:_ytl)?$|Ad(?:Placement|Slot|Break)|^paidContent|Promo(?:Supported)?Renderers?$|^promo[A-Z]/;
  var unknownSeen = {};
  var lenById = {}, lenIds = [];   // videoId -> {len, live}  (3)
  function hasOwn(o, k) { return Object.prototype.hasOwnProperty.call(o, k); }
  function isPlayerResponse(o) {
    return !!o && typeof o === 'object' && !Array.isArray(o) && hasOwn(o, 'playabilityStatus') &&
      (hasOwn(o, 'videoDetails') || hasOwn(o, 'streamingData'));
  }
  function rebuildPR(o) {
    var keys = Object.keys(o);
    for (var i = 0; i < keys.length; i++) {
      var k = keys[i];
      if (PR_DROP[k]) { delete o[k]; continue; }
      if (PR_KEEP[k]) continue;
      if (AD_LIKE_KEY.test(k)) { delete o[k]; continue; }
      if (!unknownSeen[k]) { unknownSeen[k] = true; log('pr-keep', 'unknown player field kept: ' + k); }
    }
    if (Array.isArray(o.messages)) {
      o.messages = o.messages.filter(function (m) {
        return !(m && typeof m === 'object' && (m.mealbarPromoRenderer || m.upsellDialogRenderer));
      });
    }
    var vd = o.videoDetails;
    if (vd && vd.videoId) {
      var len = parseInt(vd.lengthSeconds, 10);
      if (!lenById[vd.videoId]) { lenIds.push(vd.videoId); if (lenIds.length > 40) delete lenById[lenIds.shift()]; }
      // live, upcoming, premieres and their replays never use the length check (282): their
      // lengthSeconds is often not what the element ends up playing
      var pmr = o.microformat && o.microformat.playerMicroformatRenderer;
      var liveish = !!(vd.isLive || vd.isLiveContent || vd.isUpcoming || vd.isPostLiveDvr ||
        (pmr && (pmr.liveBroadcastDetails || pmr.isLiveContent)));
      lenById[vd.videoId] = { len: isFinite(len) ? len : 0, live: liveish, now: !!(vd.isLive || vd.isUpcoming) };
      noteChannel(vd.videoId, vd.channelId, o.microformat);
    }
    preconnectStream(o.streamingData);
    if (vd && vd.videoId) noteAudioTracks(vd.videoId, o.streamingData);
    try { unmuteStart(o); } catch (e) { report('unmute-start', e); }
    return o;
  }
  /* channel of each video (310): from videoDetails.channelId and the microformat's owner URL */
  var chanById = {}, chanIds = [];
  function noteChannel(id, channelId, mf) {
    try {
      var url = mf && mf.playerMicroformatRenderer && mf.playerMicroformatRenderer.ownerProfileUrl;
      var h = /\/(@[^\/?#]+)/.exec(url || '');
      var ci = { id: typeof channelId === 'string' ? channelId : '', handle: h ? decodeURIComponent(h[1]).toLowerCase() : '' };
      if (!ci.id && !ci.handle) return;
      if (!chanById[id]) { chanIds.push(id); if (chanIds.length > 40) delete chanById[chanIds.shift()]; }
      chanById[id] = ci;
    } catch (e) {}
  }
  /* original audio track per video (32): "… original" track, else the one marked default */
  var origAudio = {}, origIds = [];
  var ORIG_RE = /original|原始|原声|原聲|オリジナル|원본/i;
  function noteAudioTracks(id, sd) {
    try {
      var f = sd && sd.adaptiveFormats;
      if (!f || !f.length) return;
      var ids = {}, n = 0, byName = '', byDefault = '';
      for (var i = 0; i < f.length; i++) {
        var t = f[i] && f[i].audioTrack;
        if (!t || !t.id) continue;
        if (!ids[t.id]) { ids[t.id] = true; n++; }
        if (!byName && ORIG_RE.test(t.displayName || '')) byName = t.id;
        if (!byDefault && t.audioIsDefault) byDefault = t.id;
      }
      if (n < 2) return;
      if (!origAudio[id]) { origIds.push(id); if (origIds.length > 40) delete origAudio[origIds.shift()]; }
      origAudio[id] = byName || byDefault || '';
    } catch (e) {}
  }
  function dropKeys(o) {
    for (var i = 0; i < AD_KEYS.length; i++) if (AD_KEYS[i] in o) delete o[AD_KEYS[i]];
  }
  function stripText(t) {
    return (typeof t === 'string' && AD_TEST.test(t)) ? t.replace(AD_SUB, '"$1_ytl"') : t;
  }
  function prune(o, depth) {
    if (!o || typeof o !== 'object') return o;
    depth = depth || 0;
    if (Array.isArray(o)) {
      if (depth < 2) for (var j = 0; j < o.length && j < 8; j++) prune(o[j], depth + 1);
      return o;
    }
    dropKeys(o);
    if (isPlayerResponse(o)) rebuildPR(o);
    if (depth < 3) {
      if (o.playerResponse) prune(o.playerResponse, depth + 1);
      if (o.response && typeof o.response === 'object') prune(o.response, depth + 1);
      if (o.args && o.args.raw_player_response) prune(o.args.raw_player_response, depth + 1);
      // resolve_url / get_watch: endpoint.watchEndpoint.unserializedPrefetchData.playerResponse
      var we = o.endpoint && o.endpoint.watchEndpoint;
      var pf = we && we.unserializedPrefetchData;
      if (pf && typeof pf === 'object' && pf.playerResponse) prune(pf.playerResponse, depth + 1);
    }
    return o;
  }
  // cheap test so JSON.parse stays fast: only touch innertube-shaped objects
  function looksInnertube(o) {
    return o && typeof o === 'object' && ('responseContext' in o || 'playabilityStatus' in o ||
      'playerResponse' in o || 'videoDetails' in o || 'streamingData' in o);
  }
  // pbj responses: [{page..}, {playerResponse..}, {response..}, ...]
  function pbjLike(a) {
    for (var i = 0; i < a.length && i < 8; i++) {
      var x = a[i];
      if (x && typeof x === 'object' && (looksInnertube(x) || (x.response && typeof x.response === 'object'))) return true;
    }
    return false;
  }
  // fast path (43): innertube payloads are big JSON objects/arrays; small strings
  // (localStorage values, settings, numbers) are returned untouched without any key checks
  function worthChecking(text) {
    if (typeof text !== 'string' || text.length < 120) return false;
    var c = text.charCodeAt(0);
    if (c === 32 || c === 10 || c === 13 || c === 9) { var m = /\S/.exec(text); c = m ? m[0].charCodeAt(0) : 0; }
    return c === 123 || c === 91; // { or [
  }
  try {
    var _parse = JSON.parse;
    var hookedParse = function (text, reviver) {
      var r = _parse.apply(this, arguments);
      if (worthChecking(text)) {
        try {
          if (r && typeof r === 'object') {
            if (looksInnertube(r)) prune(r);
            else if (Array.isArray(r) && r.length && pbjLike(r)) prune(r);
          }
        } catch (e) { report('json', e); }
      }
      return r;
    };
    hookedParse.__ytl = true;
    JSON.parse = hookedParse;
  } catch (e) { report('json-hook', e); }

  /* ---------- request side (v1.37): ask for a player without ads ----------
   * Deleting the ad keys from a reply that already has ad slots is not enough: the video server
   * was told about the slot too, and it holds the first media bytes back for about 80 % of the
   * ad's length (SABR backoff) – a black player for 4–24 s after every tap. The player request
   * (/youtubei/v1/player, and the playerRequest inside get_watch) carries a params field; with the
   * ad-free value the reply comes without ad slots, so there is no backoff. The value is set where
   * the page builds the body (JSON.stringify), before YouTube gzips it. The response-side removal
   * above stays as it was. Remote rules can replace the value or turn this off ("" = off). */
  var NOAD_PARAMS = 'eAFgAQ';
  function playerParams() {
    return typeof remote.noAdParams === 'string' ? remote.noAdParams : NOAD_PARAMS;
  }
  var reqStats = { set: 0, preview: 0, unmuteStart: 0 };
  /* v1.38 – the sound: the ad-free value is the context YouTube uses for its muted feed previews, so
   * the reply carries playerConfig.audioConfig.muteOnStart: true. The player then keeps itself
   * "muted" inside; the element was unmuted once on 'playing' (below), but the player puts its muted
   * state back on the element later (a format switch, the background quality, the next video) and
   * the sound is gone in the middle of a video. The flag is removed from the replies of the videos
   * whose request we changed (and from the page's own first player response, never a preview). */
  var noAdIds = {}, noAdList = [];
  function noteNoAd(id) {
    if (typeof id !== 'string' || !id || noAdIds[id]) return;
    noAdIds[id] = true; noAdList.push(id);
    if (noAdList.length > 30) delete noAdIds[noAdList.shift()];
  }
  var firstPR = false;      // set while the page's own ytInitialPlayerResponse goes through prune
  function unmuteStart(o) {
    var ac = o.playerConfig && o.playerConfig.audioConfig;
    if (!ac || typeof ac !== 'object' || !ac.muteOnStart) return false;
    var id = o.videoDetails && o.videoDetails.videoId;
    if (!firstPR && !(id && noAdIds[id])) return false;
    delete ac.muteOnStart;
    reqStats.unmuteStart++;
    return true;
  }
  // YouTube's own feed previews ("YAHI…" params) stay as they are: muted, and not ours to change
  function isPreviewParams(v) { return typeof v === 'string' && v.lastIndexOf('YAHI', 0) === 0; }
  /** The player request inside a body the page is about to send: /player is {context, videoId,
   * playbackContext, …}; get_watch is {context, playerRequest: {videoId, playbackContext, …}, watchNextRequest}. */
  function playerReqOf(o) {
    if (!o.context || typeof o.context !== 'object') return null;
    var pr = o.playerRequest && typeof o.playerRequest === 'object' ? o.playerRequest : o;
    return typeof pr.videoId === 'string' && pr.playbackContext && typeof pr.playbackContext === 'object' ? pr : null;
  }
  function noAdRequest(o) {
    var pr = playerReqOf(o);
    if (!pr) return false;
    var p = playerParams();
    if (!p) return false;
    if (isPreviewParams(pr.params)) { reqStats.preview++; return false; }
    noteNoAd(pr.videoId);
    if (pr.params === p) return false;
    pr.params = p;
    reqStats.set++;
    return true;
  }
  try {
    var _stringify = JSON.stringify;
    var hookedStringify = function (v) {
      if (v && typeof v === 'object' && (v.playbackContext || v.playerRequest)) {
        try { noAdRequest(v); } catch (e) { report('noad-req', e); }
      }
      return _stringify.apply(this, arguments);
    };
    hookedStringify.__ytl = true;
    JSON.stringify = hookedStringify;
  } catch (e) { report('stringify-hook', e); }

  var iprHooked = false;
  try {
    var _ipr;
    Object.defineProperty(window, 'ytInitialPlayerResponse', {
      configurable: true,
      get: function () { return _ipr; },
      set: function (v) { firstPR = true; try { _ipr = prune(v); } catch (e) { _ipr = v; report('ipr', e); } finally { firstPR = false; } }
    });
    iprHooked = true;
  } catch (e) { report('ipr-hook', e); }

  function urlOf(input) {
    try { return typeof input === 'string' ? input : (input && input.url) || String(input || ''); } catch (e) { return ''; }
  }
  function bareHeaders(res) {
    var h = new Headers(res.headers);
    h.delete('content-length');
    h.delete('content-encoding');
    return h;
  }
  function copyMeta(res, r2) {
    try {
      Object.defineProperty(r2, 'url', { value: res.url });
      Object.defineProperty(r2, 'redirected', { value: res.redirected });
    } catch (e) {}
    return r2;
  }
  /* Ad keys renamed in a text stream (v1.37), the same rename as stripText. Only a tail that could
   * still become a quoted ad key ("adSl… at the very end) waits for the next chunk; everything else
   * goes out at once, so the player part of get_watch reaches the page as soon as it arrives. */
  var AD_QUOTED = AD_KEYS.map(function (k) { return '"' + k + '"'; });
  var AD_MAXLEN = 0;
  for (var am = 0; am < AD_QUOTED.length; am++) AD_MAXLEN = Math.max(AD_MAXLEN, AD_QUOTED[am].length);
  function couldBeKey(tail) {
    for (var i = 0; i < AD_QUOTED.length; i++) if (AD_QUOTED[i].lastIndexOf(tail, 0) === 0) return true;
    return false;
  }
  function renameChunk(s, last) {
    var cut = s.length;
    if (!last) {
      for (var p = Math.max(0, s.length - (AD_MAXLEN - 1)); p < s.length; p++) {
        if (s.charCodeAt(p) === 34 && couldBeKey(s.slice(p))) { cut = p; break; }
      }
      if (cut < s.length && AD_TEST.test(s)) {
        // a complete key the cut would split (its closing quote is the held one) goes out whole
        var re = new RegExp(AD_SUB.source, 'g'), m;
        while ((m = re.exec(s))) if (m.index < cut && m.index + m[0].length > cut) cut = m.index + m[0].length;
      }
    }
    return { out: s.slice(0, cut).replace(AD_SUB, '"$1_ytl"'), rest: s.slice(cut) };
  }
  function renamedStream(res) {
    try {
      if (!res.body || typeof TransformStream === 'undefined' || typeof TextDecoder === 'undefined' ||
          typeof TextEncoder === 'undefined' || typeof res.body.pipeThrough !== 'function') return null;
      var dec = new TextDecoder(), enc = new TextEncoder(), carry = '';
      var ts = new TransformStream({
        transform: function (chunk, ctl) {
          var r = renameChunk(carry + dec.decode(chunk, { stream: true }), false);
          carry = r.rest;
          if (r.out) ctl.enqueue(enc.encode(r.out));
        },
        flush: function (ctl) {
          var r = renameChunk(carry + dec.decode(), true);
          carry = '';
          if (r.out) ctl.enqueue(enc.encode(r.out));
        }
      });
      return copyMeta(res, new Response(res.body.pipeThrough(ts), { status: res.status, statusText: res.statusText, headers: bareHeaders(res) }));
    } catch (e) { report('fetch-stream', e); return null; }
  }
  var fetchHooked = false;
  try {
    if (typeof Response !== 'undefined' && window.fetch) {
      var RP = Response.prototype, _rText = RP.text, _rJson = RP.json;
      RP.text = function () {
        var p = _rText.apply(this, arguments);
        return PRUNE_URL.test(this.url || '') ? p.then(stripText) : p;
      };
      RP.json = function () {
        if (!PRUNE_URL.test(this.url || '')) return _rJson.apply(this, arguments);
        return _rText.apply(this, arguments).then(function (t) { return prune(JSON.parse(stripText(t))); });
      };
      var _fetch = window.fetch;
      var hookedFetch = function (input, init) {
        var p = _fetch.apply(window, arguments);
        if (!PRUNE_URL.test(urlOf(input))) return p;
        return p.then(function (res) {
          if (!res || !res.ok) return res;
          // v1.37: handed to the page as soon as the headers are in, the body renamed while it
          // streams (get_watch sends the small player response first, the big watch-next data
          // after it; waiting for the whole text held the player back until the last byte)
          var r2 = renamedStream(res);
          if (r2) return r2;
          return _rText.call(res.clone()).then(function (t) {
            if (!AD_TEST.test(t)) return res;
            return copyMeta(res, new Response(t.replace(AD_SUB, '"$1_ytl"'), { status: res.status, statusText: res.statusText, headers: bareHeaders(res) }));
          }, function () { return res; });
        });
      };
      hookedFetch.__ytl = true;
      window.fetch = hookedFetch;
      fetchHooked = true;
    }
  } catch (e) { report('fetch-hook', e); }

  var xhrHooked = false;
  try {
    var XP = XMLHttpRequest.prototype, _open = XP.open;
    XP.open = function (method, url) {
      this.__ytlU = PRUNE_URL.test(String(url || ''));
      this.__ytlS = this.__ytlR = undefined;
      return _open.apply(this, arguments);
    };
    var hookXhr = function (name) {
      var d = Object.getOwnPropertyDescriptor(XP, name);
      if (!d || !d.get) return false;
      Object.defineProperty(XP, name, {
        configurable: true, enumerable: d.enumerable,
        get: function () {
          var v = d.get.call(this);
          if (!this.__ytlU || this.readyState !== 4) return v;
          try {
            if (typeof v === 'string') {
              if (this.__ytlS !== v) { this.__ytlS = v; this.__ytlR = stripText(v); }
              return this.__ytlR;
            }
            if (v && typeof v === 'object' && !(v instanceof ArrayBuffer) && !(v instanceof Blob)) prune(v);
          } catch (e) { report('xhr', e); }
          return v;
        }
      });
      return true;
    };
    xhrHooked = hookXhr('responseText') && hookXhr('response');
  } catch (e) { report('xhr-hook', e); }

  /* ad reporting beacons (6): the Java side blocks these hosts/paths too; this saves the request */
  var AD_REPORT_RE = /\/(?:api\/stats\/(?:ads|atr)|pagead\/|ptracking|pcs\/activeview|get_midroll_info)/;
  try {
    if (navigator.sendBeacon) {
      var _sb = navigator.sendBeacon;
      navigator.sendBeacon = function (url) {
        if (AD_REPORT_RE.test(String(url || ''))) return true;
        return _sb.apply(navigator, arguments);
      };
    }
  } catch (e) { report('beacon', e); }

  /* preconnect (46): thumbnail/avatar hosts at start, the video host as soon as it is known */
  var preconnected = {}, preCount = 0;
  function preconnect(origin) {
    if (!origin || preconnected[origin] || preCount >= 6) return;
    preconnected[origin] = true; preCount++;
    try {
      var l = document.createElement('link');
      l.rel = 'preconnect';
      l.href = origin;
      (document.head || document.documentElement).appendChild(l);
    } catch (e) {}
  }
  function preconnectStream(sd) {
    if (!sd || typeof sd !== 'object') return;
    try {
      var u = sd.serverAbrStreamingUrl || (sd.adaptiveFormats && sd.adaptiveFormats[0] && sd.adaptiveFormats[0].url) ||
        (sd.formats && sd.formats[0] && sd.formats[0].url);
      if (!u) return;
      var x = new URL(u);
      if (/\.googlevideo\.com$/.test(x.hostname)) preconnect(x.protocol + '//' + x.hostname);
    } catch (e) {}
  }
  try { preconnect('https://i.ytimg.com'); preconnect('https://yt3.ggpht.com'); } catch (e) {}

  /* Fallback if an ad still gets through: black cover, mute, run it at 16x, jump to its end,
   * press skip, and note it in the local "missed ads" log (11). */
  var lastAdCheck = 0;
  var adByLen = false;          // ad detected because the element's duration != lengthSeconds (3)
  var lenMis = { id: '', since: 0, hits: 0, gaveUp: '' };
  var metaFor = '';             // video id that was current when the element last loaded metadata
  var adLogged = {};
  function adNow() { return adShowing() || adByLen; }
  function logAdOnce(type) {
    var id = videoId() || curId || '-';
    var k = id + '|' + type;
    if (adLogged[k]) return;
    adLogged[k] = true;
    call('logAd', id, type, pageType(), adContext());
  }
  /** What a missed-ad line needs to tell which layer failed (280); Java adds WebView / native rewrite. */
  function adContext() {
    var sc = selfCheck(true), bad = Object.keys(sc).filter(function (k) { return !sc[k]; });
    var li = '';
    try { li = window.ytcfg && typeof ytcfg.get === 'function' ? String(ytcfg.get('LOGGED_IN')) : ''; } catch (e) {}
    return 'sc=' + (bad.length ? 'FAIL:' + bad.join('+') : 'ok') + ' login=' + (li || '?') + ' rules=' + (remote.version || 0) +
      ' keys=' + AD_KEYS.length;
  }
  /** Ad detection by length: main video element plays something far shorter than the video. */
  function lenMismatch(v) {
    if (!v || !isWatch()) return false;
    var id = videoId();
    var info = lenById[id];
    if (!id || !info || info.live || !(info.len > 0) || metaFor !== id || lenMis.gaveUp === id) return false;
    var d = v.duration;
    if (!isFinite(d) || d <= 0 || d > 65) return false;
    return info.len >= d * 2 + 30;
  }
  function updateLenAd(v, now) {
    var mis = lenMismatch(v);
    if (!mis) {
      lenMis.hits = 0; lenMis.id = '';
      if (adByLen) { adByLen = false; skipAd(); }
      return;
    }
    var id = videoId();
    if (lenMis.id !== id) { lenMis.id = id; lenMis.since = now; lenMis.hits = 0; }
    lenMis.hits++;
    // need it twice, at least a second apart, and never for longer than an ad can last
    if (now - lenMis.since > 75000) { lenMis.gaveUp = id; if (adByLen) { adByLen = false; skipAd(); } return; }
    if (!adByLen && lenMis.hits >= 2 && now - lenMis.since >= 1000) { adByLen = true; skipAd(); }
  }
  var skipAd = guard('skipAd', function () {
    var v = video();
    var p = player();
    if (p) {
      if (adByLen) { if (!p.classList.contains('ytl-ad')) p.classList.add('ytl-ad'); }
      else if (p.classList.contains('ytl-ad')) p.classList.remove('ytl-ad');
    }
    if (!adNow()) {
      if (v && adMuted) { adMuted = false; v.muted = false; }
      if (v && adRate) { try { v.playbackRate = adRate; } catch (e) {} adRate = 0; }
      if (metaHeld) { metaHeld = false; lastMetaKey = ''; scheduleMeta(); }   // the real metadata now (283)
      return;
    }
    logAdOnce(adByLen ? 'length-mismatch' : 'ad-showing');
    if (v) {
      try {
        if (!v.muted) { v.muted = true; adMuted = true; }
        if (!adRate) adRate = (v.playbackRate && v.playbackRate !== 16) ? v.playbackRate : 1;
        if (v.playbackRate !== 16) v.playbackRate = 16;
        // only jump when the element really holds just the ad (server-stitched ads share the
        // element with the video, and jumping there would skip the video itself)
        if (isFinite(v.duration) && v.duration > 0 && v.duration <= 65 && v.currentTime < v.duration - 0.2) v.currentTime = v.duration - 0.1;
      } catch (e) {}
    }
    var b = document.querySelector(RULES.sel.adSkip);
    if (b) { try { b.click(); } catch (e) {} }
  });
  var watchedPlayer = null;
  function watchPlayer() {
    var p = player();
    if (!p || p === watchedPlayer) return;
    watchedPlayer = p;
    new MutationObserver(skipAd).observe(p, { attributes: true, attributeFilter: ['class'] });
    skipAd();
  }

