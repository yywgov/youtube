/*
 * 一维视频 Windows: the window.YTL bridge the shared page script expects (on Android it is the Java
 * WebAppInterface). This file is Windows-only glue, no page logic: the logic is the shared script that the
 * app appends right after it (app/src/main/assets/ytlite.js, built from src/js — one source for both apps).
 *
 *  - getConfig / getRemoteRules answer synchronously from values the app put in this script when it
 *    (re)registered it (__YTL_CONFIG__ / __YTL_RULES__ are replaced with JSON string literals)
 *  - every other call goes to the app as one chrome.webview.postMessage({m, a})
 *  - methods with no Windows counterpart are simply not defined, so the shared script skips them
 *    (openTools: the Android moon-button sheet; setPortrait / setAtTop / showKeyboard: phone only)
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
    toastFail: function (t) { toast(t, true); }
  };
  calls.forEach(function (m) { ytl[m] = function () { post(m, arguments); }; });
  Object.defineProperty(window, 'YTL', { value: ytl, configurable: false, writable: false });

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
