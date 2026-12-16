'use strict';
// v1.37: cold start. Measured on an API 34 emulator, the largest part of loadUrl -> first byte of the home page was the
// TLS handshake of a fresh process (system certificate check being set up). One background TLS handshake to the same
// host while the WebView is created warms it. These tests keep that warm-up harmless and keep the start path lean.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('fs');
const path = require('path');

const ROOT = path.join(__dirname, '../..');
const MAIN = fs.readFileSync(path.join(ROOT, 'app/src/main/java/com/google/android/youtube/pro/MainActivity.java'), 'utf8');

function body(name) {
  const i = MAIN.indexOf(name);
  assert.ok(i >= 0, name + ' exists');
  let j = MAIN.indexOf('{', i), depth = 0, k = j;
  for (; k < MAIN.length; k++) {
    if (MAIN[k] === '{') depth++;
    else if (MAIN[k] === '}' && --depth === 0) break;
  }
  return MAIN.slice(j, k + 1);
}
const onCreate = body('protected void onCreate(Bundle savedInstanceState)');
const warm = body('private static void warmTls()');

test('v1.37 warm-up runs first in onCreate, only for a fresh start, before the WebView is created', () => {
  const w = onCreate.indexOf('if (savedInstanceState == null) warmTls();');
  assert.ok(w > 0, 'warmTls guarded by savedInstanceState == null');
  assert.ok(w < onCreate.indexOf('setContentView(R.layout.main)'), 'before the WebView is inflated');
  assert.ok(w < onCreate.indexOf('Diag.init(this)'), 'before anything else');
});

test('v1.37 warm-up: handshake only, same host, timeouts, own daemon thread, failures ignored', () => {
  assert.match(MAIN, /static final String WARM_HOST = "m\.youtube\.com";/);
  assert.match(warm, /new java\.net\.InetSocketAddress\(WARM_HOST, 443\), 3000\)/, 'connect timeout');
  assert.match(warm, /setSoTimeout\(3000\)/, 'read timeout');
  assert.match(warm, /createSocket\(raw, WARM_HOST, 443, true\)/, 'SNI = the page host');
  assert.match(warm, /startHandshake\(\)/);
  assert.match(warm, /finally \{ s\.close\(\); \}/, 'closed right after');
  assert.doesNotMatch(warm, /getOutputStream|getInputStream|write\(|HttpURLConnection|URL\(/, 'no request is sent');
  assert.match(warm, /setDaemon\(true\)/);
  assert.match(warm, /"ytl-warm-tls"/);
  assert.doesNotMatch(warm, /Bg\.NET/, 'never holds a shared network thread');
  assert.match(warm, /catch \(Throwable ignored\)/);
  // only one host anywhere in the warm-up
  assert.equal((warm.match(/"[a-z0-9.-]+\.(com|net)"/g) || []).length, 0, 'host comes from WARM_HOST only');
});

test('v1.37 start path stays lean: one loadUrl, no cache/cookie clearing, default cache mode, no network job in onCreate', () => {
  assert.equal((onCreate.match(/web\.loadUrl\(/g) || []).length, 1, 'exactly one page load in onCreate');
  assert.doesNotMatch(onCreate, /clearCache|removeAllCookies|clearHistory|LOAD_NO_CACHE|reload\(\)/);
  assert.doesNotMatch(onCreate, /Updater\.autoCheck|RemoteRules\.autoCheck|setKeepOnScreenCondition|Thread\.sleep/);
  assert.match(body('private void setupWebView()'), /setCacheMode\(WebSettings\.LOAD_DEFAULT\)/);
  // update check and remote rules still wait for the first page (v1.15, 261)
  assert.match(body('private void runStartupQueue()'), /Updater\.autoCheck/);
  assert.match(body('private void runStartupQueue()'), /RemoteRules\.autoCheck/);
});

test('v1.37 one diagnostics line per cold start', () => {
  const log = body('private void logColdStart()');
  assert.match(log, /coldLogged = true/);
  assert.match(log, /Diag\.log\("startup", "cold: /);
  assert.match(body('public void onPageCommitVisible()'), /if \(!coldLogged\) logColdStart\(\);/);
});
