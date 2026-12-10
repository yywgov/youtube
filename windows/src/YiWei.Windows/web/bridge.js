/*
 * 一维视频 Windows: the window.YTL bridge the shared page script expects (on Android it is the Java
 * WebAppInterface). This file is Windows-only glue, no page logic: the logic is the shared script that the
 * app appends right after it (app/src/main/assets/ytlite.js, built from src/js — one source for both apps).
 *
 *  - getConfig / getRemoteRules answer synchronously from values the app put in this script when it
 *    (re)registered it (the two placeholders below are replaced with JSON string literals; they must appear
 *    nowhere else in this file, or a value containing a comment end would break it)
 *  - every other call goes to the app as one chrome.webview.postMessage({m, a})
 *  - methods with no Windows counterpart are simply not defined, so the shared script skips them
 *    (openTools: the Android moon-button sheet; setPortrait / setAtTop / showKeyboard: phone only)
 *  - desktop: true tells the shared script it runs in the Windows app (right click on a card = long press)
 *  - Windows-only page parts (win-v1.0.2): the desktop stylesheet (web/desktop.css, third placeholder), player
 *    keys (Space / K, J, L, F, M), Esc, Ctrl + L, and the mouse's back / forward buttons. Static: no animation,
 *    nothing drawn over the video.
 */
(function () {
  'use strict';
  if (window.top !== window) return;
  if (!/(^|\.)youtube\.com$/.test(location.hostname)) return;
  if (window.YTL || !window.chrome || !window.chrome.webview) return;
  var post = function (m, args) {
    try { window.chrome.webview.postMessage({ m: m, a: Array.prototype.slice.call(args) }); } catch (e) {}
  };
  var CONFIG = __YTL_CONFIG__;
  var RULES = __YTL_RULES__;
  var DESKTOP_CSS = __YTLW_DESKTOP_CSS__;
  var calls = ['mediaMeta', 'mediaLive', 'mediaState', 'openSettings', 'hardReload', 'reloadPage', 'saveRate', 'savePos',
    'cardMenu', 'pageTheme', 'confirmRefresh', 'loginChanged', 'loginState', 'loginHint', 'loginLost', 'fetchSegments',
    'log', 'logAd', 'netStalled', 'selfCheckFailed'];
  var ytl = {
    getConfig: function () { return CONFIG; },
    getRemoteRules: function () { return RULES; },
    isOnline: function () { return navigator.onLine !== false; },
    isMetered: function () { return false; },
    // toasts are drawn in the page: a WPF element cannot sit on top of the WebView (separate window)
    toast: function (t) { toast(t, false); },
    toastFail: function (t) { toast(t, true); },
    desktop: true
  };
  calls.forEach(function (m) { ytl[m] = function () { post(m, arguments); }; });
  Object.defineProperty(window, 'YTL', { value: ytl, configurable: false, writable: false });

  // ---- desktop stylesheet, in before YouTube paints ----
  (function () {
    if (!DESKTOP_CSS) return;
    var st = document.createElement('style');
    st.id = 'ytlw-desktop';
    st.textContent = DESKTOP_CSS;
    var put = function () {
      var parent = document.head || document.documentElement;
      if (parent && !st.isConnected) parent.appendChild(st);
    };
    if (document.documentElement) put();
    else document.addEventListener('readystatechange', put, { once: true });
  })();

  // ---- keyboard: player keys on a watch page, Esc and Ctrl + L everywhere ----
  function editable(t) {
    if (!t || t.nodeType !== 1) return false;
    if (t.isContentEditable) return true;
    var n = t.tagName;
    if (n === 'INPUT' || n === 'TEXTAREA' || n === 'SELECT') return true;
    return !!(t.closest && t.closest('[contenteditable=""], [contenteditable="true"], [role="textbox"], [role="combobox"], [role="searchbox"]'));
  }
  function watchVideo() {
    if (!/^\/(?:watch|live\/)/.test(location.pathname)) return null;
    return document.querySelector('#player-container-id video, .player-container video') || document.querySelector('video');
  }
  function api() { return window.ytl || null; }
  function togglePlay(v) {
    var y = api();
    if (v.paused) { if (y && y.play) y.play(); else { var p = v.play(); if (p && p.catch) p.catch(function () {}); } }
    else if (y && y.pause) y.pause(); else v.pause();
  }
  function seekBy(v, s) {
    var y = api();
    if (y && y.seekBy) { y.seekBy(s); return; }
    var d = isFinite(v.duration) ? v.duration : Infinity;
    v.currentTime = Math.max(0, Math.min(d, (v.currentTime || 0) + s));
  }
  // YouTube's own fullscreen button, the fallback when the page refuses a direct request
  var FS_BUTTON = '.fullscreen-icon, button[aria-label*="全屏"], button[aria-label*="ull screen" i], .ytp-fullscreen-button';
  function toggleFullscreen() {
    if (document.fullscreenElement) { if (document.exitFullscreen) document.exitFullscreen().catch(function () {}); return; }
    var box = document.querySelector('#player-container-id') || document.querySelector('.player-container');
    var v = watchVideo();
    var el = box || (v && v.parentElement);
    var viaButton = function (why) {
      window.__ytlwFsErr = why;
      post('log', ['fullscreen', why]);
      var b = box && box.querySelector(FS_BUTTON);
      if (b) b.click();
    };
    if (el && el.requestFullscreen) el.requestFullscreen().catch(function (e) { viaButton(String((e && (e.name + ': ' + e.message)) || e).slice(0, 160)); });
    else viaButton('no requestFullscreen');
  }
  // fullscreen marks the page so the desktop stylesheet lets the player fill the screen
  document.addEventListener('fullscreenchange', function () {
    var h = document.documentElement;
    if (!h) return;
    if (document.fullscreenElement) h.setAttribute('data-ytlw-fs', '');
    else h.removeAttribute('data-ytlw-fs');
  });
  var keyFor = { ' ': 'play', k: 'play', j: 'back', l: 'fwd', f: 'full', m: 'mute' };
  window.addEventListener('keydown', function (e) {
    if (e.defaultPrevented || e.isComposing) return;
    var k = e.key || '';
    if (k === 'Escape') {
      // the page's own fullscreen ends by itself; the app's F11 fullscreen is the app's
      if (!document.fullscreenElement) post('escape', []);
      return;
    }
    if (e.ctrlKey && !e.altKey && !e.metaKey && !e.shiftKey && (k === 'l' || k === 'L')) {
      e.preventDefault();
      post('pasteLink', []);
      return;
    }
    if (e.ctrlKey || e.altKey || e.metaKey || editable(e.target)) return;
    var what = keyFor[k.length === 1 ? k.toLowerCase() : k];
    if (!what) return;
    var v = watchVideo();
    if (!v) return;
    // Space on a focused button / link presses it, as everywhere else
    if (k === ' ' && e.target && e.target.closest && e.target.closest('button, a[href], [role="button"], [role="menuitem"]')) return;
    if (e.repeat && what !== 'back' && what !== 'fwd') { e.preventDefault(); return; }
    if (what === 'play') togglePlay(v);
    else if (what === 'back') seekBy(v, -10);
    else if (what === 'fwd') seekBy(v, 10);
    else if (what === 'full') toggleFullscreen();
    else if (what === 'mute') v.muted = !v.muted;
    e.preventDefault();
    e.stopPropagation();
  }, true);

  // ---- mouse back / forward buttons (buttons 3 and 4): the app goes back / forward, once ----
  function sideButton(e) {
    if (e.button !== 3 && e.button !== 4) return;
    e.preventDefault();
    e.stopPropagation();
    if (e.type === 'mouseup') post(e.button === 3 ? 'navBack' : 'navForward', []);
  }
  window.addEventListener('mousedown', sideButton, true);
  window.addEventListener('mouseup', sideButton, true);
  window.addEventListener('auxclick', function (e) { if (e.button === 3 || e.button === 4) e.preventDefault(); }, true);

  var box = null, hideTimer = 0;
  function toast(text, fail) {
    text = String(text || '').slice(0, 300);
    if (!text) return;
    if (!box) {
      box = document.createElement('div');
      box.id = 'ytlw-toast';
      box.setAttribute('role', 'status');
      // static: no transition, no blur, nothing over the video while it plays (v1.35.1 rule)
      box.style.cssText = 'position:fixed;left:50%;bottom:32px;transform:translateX(-50%);z-index:2147483647;' +
        'max-width:min(560px,90vw);padding:12px 18px;border-radius:12px;background:#2a2a2a;color:#fff;' +
        'font:14px/1.45 "Microsoft YaHei UI","Segoe UI",sans-serif;box-shadow:0 2px 8px rgba(0,0,0,.4);pointer-events:none';
    }
    box.textContent = text;
    box.style.borderLeft = fail ? '3px solid #FF5468' : 'none';
    if (!box.isConnected) (document.body || document.documentElement).appendChild(box);
    clearTimeout(hideTimer);
    hideTimer = setTimeout(function () { if (box && box.parentNode) box.parentNode.removeChild(box); }, 3200);
  }
})();
