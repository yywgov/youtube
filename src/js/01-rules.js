  /* ---------- 0. the rule table: every selector the script uses lives here ---------- */
  var RULES = {
    // display:none groups (one stylesheet). Selectors with :has() go in their own rule so an
    // engine without :has() support only drops those, never the plain ones.
    hide: {
      ads: [
        'ad-slot-renderer', 'ytm-ad-slot-renderer', 'ytm-promoted-sparkles-web-renderer', 'ytm-promoted-sparkles-text-search-renderer',
        'ytm-promoted-video-renderer', 'ytm-promoted-item-renderer', 'ytm-compact-promoted-item-renderer', 'ytm-in-feed-ad-layout-renderer',
        'ytm-display-ad-renderer', 'ytm-companion-ad-renderer', 'ytm-action-companion-ad-renderer', 'ytm-companion-slot',
        'ytm-video-masthead-ad-v3-renderer', 'ytm-brand-video-singleton-renderer', 'ytm-brand-video-shelf-renderer',
        'ytm-primetime-promo-renderer', 'ytm-merch-shelf-renderer', 'ytm-product-list-renderer', 'ytm-shopping-carousel-renderer',
        'ytm-offer-module-renderer', 'ytm-ticket-shelf-renderer', 'ytm-ad-badge-renderer',
        'ytm-search-pyv-renderer', 'ytm-compact-promoted-video-renderer', 'ytm-promoted-sparkles-text-renderer', 'ytm-sponsored-label-renderer',
        '.ytp-ad-overlay-container', '.ytp-ad-player-overlay-layout', '.ytp-ad-persistent-progress-bar-container', '.ytp-ad-action-interstitial', '.ytp-ad-text-overlay', '.ytp-ad-image-overlay', 'a[href^="intent:"]', 'ytm-open-app-promo-renderer',
        'ytm-rich-item-renderer:has(> ad-slot-renderer)', 'ytm-rich-item-renderer:has(> ytm-ad-slot-renderer)',
        'ytm-item-section-renderer:has(> lazy-list > ad-slot-renderer:only-child)',
        'ytm-rich-item-renderer:has(ytm-ad-badge-renderer)', 'ytm-compact-video-renderer:has(ytm-ad-badge-renderer)', 'ytm-video-with-context-renderer:has(ytm-ad-badge-renderer)', 'ytm-media-item:has(ytm-ad-badge-renderer)'
      ],
      // "Includes paid promotion" strip (7)
      paid: ['ytm-paid-content-overlay-renderer', '.ytp-paid-content-overlay', '.ytmPaidContentOverlayHost', 'ytm-paid-content-overlay-view-model'],
      // YouTube Premium banners / trial prompts (12)
      premium: [
        'ytm-mealbar-promo-renderer', 'yt-mealbar-promo-renderer', 'ytm-statement-banner-renderer', 'ytm-banner-promo-renderer',
        'ytm-background-promo-renderer', 'ytm-upsell-dialog-renderer', 'yt-upsell-dialog-renderer',
        'ytm-popup-container:has(> ytm-mealbar-promo-renderer)', 'ytm-popup-container:has(> ytm-upsell-dialog-renderer)'
      ],
      // creator end screen elements + info cards inside the player (8); the autoplay countdown is kept
      endscreen: [
        '.html5-video-player .ytp-ce-element', '.html5-video-player .ytp-ce-covering-overlay', '.html5-video-player .ytp-ce-element-shadow',
        '.html5-video-player .ytp-ce-expanding-overlay', '.html5-video-player .ytp-cards-teaser', '.html5-video-player .ytp-cards-button',
        '.html5-video-player .ytp-cards-teaser-box', '.html5-video-player .iv-branding', '.html5-video-player .video-annotations',
        '.html5-video-player .ytp-suggested-action', '.html5-video-player .ytp-featured-product'
      ],
      // action button row under the video: like/dislike/share/save/remix/download/clip/thanks
      actionRow: ['ytm-slim-video-action-bar-renderer', '.slim-video-action-bar-actions', 'ytm-video-actions-bar', 'ytw-slim-video-action-bar-view-model'],
      shorts: [
        'ytm-reel-shelf-renderer', 'ytm-shorts-lockup-view-model', 'ytm-shorts-lockup-view-model-v2', 'ytm-reel-item-renderer',
        '.big-shorts-singleton', 'ytm-reel-video-renderer', 'a[role="tab"][href$="/shorts"]', '.scbrr-tab[href$="/shorts"]',
        'ytm-pivot-bar-item-renderer:has(.pivot-shorts)',
        'ytm-rich-section-renderer:has(ytm-reel-shelf-renderer)', 'ytm-rich-section-renderer:has(ytm-shorts-lockup-view-model)',
        'ytm-rich-section-renderer:has(ytm-shorts-lockup-view-model-v2)', 'grid-shelf-view-model:has(ytm-shorts-lockup-view-model)',
        'grid-shelf-view-model:has(ytm-shorts-lockup-view-model-v2)',
        'ytm-rich-item-renderer:has(a[href^="/shorts/"])', 'ytm-video-with-context-renderer:has(a[href^="/shorts/"])',
        'ytm-compact-video-renderer:has(a[href^="/shorts/"])'
      ],
      help: [
        'ytm-multi-page-menu-renderer a[href*="support.google.com"]', 'ytm-multi-page-menu-renderer a[href*="feedback"]',
        'ytm-compact-link-renderer:has(a[href*="support.google.com"])', 'ytm-compact-link-renderer:has(a[href*="feedback"])',
        'ytm-compact-link-renderer:has(a[href*="reporthistory"])'
      ],
      // pivot "create / upload" entry (126), in-player channel watermark (163)
      pivotExtra: ['ytm-pivot-bar-item-renderer:has(a[href*="/upload"])', 'ytm-pivot-bar-item-renderer:has(.pivot-create)'],
      watermark: ['.html5-video-player .ytp-watermark', '.html5-video-player .annotation-type-custom.iv-branding'],
      own: ['[data-ytl-hide]', '[data-ytl-seen]', '[data-ytl-filter]']
    },
    // recommendation wall at the end of a video (36): only the grid, never the autoplay countdown
    endWall: ['.html5-video-player .ytp-endscreen-content', '.html5-video-player .ytp-endscreen-previous',
      '.html5-video-player .ytp-endscreen-next'],
    captionSeg: '.ytp-caption-segment',
    accentFill: ['.ytp-play-progress', '.ytp-swatch-background-color', '.ytm-progress-bar-played', '.YtProgressBarLineProgressBarPlayed',
      '.ytProgressBarLineProgressBarPlayed', '.ytp-scrubber-button'],
    // pure black (91/v1.15): containers that paint the page colour themselves (top bar, bottom bar, pages,
    // panels, chip bars); everything else gets black through the colour variables (amoledScan)
    amoledBg: ['body', 'ytm-app', 'ytm-mobile-topbar-renderer', '.mobile-topbar-header', '.mobile-topbar-header-background',
      '.mobile-topbar-header[data-mode]', 'ytm-pivot-bar-renderer', '#header-bar', 'ytm-browse', 'ytm-watch', 'ytm-search',
      'ytm-single-column-watch-next-results-renderer', 'ytm-engagement-panel', 'ytm-feed-filter-chip-bar-renderer',
      'ytm-chip-cloud-renderer', 'ytm-c4-tabbed-header-renderer', 'ytm-page-header-renderer', 'ytm-slim-video-metadata-section-renderer',
      'ytm-comment-section-renderer', 'ytm-engagement-panel-section-list-renderer'],
    menuBtn: ['ytm-media-item .media-item-menu button', 'ytm-video-with-context-renderer ytm-menu-renderer button',
      'ytm-compact-video-renderer ytm-menu-renderer button'],
    searchExtras: ['ytm-horizontal-card-list-renderer', '[data-ytl-searchx]'],
    subsPosts: ['ytm-backstage-post-thread-renderer', 'ytm-post-renderer', 'ytm-rich-section-renderer:has(ytm-backstage-post-thread-renderer)',
      'ytm-rich-item-renderer:has(ytm-backstage-post-thread-renderer)', 'ytm-rich-item-renderer:has(ytm-post-renderer)'],
    homeShelves: ['ytm-rich-section-renderer'],
    captionWin: '.caption-window',
    // ad fallback: black cover over the picture while an ad still plays (4)
    adCover: ['#movie_player.ad-showing video', '#movie_player.ad-interrupting video', '#movie_player.ytl-ad video'],
    adCoverPlayer: ['#movie_player.ad-showing', '#movie_player.ad-interrupting', '#movie_player.ytl-ad'],
    // smoothness rules, active only while html[data-ytl-perf] is set (settings toggle)
    perf: {
      cards: ['ytm-rich-item-renderer', 'ytm-video-with-context-renderer'],             // 49/50
      compact: ['ytm-compact-video-renderer', 'ytm-playlist-video-renderer'],
      // 51; scoped to the app root (258) so the substring tests never run on <head> / popups outside it
      noAnim: ['ytm-app [class*="skeleton"]', 'ytm-app [class*="Skeleton"]', 'ytm-app [class*="shimmer"]', 'ytm-app [class*="Shimmer"]'],
      noRipple: ['yt-touch-feedback-shape', '.yt-spec-touch-feedback-shape', '.ytSpecTouchFeedbackShapeHost']
    },
    sel: {
      video: 'video.video-stream',
      adSkip: '.ytp-ad-skip-button-modern, .ytp-skip-ad-button, .ytp-ad-skip-button, .ytp-ad-skip-button-container,' +
        ' .ytp-ad-skip-button-slot button, button[id^="skip-button"], .ytm-skip-ad-button, ytm-skip-ad-button button',
      watchedBar: '.ytThumbnailOverlayProgressBarHostWatchedProgressBarSegment, .thumbnail-overlay-resume-playback-progress,' +
        ' ytm-thumbnail-overlay-resume-playback-renderer [style*="width"]',
      feedItem: 'ytm-rich-item-renderer, ytm-video-with-context-renderer, ytm-compact-video-renderer, ytm-playlist-video-renderer',
      // short labels on a card that mark it as sponsored (285): matched by exact text only
      adLabel: 'badge-shape, .badge-shape-wiz__text, ytm-badge, ytm-badge-supported-renderer, [class*="ad-badge" i], [class*="AdBadge"]',
      menu: 'ytm-menu-service-item-renderer, ytm-menu-navigation-item-renderer, ytm-menu-item, ytm-compact-link-renderer,' +
        ' [role="menuitem"], .menu-item, ytm-bottom-sheet-renderer yt-list-item-view-model,' +
        ' bottom-sheet-container yt-list-item-view-model, ytm-multi-page-menu-renderer yt-list-item-view-model,' +
        ' ytm-account-item-renderer, ytm-setting-generic-category',
      shortsText: 'ytm-pivot-bar-item-renderer, [role="tab"], .scbrr-tab, yt-tab-shape, ytm-chip-cloud-chip-renderer,' +
        ' yt-chip-cloud-chip-renderer, chip-shape',
      stillDialog: 'ytm-confirm-dialog-renderer, yt-confirm-dialog-renderer',
      anyDialog: 'ytm-dialog, tp-yt-paper-dialog, [role="dialog"], .dialog-container',
      autonav: '.ytm-autonav-toggle-button-container',
      playerError: '.ytp-error, ytm-player-error-message-renderer',
      playPause: '.player-control-play-pause-icon, .ytp-play-button, button[aria-label*="ause"]',
      contentRoot: 'ytm-app',
      relatedItem: 'ytm-video-with-context-renderer, ytm-compact-video-renderer',
      byline: '[class*="byline" i], ytm-badge-and-byline-renderer, .subhead',
      ownerLink: 'ytm-slim-owner-renderer a[href], .slim-owner-icon-and-title[href], ytm-video-owner-renderer a[href]',
      cardTitle: '.media-item-headline, h3, h4, [class*="title" i]',
      timeBadge: 'ytm-thumbnail-overlay-time-status-renderer, .badge-shape-wiz__text, badge-shape, [class*="time-status" i]',
      cardMeta: '.media-item-metadata, [class*="metadata" i], ytm-badge-and-byline-renderer',
      cardMenuBtn: 'ytm-menu-renderer button, .media-item-menu button',
      searchInput: 'input.searchbox-input, ytm-searchbox input, input[name="search_query"]',
      searchList: 'ytm-search ytm-section-list-renderer, ytm-section-list-renderer',
      searchShelf: 'ytm-shelf-renderer, ytm-horizontal-card-list-renderer, ytm-rich-shelf-renderer',
      shelfTitle: 'h2, h3, .shelf-header, [class*="title" i]',
      maxresImg: 'img[src*="/maxresdefault"]',
      // batch 6
      // comments / description panels on the watch page (264): mutations in here never touch a list card
      quietZone: 'ytm-engagement-panel, ytm-comment-section-renderer, ytm-comment-thread-renderer, ytm-comments-entry-point-header-renderer',
      // a result that is an auto-generated mix (333): its link carries list=RD…
      mixLink: 'a[href*="list=RD"]',
      mixCard: 'ytm-compact-radio-renderer, ytm-radio-renderer, ytm-compact-playlist-renderer, ytm-playlist-renderer,' +
        ' ytm-video-with-context-renderer, ytm-compact-video-renderer, ytm-rich-item-renderer, yt-lockup-view-model',
      listImg: 'img:not([decoding])',
      playerBox: '#player-container-id'
    },
    // every on-page text the script matches, by language, in one place (382); mode: full = the whole
    // text, start = the text starts with it, any = anywhere. rules.json "text" can append plain words.
    text: {
      still: ['any', ['continue watching', 'still watching', 'still there', 'are you there', 'video paused', '还在看吗', '你还在吗', '继续观看', '仍在观看', '视频已暂停', '繼續觀看', '仍在觀看', '影片已暫停']],
      stillYes: ['full', ['是', '是的', '继续', '继续观看', '继续播放', '繼續', '繼續觀看', '繼續播放', 'yes', 'continue', 'continue watching', 'keep watching', 'i\'m still here', 'still watching']],
      stillNo: ['full', ['否', '不', '取消', '退出', '停止', 'no', 'cancel', 'exit', 'stop', 'dismiss']],
      retry: ['any', ['try again', 'playback id', 'error occurred', '重试', '重新整理', '稍后', '出错', '發生錯誤', '错误']],
      live: ['start', ['LIVE', '直播', '直播中', '正在直播', 'PREMIERE', 'PREMIERES?', '首映', '首播', 'UPCOMING', '即将', '即將', 'SCHEDULED']],
      searchExtra: ['any', ['people also', 'also watched', 'also search', 'for you', 'previously watched', 'related to your search', '人们还', '大家还', '其他人还', '为你推荐', '為你推薦', '相关搜索', '相關搜尋', '你看过', '看過的影片']],
      adLabel: ['full', ['赞助', '贊助', '广告', '廣告', '赞助商广告', '贊助商廣告', 'sponsored', 'ad', 'ads']],
      feedback: ['full', ['help', 'help ?(?:&|and) ?feedback', 'send feedback', 'feedback', 'give feedback', 'report', 'report history', 'report (?:video|playlist|channel|comment|ad|this ad)', 'why this ad\\??', '帮助', '帮助和反馈', '帮助与反馈', '帮助及反馈', '发送反馈', '提供反馈', '反馈', '意见反馈', '举报', '举报记录', '举报视频', '举报播放列表', '举报频道', '說明', '說明與意見回饋', '提供意見', '傳送意見回饋', '提供意見回饋', '意見回饋', '檢舉', '檢舉記錄', '檢舉影片']]
    },
    // search quick filters (125/328): YouTube's own sp values; rules.json "chips" can replace them
    chips: [['全部', ''], ['最新', 'CAI%3D'], ['只看视频', 'EgIQAQ%3D%3D'], ['本周', 'EgIIAw%3D%3D'], ['4–20 分钟', 'EgIYAw%3D%3D'], ['20 分钟以上', 'EgIYAg%3D%3D']]
  };

  function escRe(x) { return String(x).replace(/[.*+?^${}()|[\]\\\/]/g, '\\$&'); }
  /** Matcher for one entry of RULES.text (382), with the words rules.json appends. */
  function textRe(name) {
    var t = RULES.text[name], alts = t[1].slice();
    var add = remote.text && remote.text[name];
    if (add) for (var i = 0; i < add.length; i++) alts.push(escRe(add[i].trim()));
    var src = '(?:' + alts.join('|') + ')';
    if (t[0] === 'full') src = '^' + src + '$';
    else if (t[0] === 'start') src = '^' + src;
    return new RegExp(src, 'i');
  }

  /**
   * Spring easing for CSS linear() (v1.34), sampled from the same under-damped spring as the native
   * Glass.Spring: x(t) = 1 − e^(−ζωt)(cos ωd·t + ζω/ωd · sin ωd·t), settled at t = 1.
   */
  function springLinear(z, n) {
    var w = Math.log(500) / z, wd = w * Math.sqrt(1 - z * z), pts = [];
    for (var i = 0; i <= n; i++) {
      var t = i / n, x = t >= 1 ? 1 : 1 - Math.exp(-z * w * t) * (Math.cos(wd * t) + (z * w / wd) * Math.sin(wd * t));
      pts.push(Math.round(x * 1000) / 1000);
    }
    return 'linear(' + pts.join(',') + ')';
  }
  function sheet() {
    var out = [];
    function rule(list, body) {
      var plain = [], has = [];
      for (var i = 0; i < list.length; i++) (list[i].indexOf(':has(') >= 0 ? has : plain).push(list[i]);
      if (plain.length) out.push(plain.join(',\n') + '{' + body + '}');
      for (var j = 0; j < has.length; j++) out.push(has[j] + '{' + body + '}');
    }
    function pre(list) { return list.map(function (s) { return 'html[data-ytl-perf] ' + s; }); }
    var H = RULES.hide;
    for (var k in H) if (Object.prototype.hasOwnProperty.call(H, k)) rule(H[k], 'display:none!important');
    rule(RULES.adCover, 'opacity:0!important');
    rule(RULES.adCoverPlayer, 'background:#000!important');
    // placeholder height from the screen width (265): 16:9 picture + title block, the real height is remembered (auto)
    rule(pre(RULES.perf.cards), 'content-visibility:auto;contain-intrinsic-size:auto 360px;contain-intrinsic-size:auto min(calc(56.25vw + 112px),720px);contain:layout style');
    rule(pre(RULES.perf.compact), 'content-visibility:auto;contain-intrinsic-size:auto 110px;contain:layout style');
    rule(pre(RULES.perf.noAnim), 'animation:none!important;transition:none!important');
    rule(pre(RULES.perf.noRipple), 'display:none!important');
    rule(RULES.endWall.map(function (x) { return 'html[data-ytl-noendwall] ' + x; }), 'display:none!important');
    // caption style (155): size by transform (no layout change), background opacity
    var cw = RULES.captionWin, cs = RULES.captionSeg;
    out.push('html[data-ytl-subsize="l"] ' + cw + '{transform:scale(1.25);transform-origin:50% 100%}');
    out.push('html[data-ytl-subsize="xl"] ' + cw + '{transform:scale(1.5);transform-origin:50% 100%}');
    out.push('html[data-ytl-subsize="s"] ' + cw + '{transform:scale(.85);transform-origin:50% 100%}');
    out.push('html[data-ytl-subbg="half"] ' + cs + '{background:rgba(8,8,8,.45)!important}');
    out.push('html[data-ytl-subbg="none"] ' + cs + '{background:transparent!important;text-shadow:0 0 3px #000,0 0 2px #000,1px 1px 2px #000}');
    // ---- batch 3 look (each behind its own html attribute, so a setting off means no rule applies) ----
    // design tokens for our own controls (164)
    // v1.23 brand red (DESIGN.md): accent fills, accent-text / dot are the bright ink for text and dots on dark
    out.push(':root{--ytl-accent:#c8102e;--ytl-accent-text:#ff5468;--ytl-dot:#ff5468;--ytl-snack:#2a2a2a;--ytl-surface-1:#121212;--ytl-radius:12px;--ytl-surface:rgba(33,33,33,.96);--ytl-anim:200ms}');
    out.push('html[data-ytl-accent]{--ytl-accent:var(--ytl-accent-pick)}');
    rule(RULES.accentFill.map(function (x) { return 'html[data-ytl-accent] ' + x; }), 'background:var(--ytl-accent)!important;background-color:var(--ytl-accent)!important');
    // pure black (91/v1.15). data-ytl-dark is set by this script (YouTube's own html[dark] is not always
    // there); m.youtube's variable names are hashed per build, so the ones holding dark surface colours are
    // found at run time (amoledScan) and these named ones only cover older / other modules
    out.push('html[data-ytl-amoled][data-ytl-dark]{--yt-spec-base-background:#000!important;--yt-spec-brand-background-solid:#000!important;' +
      '--yt-spec-brand-background-primary:#000!important;--yt-spec-brand-background-secondary:#000!important;' +
      '--yt-spec-general-background-a:#000!important;--yt-spec-general-background-b:#000!important;--yt-spec-general-background-c:#000!important;' +
      '--yt-spec-raised-background:#000!important;--yt-spec-menu-background:#000!important;' +
      'background:#000!important;background-color:#000!important}');
    rule(RULES.amoledBg.map(function (x) { return 'html[data-ytl-amoled][data-ytl-dark] ' + x; }), 'background-color:#000!important');
    // compact list (108): small thumbnail left, text right
    out.push('html[data-ytl-compact] ytm-rich-item-renderer ytm-media-item{display:flex!important;flex-direction:row!important;align-items:flex-start;padding:6px 12px!important;margin:0!important}');
    out.push('html[data-ytl-compact] ytm-rich-item-renderer ytm-media-item>.media-item-thumbnail-container,' +
      'html[data-ytl-compact] ytm-rich-item-renderer ytm-media-item>a:first-child{flex:0 0 42%;max-width:42%;border-radius:8px;overflow:hidden}');
    out.push('html[data-ytl-compact] ytm-rich-item-renderer ytm-media-item>.details{flex:1 1 auto;min-width:0;padding:0 0 0 10px!important;margin:0!important}');
    out.push('html[data-ytl-compact] ytm-rich-item-renderer ytm-media-item .media-channel{display:none!important}');
    out.push('html[data-ytl-compact][data-ytl-perf] ytm-rich-item-renderer{contain-intrinsic-size:auto 120px;contain-intrinsic-size:auto max(96px,calc(23.625vw + 16px))}');
    // uniform cards (106/107/111)
    // a faint inner line keeps a dark thumbnail apart from the black page
    out.push('html[data-ytl-cards] .media-item-thumbnail-container,html[data-ytl-cards] yt-thumbnail-view-model{border-radius:12px;overflow:hidden;box-shadow:inset 0 0 0 1px rgba(255,255,255,.06)}');
    out.push('html[data-ytl-cards] .media-item-headline,html[data-ytl-cards] ytm-media-item h3{display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden;font-weight:500}');
    out.push('html[data-ytl-cards] ' + RULES.sel.watchedBar.split(',').join(',html[data-ytl-cards] ') + '{min-height:4px}');
    out.push('html[data-ytl-cards] ytm-thumbnail-overlay-time-status-renderer,html[data-ytl-cards] .badge-shape-wiz--thumbnail-default{font-weight:600}');
    // dim thumbnails in dark mode (110)
    out.push('html[dark][data-ytl-dimthumb] .media-item-thumbnail-container img,html[dark][data-ytl-dimthumb] yt-thumbnail-view-model img{filter:brightness(.88)}');
    // bigger hit area for the card "more" button without moving anything (122)
    rule(RULES.menuBtn, 'position:relative');
    rule(RULES.menuBtn.map(function (x) { return x + '::after'; }), "content:'';position:absolute;inset:-8px");
    // search extras (70), subscriptions videos only (63), home shelves (61)
    rule(RULES.searchExtras.map(function (x) { return 'html[data-ytl-nosearchx][data-ytl-page="search"] ' + x; }), 'display:none!important');
    rule(RULES.subsPosts.map(function (x) { return 'html[data-ytl-subsvideos][data-ytl-page="subs"] ' + x; }), 'display:none!important');
    rule(RULES.homeShelves.map(function (x) { return 'html[data-ytl-noshelves][data-ytl-page="home"] ' + x; }), 'display:none!important');
    // battery saver (147): animations off even when the smoothness CSS is off
    rule(RULES.perf.noAnim.map(function (x) { return 'html[data-ytl-lowpower] ' + x; }), 'animation:none!important;transition:none!important');
    // system "remove animations" (367): page transitions and our own fades off
    rule(RULES.perf.noAnim.map(function (x) { return 'html[data-ytl-lowmotion] ' + x; }), 'animation:none!important;transition:none!important');
    // very large text (378): card titles get a third line instead of being cut after two
    out.push('html[data-ytl-bigfont] .media-item-headline,html[data-ytl-bigfont] ytm-media-item h3{-webkit-line-clamp:3!important}');
    // update ready (137)
    out.push('html[data-ytl-update] #ytl-gear{position:relative}html[data-ytl-update] #ytl-gear::after{content:"";position:absolute;top:11px;right:11px;width:10px;height:10px;border-radius:50%;background:var(--ytl-dot);box-shadow:0 0 0 2px var(--yt-spec-base-background,#0f0f0f)}');
    // new since the last refresh (v1.29, like NewPipe's feed highlight): one bright-red dot before the title,
    // only on home and only until the next refresh; no animation
    out.push('html[data-ytl-page="home"] [data-ytl-new] h3::before{content:"";display:inline-block;width:8px;height:8px;border-radius:50%;' +
      'background:var(--ytl-dot);margin:0 6px 0 0;vertical-align:middle;position:relative;top:-1px}');
    // search quick filters (125)
    out.push('#ytl-chips{display:flex;gap:8px;overflow-x:auto;padding:8px 12px;scrollbar-width:none}#ytl-chips::-webkit-scrollbar{display:none}' +
      '#ytl-chips a{flex:0 0 auto;padding:6px 12px;border-radius:8px;background:rgba(128,128,128,.18);color:inherit;font:500 13px/18px system-ui,sans-serif;text-decoration:none;white-space:nowrap;' +
      'min-height:44px;box-sizing:border-box;display:flex;align-items:center}#ytl-chips{overscroll-behavior-x:contain}' +
      '#ytl-chips a[aria-current]{background:var(--ytl-accent);color:#fff}');
    out.push('#ytl-gear,#ytl-tools{display:flex;align-items:center;justify-content:center;width:48px;height:48px;background:none;border:0;padding:0;margin:0 2px;color:inherit;fill:none}#ytl-tools{margin:0 0 0 2px}');
    out.push('#ytl-gear svg,#ytl-tools svg{fill:none;stroke:currentColor;stroke-width:2;stroke-linecap:round;stroke-linejoin:round}');
    // snack / undo bar (v1.26): same look as the native one; enters with @starting-style (older WebViews just show it)
    out.push('#ytl-sb{position:fixed;left:12px;right:12px;bottom:calc(64px + env(safe-area-inset-bottom));z-index:2147483646;display:flex;align-items:center;gap:12px;' +
      'background:var(--ytl-snack);color:#f1f1f1;font:400 14px/20px Roboto,system-ui,sans-serif;padding:6px 8px 6px 16px;min-height:52px;box-sizing:border-box;' +
      'border:1px solid rgba(255,255,255,.08);border-radius:12px;box-shadow:0 8px 24px rgba(0,0,0,.55);white-space:normal;max-width:560px;margin:0 auto;' +
      'transform:translateY(0);opacity:1;transition:transform .22s cubic-bezier(.23,1,.32,1),opacity .22s cubic-bezier(.23,1,.32,1)}' +
      '@starting-style{#ytl-sb{transform:translateY(8px);opacity:0}}' +
      '#ytl-sb button{margin-left:auto;flex:0 0 auto;background:none;border:0;color:var(--ytl-accent-text);font:500 15px/20px Roboto,system-ui,sans-serif;padding:4px 8px;margin-top:0;margin-bottom:0;min-height:44px;box-sizing:border-box}');
    // batch 6 (v1.8.0)
    // search: auto-generated mixes (333)
    out.push('html[data-ytl-nomix][data-ytl-page="search"] [data-ytl-searchmix]{display:none!important}');
    // long press feedback (368): a light wash on the card while the finger is held
    out.push('[data-ytl-press]{background-color:rgba(128,128,128,.16)!important;border-radius:12px;transition:background-color .12s}');
    // tools button only with a video (363)
    out.push('#ytl-tools[data-ytl-off]{display:none!important}');
    // empty feed note (326)
    out.push('#ytl-empty{margin:12px;padding:8px 8px 8px 16px;border-radius:12px;background:rgba(128,128,128,.14);font:400 14px/20px Roboto,system-ui,sans-serif;' +
      'color:inherit;display:flex;gap:12px;align-items:center}html[dark] #ytl-empty,html[data-ytl-dark] #ytl-empty{background:var(--ytl-surface-1)}' +
      '#ytl-empty svg{flex:0 0 auto;fill:none;stroke:currentColor;stroke-width:2;stroke-linecap:round;stroke-linejoin:round;opacity:.67}' +
      '#ytl-empty button{margin-left:auto;background:none;border:0;' +
      'color:var(--ytl-accent-text);font:500 15px/20px Roboto,system-ui,sans-serif;padding:8px;white-space:nowrap;min-height:44px;box-sizing:border-box}' +
      'html:not([dark]):not([data-ytl-dark]) #ytl-empty button{color:var(--ytl-accent)}');
    // tap polish (Material 3 / HIG): 44px chip hit area, no grey WebView flash, pressed state on our own buttons
    // one list of our own controls for the press state, "remove animations" (367) and battery saver (147)
    var own = ['#ytl-chips a', '#ytl-gear', '#ytl-tools', '#ytl-sb button', '#ytl-empty button'];
    var ownAll = own.concat(['#ytl-sb', '[data-ytl-press]']);
    function under(attr, list, suffix) { return list.map(function (x) { return 'html[' + attr + '] ' + x + (suffix || ''); }).join(','); }
    out.push(own.join(',') + '{-webkit-tap-highlight-color:transparent;touch-action:manipulation;' +
      '-webkit-user-select:none;user-select:none;-webkit-touch-callout:none;transition:opacity .16s cubic-bezier(.23,1,.32,1),transform .16s cubic-bezier(.23,1,.32,1)}' +
      own.map(function (x) { return x + ':active'; }).join(',') + '{opacity:.72;transform:scale(.96);transition-duration:.1s}' +
      under('data-ytl-lowmotion', ownAll) + ',' + under('data-ytl-lowpower', ownAll) + '{transition:none!important;animation:none!important}' +
      under('data-ytl-lowmotion', own, ':active') + '{transform:none}');
    // scroll containment (NewPipe/M3 sheets): comment & engagement sheets don't chain scroll into the feed behind
    out.push('ytm-engagement-panel,.engagement-panel-content,ytm-comments-sheet-view,.bottom-sheet-content{overscroll-behavior-y:contain}');
    // ---- liquid glass (v1.34): html[data-ytl-glass] (Java sends it off with the 简洁 setting, "remove
    // animations" or battery saver). Frosted bars, glass player buttons, sheets and our toast: backdrop blur +
    // saturate, a translucent gradient, a lit 1px rim and an inner highlight; spring transitions on press.
    // The video picture itself is never filtered; only small controls sit over it.
    var G = 'html[data-ytl-glass]', GG = 'html[data-ytl-glass][data-ytl-glass][data-ytl-glass]';   // GG outranks the pure-black rules
    out.push(':root{--ytl-g-bar:rgba(15,15,15,.64);--ytl-g-bg:rgba(24,24,26,.62);--ytl-g-rim:rgba(255,255,255,.14);--ytl-g-rim-top:rgba(255,255,255,.3);' +
      '--ytl-g-hi:rgba(255,255,255,.14);--ytl-g-lo:rgba(255,255,255,.04);--ytl-g-fx:saturate(180%) blur(18px);--ytl-g-shadow:0 10px 30px rgba(0,0,0,.45);' +
      '--ytl-g-player:rgba(18,18,18,.32);--ytl-g-text:#f1f1f1;--ytl-spring:cubic-bezier(.34,1.36,.64,1)}');
    out.push('@supports (transition-timing-function:linear(0,1)){:root{--ytl-spring:' + springLinear(0.55, 24) + '}}');
    out.push('html[data-ytl-amoled][data-ytl-dark]{--ytl-g-bar:rgba(0,0,0,.62);--ytl-g-bg:rgba(12,12,12,.64)}');
    out.push('html:not([dark]):not([data-ytl-dark]){--ytl-g-bar:rgba(255,255,255,.72);--ytl-g-bg:rgba(255,255,255,.7);--ytl-g-rim:rgba(0,0,0,.09);' +
      '--ytl-g-rim-top:rgba(255,255,255,.95);--ytl-g-hi:rgba(255,255,255,.7);--ytl-g-lo:rgba(255,255,255,.35);--ytl-g-shadow:0 10px 28px rgba(0,0,0,.16);--ytl-g-text:#0f0f0f}');
    var fx = '-webkit-backdrop-filter:var(--ytl-g-fx);backdrop-filter:var(--ytl-g-fx)';
    // top bar and bottom navigation: frosted, a hairline where they meet the page
    out.push(GG + ' .mobile-topbar-header,' + GG + ' ytm-mobile-topbar-renderer .mobile-topbar-header{background:var(--ytl-g-bar)!important;' +
      'background-color:var(--ytl-g-bar)!important;' + fx + ';box-shadow:inset 0 -1px 0 var(--ytl-g-rim)}');
    out.push(GG + ' ytm-mobile-topbar-renderer,' + GG + ' .mobile-topbar-header-background{background:transparent!important;background-color:transparent!important}');
    out.push(GG + ' ytm-pivot-bar-renderer{background:var(--ytl-g-bar)!important;background-color:var(--ytl-g-bar)!important;' + fx + ';box-shadow:inset 0 1px 0 var(--ytl-g-rim)}');
    out.push(G + ' ytm-pivot-bar-item-renderer{position:relative;z-index:1}');
    // the selected tab is one glass lens that travels on a spring and swells a little on the way (set by placeLens)
    out.push('#ytl-lens{position:absolute;left:0;top:5px;bottom:5px;width:64px;border-radius:999px;pointer-events:none;z-index:0;opacity:0;' +
      'background:linear-gradient(180deg,var(--ytl-g-hi),var(--ytl-g-lo));box-shadow:inset 0 1px 0 var(--ytl-g-rim-top),inset 0 0 0 1px var(--ytl-g-rim),0 4px 14px rgba(0,0,0,.22);' +
      'transition:transform .56s var(--ytl-spring),scale .3s cubic-bezier(.23,1,.32,1),opacity .2s;will-change:transform}' +
      '#ytl-lens[data-ytl-moving]{scale:1.1 1.14}html:not([data-ytl-glass]) #ytl-lens{display:none}');
    // player overlay: round glass buttons (prev / play / next, top and bottom icon buttons); the picture stays untouched.
    // `scale` (not transform) so YouTube's own positioning transforms are kept.
    var pb = ['.player-controls-middle .player-control-play-pause-icon', '.player-middle-controls-prev-next-button',
      '.player-controls-middle .icon-button', '.player-controls-top .icon-button', '.player-controls-bottom .icon-button'];
    out.push(pb.map(function (x) { return GG + ' ' + x; }).join(',') + '{border-radius:999px!important;' +
      'background:radial-gradient(circle at var(--ytl-hx,50%) var(--ytl-hy,22%),rgba(255,255,255,.2),rgba(255,255,255,0) 62%),var(--ytl-g-player)!important;' +
      '-webkit-backdrop-filter:saturate(160%) blur(12px);backdrop-filter:saturate(160%) blur(12px);' +
      'box-shadow:inset 0 1px 0 rgba(255,255,255,.3),inset 0 0 0 1px rgba(255,255,255,.12),0 6px 18px rgba(0,0,0,.26);' +
      'transition:scale .52s var(--ytl-spring);-webkit-tap-highlight-color:transparent}' +
      pb.map(function (x) { return GG + ' ' + x + ':active'; }).join(',') + '{scale:.92;transition-duration:.1s}');
    // YouTube's own menus / bottom sheets: the panel turns to glass, its inner wrappers stop painting over it
    out.push(GG + ' .yt-spec-bottom-sheet-layout{background:var(--ytl-g-bg)!important;background-color:var(--ytl-g-bg)!important;' + fx + ';' +
      'box-shadow:inset 0 1px 0 var(--ytl-g-rim-top),inset 0 0 0 1px var(--ytl-g-rim),var(--ytl-g-shadow)!important}' +
      GG + ' .yt-spec-bottom-sheet-layout__bottom-sheet-renderer-container,' + GG + ' .yt-spec-bottom-sheet-layout__bottom-sheet-layout-header-wrapper,' +
      GG + ' .yt-spec-bottom-sheet-layout__bottom-sheet-layout-content-wrapper{background:transparent!important;background-color:transparent!important}');
    // our own controls: glass toast, chips, top-bar buttons and the empty-feed note
    out.push(G + ' #ytl-sb{background:var(--ytl-g-bg);color:var(--ytl-g-text);' + fx + ';border:0;border-radius:16px;' +
      'box-shadow:inset 0 1px 0 var(--ytl-g-rim-top),inset 0 0 0 1px var(--ytl-g-rim),var(--ytl-g-shadow);' +
      'transition:transform .5s var(--ytl-spring),opacity .22s cubic-bezier(.23,1,.32,1)}' +
      '@starting-style{' + G + ' #ytl-sb{transform:translateY(16px) scale(.9);opacity:0}}' +
      'html[data-ytl-glass]:not([dark]):not([data-ytl-dark]) #ytl-sb button{color:var(--ytl-accent)}');
    out.push(G + ' #ytl-chips a:not([aria-current]){background:linear-gradient(180deg,var(--ytl-g-hi),var(--ytl-g-lo));box-shadow:inset 0 1px 0 var(--ytl-g-rim-top),inset 0 0 0 1px var(--ytl-g-rim)}' +
      G + ' #ytl-chips a[aria-current]{background:linear-gradient(180deg,rgba(255,255,255,.18),rgba(255,255,255,0) 60%),var(--ytl-accent);box-shadow:inset 0 1px 0 rgba(255,255,255,.35),0 4px 12px rgba(200,16,46,.3)}');
    out.push(G + ' #ytl-empty{background:linear-gradient(180deg,var(--ytl-g-hi),var(--ytl-g-lo));box-shadow:inset 0 1px 0 var(--ytl-g-rim-top),inset 0 0 0 1px var(--ytl-g-rim);border-radius:16px}');
    out.push(G + ' #ytl-gear,' + G + ' #ytl-tools{border-radius:999px}' +
      G + ' #ytl-gear:active,' + G + ' #ytl-tools:active{background:radial-gradient(circle at var(--ytl-hx,50%) var(--ytl-hy,40%),var(--ytl-g-hi),var(--ytl-g-lo) 70%);' +
      'box-shadow:inset 0 1px 0 var(--ytl-g-rim-top),inset 0 0 0 1px var(--ytl-g-rim)}');
    // press: sinks to .94 at once, springs back past its size and settles (no dimming: the glass lights up instead)
    var ownG = own.map(function (x) { return G + ' ' + x; });
    out.push(ownG.join(',') + '{transition:transform .52s var(--ytl-spring),background-color .16s}' +
      ownG.map(function (x) { return x + ':active'; }).join(',') + '{opacity:1;transform:scale(.94);transition-duration:.1s}');
    return out.join('\n');
  }
  var CSS = sheet();

