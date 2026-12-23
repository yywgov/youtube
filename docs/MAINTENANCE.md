# 一维视频 YiWei 维护说明

给以后改这个项目的人（包括自动维护任务）看的仓库内说明（433）。不含任何密钥或个人环境信息。

## 结构
- `app/src/main/assets/ytlite.js`：注入到 m.youtube.com 的页面脚本（去广告钩子、Shorts/反馈/按钮行隐藏、续播、SponsorBlock、列表过滤、纯黑模式等）。
  **它是构建产物**：源码在 `src/js/NN-名字.js`，按文件名顺序逐字拼接（仍是一个 IIFE）。改 `src/js` 后运行 `node tools/build-js.js`；CI 用 `--check` 核对两者一致。
- Java：`app/src/main/java/com/google/android/youtube/pro/`
  - `MainActivity` 生命周期与组装；`FrameRate` 高刷/帧率；`Links` 外部链接解析；`SettingsPage` 原生设置页（含设置搜索）；`PlayerTools` 月亮按钮播放工具；`PlaybackService` 前台服务、媒体会话、通知；`Updater` 一键更新；`RemoteRules` 远程规则；`Prefs`/`PrefsModel` 设置；`Logic` 纯 Java 小函数（有 JUnit）；`Ui` 设计 token 与底部弹层（颜色只能写在这里）。
  - `webview/`：`AdBlocker` 网络拦截、`WatchPageFilter` 观看页流式改写、`WebAppInterface` JS 桥。
- `rules/rules.json`：远程规则（额外隐藏选择器、广告字样、拦截路径、搜索快捷筛选）。改动后必须 `sha256sum rules.json | cut -d' ' -f1 > rules.json.sha256` 并把 `version` 加 1，CI 会检查。

## 不能动的东西
- `applicationId com.yywgov.ytlite`、`signer/` 下的签名、仓库名：动了就无法覆盖升级。
- SharedPreferences 的 key 一个都不改名；需要改含义时用 `Prefs.migrate` 里的幂等迁移。新增设置 key 必须同时登记到 `PrefsModel` 三组白名单和 `tests/js/batch4.test.js` 的 ADDED 表（契约测试会拦）。
- 问题报告里设置转储的 `app` 字段保持 `"YiWei"`；旧设置 key（包括已删功能的）读取不报错；UA、媒体会话标签、诊断头里的 ASCII 名 `YiWei` 也不改。显示名用 `R.string.app_name`（一维视频）。
- 页面脚本调用的桥方法必须在 `WebAppInterface` 里有（契约测试 + CI 用 dexdump 核对发布包）。
- 不加回：下载器、Gemini/AI、画中画、亮度/音量手势、缩放、10 倍速、踩数、小红心、开发者模式、Shorts、点赞/分享按钮行、反馈/帮助/举报入口；以及 v1.15.0 删掉的睡眠定时/定时关闭、备份与恢复、自启动/保活引导、息屏低画质（用户 2026-11-06 决定）。

## 测试
- JS：`cd tests/js && npm ci && npm test`（node --test + jsdom，测试经 `window.ytl._` 访问内部函数）；`npm run coverage` 打印覆盖率摘要。
- Java：`tools/junit.sh path/to/android.jar` 本地跑 `app/src/test` 的 JUnit（只测纯 Java 类）；CI 跑 `./gradlew testReleaseUnitTest`。
- 契约测试（`tests/js/batch4.test.js`）：51 个 v1.5.1 设置 key 不改名、新 key 只增不改且在 PrefsModel 白名单（v1.15 起白名单只用于识别已知 key 和问题报告的设置转储，不再有备份导入导出）；jsConfig 与脚本 cfg 默认值一致；断言 importJson/restoreDefaults/undoSnapshot 等备份恢复方法已不存在；SponsorBlock 类别两端一致。
- v1.15 测试：`tests/js/v115.test.js`（纯黑模式、切后台不换画质、启动推迟任务、SponsorBlock 延后）与 JUnit `V115Test`（prefsSchema 3 只清已删功能的残留状态、schema 1/2/新装都到 3、已删设置 key 仍是已知 key、通知摘要无睡眠键）。
- 文案：`node tools/lint-copy.js`（中英文间空格、全角标点、省略号；只警告）。
- CI（`.github/workflows/gradle.yml`）顺序：规则检查 → 页面脚本一致性 → 文案检查 → JS 测试 + 覆盖率 → 压缩脚本并对压缩版再跑测试 → JUnit + 构建 → 发布包桥方法检查 → 签名（文件名取自 Gradle 写出的 `app/build/version.txt`，tag 构建必须与 tag 一致）→ tag 时发 Release。

## 发版
1. main 上测试全过、CI 通过。
2. 写中文更新说明（会成为 tag 注释，也是 App 内「本次更新」的内容）。
3. `tools/release.sh X.Y.Z notes.txt`：打注释 tag、推送、等 Release 出现 `YiWei-X.Y.Z.apk`（及 `.sha256`），再把 `app/build.gradle` 的 `baseVersion` 调到下一个次版本并推送。
4. App 内「检查更新」读 GitHub 最新 Release，按 versionName 比较；安装包用 GitHub digest 或 `.sha256` 校验，并比对签名证书。

## Windows 版（windows/，2026-12-10 起）
- 独立单文件 exe（.NET 8 + WPF + WebView2，加载 m.youtube.com），说明见 `windows/README.md`。**和安卓共用同一份页面脚本**：改 `src/js` 两边一起生效；
  Windows 只有胶水 `windows/src/YiWei.Windows/web/bridge.js`（安卓 Java 桥 → `chrome.webview.postMessage`）。
- 给脚本新增桥方法时：要么加进 `bridge.js` 的 calls 列表并在 `MainWindow.Handle` 里处理，要么加进 Windows 契约测试的「不做」名单；新增设置 key 时同步
  `windows/src/YiWei.Core/Settings.cs` + `JsConfig.cs`（契约测试会拦）。改 `AdBlocker.java` 的名单要同步 `NetBlock.cs`。
- tag 规则：安卓 `vX.Y.Z`，Windows `win-vX.Y.Z`。安卓 App 内更新读 `releases/latest`，所以 **Windows 发布一律 `--latest=false`**，
  `windows.yml` 发布后核对 latest 仍是安卓 `v*` 且有 .apk，否则自动改回并报错。`gradle.yml` 只响应 `v*` tag、忽略 `windows/**`；`windows.yml` 只响应 `win-v*`。
- Windows 测试：`cd windows && dotnet test tests/YiWei.Core.Tests`；jsdom 里的 `tests/js/windows-bridge.test.js` 随 `npm test` 一起跑。

## 依赖
`.github/dependabot.yml` 每月为 Gradle、tests/js 的 npm、GitHub Actions 开更新 PR，走同一套 CI，不自动合并。

## 个人自用精简（v1.10.0 起删掉的功能）
这个 App 只给自己用，下面这些已删除；想要回来，按原编号从 git 历史（v1.9.0 / v1.14.0 tag）找回即可。
它们的设置 key 全部保留在 PrefsModel 白名单里（读取不报错，退回旧版本不丢设置）。
### v1.15.0 删除（用户 2026-11-06 决定，不要加回）
- 息屏最低画质（lowQualityBg）：切后台不再换画质，修复切后台约 5 秒断播。
- 整套睡眠定时：`SleepTimer`、淡出、本视频结束/播完 N 个停止、一键睡眠模式、无操作保护、夜间提示、剩余时间角标、通知睡眠键与 +N 分钟键、睡眠模式桌面快捷方式。
- 备份与恢复：导出/导入（文件、剪贴板）、恢复默认、10 秒撤销快照。
- 自启动/保活引导：只保留静默的电池优化检查。
- 重开后提示继续（resumePrompt）。
- 原声音轨开关（origAudio）：改为恒开。
- 镜像下载：更新和远程规则只走 GitHub。
- prefsSchema 3 幂等清理以上功能残留的状态 key（sleepState、lastSnapshot 等）。
### v1.10.0–v1.13.0 删除
- A-B 循环（152）、播放列表随机/顺序（153，YouTube 列表面板自带）、屏幕方向锁定与「记住屏幕方向」（132/388，系统「自动旋转」重复；key orientLock/orientRemember 不再读取）。
- 键盘快捷键（133）。
- 横屏时播放器不占满（387，key landscapeLayout 不再读取）。
- 设置里只删了行、行为照旧按已存的值：打开搜索时弹出键盘（searchFocus）、未登录时记住观看进度（resumeLocal）。
- 合并成一行（key 不变）：网页字号 = fontFollow + fontLarge；夜间提示 = nightPrompt + nightStart/End；下拉刷新 = lightRefresh + refreshCount；
  隐藏已看完 = hideWatched + seenMin + hideWatchedRelated；搜索结果只留视频和频道 = hideSearchExtras + hideSearchMix（映射在 PrefsModel，JUnit Round2Test）。
- 强调色：只在不是品牌红时出现「改回品牌红」一行（v1.23 起品牌色为红 #C8102E，旧默认蓝 #2F6BFF 视同品牌红）。备份只存文件（剪贴板恢复保留，兼容以前的剪贴板备份）。
- 「记录与隐私」卡、开源许可弹窗、数据页说明脚注、睡眠页只读「当前」行删除；问题报告并入「诊断」页。
- 保活跳转只保留 ColorOS/OPPO 组件。

## 界面设计系统（v1.23–v1.27 重设计）
- 颜色只写在 `Ui.java`：品牌红填充 `DEFAULT_ACCENT #C8102E`，深底上的红色文字/图标/小红点 `ACCENT_INK #FF5468`；表面三级 `surface()` / `sheetBg()` / `chipBg()`。旧默认蓝 `#2F6BFF` 视同品牌红（`Logic.isDefaultAccent`），`accent` key 不改名。
- 字号用 `Ui.Type`（TITLE_L/TITLE_M/BODY_L/BODY_M/LABEL_L/LABEL_M/CAPTION/NUMERAL），只用 400/500；会变的数字 `Ui.tnum`。
- 图标：`node tools/icons/gen-icons.mjs` 从 `tools/icons/kubai/`（Kubai Icons，MIT）和 `tools/icons/material/`（Material Symbols Rounded，Apache-2.0）生成 drawable；顶栏两个注入按钮的 path 也由它打印。启动器图标不在此脚本（见下一条）。
- 启动器图标（v1.36 起）：**图标 B「折纸飘带播放键」**（用户 2026-12-11 选定）。源与生成脚本在维护环境 `/workspace/work/icon-irregular/`（`render.py` 的 `cand_B` 是唯一画法，`build_icon.py` 从 2048px 渲染重新导出全部图标资源；预览 `mask_preview_v1362.py` 模拟 ColorOS 圆角方形/圆形遮罩并量安全区）。
  **v1.36.2 起（2026-12-13，用户授权我自行决定）= 自适应图标 + 白色实色背景层**：`mipmap-anydpi-v26/app_icon(_round).xml` 的 background 为 `@color/icon_bg`（#FFFFFF，values/colors.xml），foreground `mipmap-*/ic_launcher_fg.png`（108dp，三角不透明部分距中心 ≤28.4dp = 66dp 安全区半径的 86%，阴影 ≤31.8dp；为光学居中整体右移 0.025 画布单位，外框中心偏右 2dp），monochrome `drawable/ic_launcher_monochrome.xml`（三折面剪影，与前景同大同位，主题图标恢复）。传统 `mipmap-*/app_icon.png` = 白色圆角方底（44dp、圆角 10dp、淡阴影）+ 红三角，`app_icon_round.png` = 白色圆底 + 红三角。
  **背景层永远不能透明**：1.36.0 背景层透明 → ColorOS/Launcher3 遮罩时填黑；1.36.1 去掉自适应只留透明 PNG → ColorOS 主题仍给未适配应用套黑色圆角底板（用户 OPPO Find X7 Ultra 真机截图）。CI「Launcher icon」步骤（aapt2）要求：app_icon / app_icon_round 有 anydpi-v26 的 adaptive-icon、背景是颜色资源、有 monochrome、前景 PNG 存在；`tests/js/v1362.test.js` 守着安全区、居中、白底和说明。
  透明裸图标保留为 `mipmap-*/app_icon_bare.png`（与 1.36.1 的传统 PNG 逐字节相同）：App 内一律用 `Ui.appIcon`（读 app_icon_bare 的 xxxhdpi，按 61·72/(48·81) 加透明边），不要用 `loadIcon`（会拿到白底自适应图标）；Android 12+ 启动画面 `drawable-v31/splash_icon.xml` = app_icon_bare 四周 inset 20.5%（启动画面不显示白底板）。通知小图标 `ic_stat_yiwei` 仍为白色圆角三角（未改）。
- 弹层：`Ui.sheet`（`Ui.Sheet` 是 Dialog，dismiss 带退出动画、可拖动关闭）；确认 `Ui.confirmSheet`、表单 `Ui.formSheet`、多开关 `Ui.switchSheet`、多行编辑 `Ui.dialog`。不要为界面新开 Activity（onStop 会影响后台播放）。
- 动效：只动 transform/opacity，曲线 `Ui.easeOut()/drawer()`，时长常量在 Ui；`Prefs.animationsOff()` 时全部为 0。信息流和滚动不加动画。
- v1.28：弹层退出动画期间吞掉触摸（双击只执行一次），`Ui.dismissAll` 在 Activity 销毁时关闭弹层，旋转后弹层宽度跟随（`Logic.sheetWidthPx`）；播放工具不会叠开两个；更新同一时间只下载一个；播放唤醒锁每 30 分钟续期（`Logic.wakeRenewMs`）。诊断页三个「复制…记录」并为「复制完整日志」。注入 CSS 里自有控件的按压/减少动效/省电规则由一张列表生成（`own`），不要再手写重复规则；SVG 线性图标统一用 `lineIcon()`（02-helpers）。
- v1.29：刷新后首页「新视频」红点（`markNew`，与最近 3 次刷新首屏比较，跟随「下拉刷新」里的刷新提示开关，无新 key；localStorage 仍是 ytl_home_hist）；登录自己掉了时一条提示条（JS `loginLostCheck` + localStorage `ytl_was_in`，桥方法 `loginLost`；打开过 /logout 或 Google Logout 页 10 分钟内不提示，`Logic.isSignOutUrl`）。

- v1.36：视觉打磨（清单 docs/ui-polish-2026-12.md，U1–U10）。品牌红填充一律用 `Ui.accentFill`（竖向静态渐变 #DC1C38→#C8102E→#A80B30，按下 #B8122F→#8C0640）/ `Ui.accentFillH`（进度条），自选强调色仍平涂；`ACCENT_PRESSED` 已删。`TEXT_TERTIARY` #8E8E8E、`HINT` #969696、`HANDLE` #6E6E6E（对比度由 v136 测试按 WCAG 计算）。分组标题左距 32dp（= 行文字），设置行左右 16dp，弹层行左右 24dp，提示条 16dp 圆角，触控区 ≥ 48dp（全屏播放工具按钮 48dp + 4dp 内缩）。

## 液态玻璃（v1.34）
- 开关：设置 → 外观与交互 →「界面效果：液态玻璃 / 简洁」，key `glassUi`（布尔，默认开，新增 key 已登记 PrefsModel 与契约测试）。实际生效 = `Prefs.glassOn()`：开关开 且 系统没关动画 且 不在省电模式；否则原生和网页都退回 v1.33 的简洁样式。jsConfig 里 `glass` 是生效值，页面据此设 `html[data-ytl-glass]`。
- 原生 `Glass.java`：`Surface`（半透明渐变本体 + 顶部内高光 + 上亮下暗 1px 边 + 跟手指的高光点，靠 Drawable.setHotspot）、`Knob`/`Track`（开关旋钮过轨时鼓成透明透镜；滑块拇指按住变宽透镜，`setSplitTrack(false)`）、`LensBar`（倍速分段：选中项是一枚弹簧滑动的透镜，Android 13+ 移动中用 AGSL RuntimeShader 做边缘折射，静止时移除 RenderEffect）、`Spring`（`Logic.spring`，阻尼 0.55–0.7）。颜色 token 仍只在 Ui.java（GLASS_*）。
- 真模糊：底部弹层和 `Ui.dialog` 在 Android 12+ 且系统允许跨窗口模糊（`WindowManager.isCrossWindowBlurEnabled`，省电时系统会关）时用 `FLAG_BLUR_BEHIND` + `setBlurBehindRadius`（24dp，分 5 步渐变，不逐帧改窗口）；不支持时本体更不透明（模拟）。RenderEffect 只能模糊视图自身内容、读不到背后，所以背景模糊走窗口模糊。设置页卡片、提示条、悬浮小胶囊是静态模拟玻璃（不做实时效果，滚动零开销）。
- 网页：`01-rules.js` 末尾 glass 段（顶栏、底栏、播放器按钮、YouTube 底部菜单、#ytl-sb/#ytl-chips/#ytl-empty/顶栏按钮），`backdrop-filter: saturate() blur()` 只出现在 `html[data-ytl-glass]` 下（v134 测试会拦），视频本身不加任何滤镜；YouTube 元素按压用 `scale` 属性不覆盖它自己的 transform。底栏透镜 `placeLens`（15-login-theme.js 15b），只在选中项/项数/宽度变化时读一次布局；手指高光 `glassDown`（只在按住玻璃按钮时每帧一次 rAF）。浅色网页有一套浅色玻璃变量。未做 SVG feDisplacementMap 折射（无法在真机确认 WebView 性能）。
- v1.35 加固：`Glass.rampBlur` 带代际号（`cancelBlur`），新一轮渐变或弹层关闭会作废还在排队的旧步骤（防止打开中途关闭时模糊被晚到的步骤调回去）；弹层/对话框在 Android 12+ 用 `Glass.watchBlur` 监听系统跨窗口模糊开关，被系统关掉时本体换成更不透明的模拟值、遮罩换回普通浓度，关闭时 `unwatchBlur`；`MainActivity.onResume` 发现「移除动画」/玻璃生效状态变了就重发 `ytl.cfg`（省电已有广播）；开关旋钮高光改为缓存单位渐变+矩阵，不再每帧 new Shader。契约测试 tests/js/v135.test.js。v1.35 起 CI 发版时把 APK 的 SHA-256 追加到 Release 说明末尾（`SHA-256（YiWei-X.Y.Z.apk）：…`），`Logic.cleanNotes` 会去掉这一行，App 内「本次更新」不显示（V135Test）。
- **v1.35.1 性能热修（用户真机反馈「更新后非常卡顿，播放也卡顿」，OPPO Find X7 Ultra 120Hz）**：网页端彻底不再模糊/不加动效——删掉所有 `backdrop-filter`、底栏滑动透镜 `#ytl-lens`/`placeLens`、手指高光 `glassDown`（rAF）、`--ytl-spring`/`springLinear`、YouTube 底部菜单与 #ytl-sb/#ytl-chips/#ytl-empty 的玻璃样式；`html[data-ytl-glass]` 下只剩纯色半透明顶栏/底栏（不模糊）和播放器按钮的纯色半透明圆底（无模糊、无阴影、无过渡）。「界面效果」默认改为「简洁」（`PrefsModel.defBool(glassUi)=false`），`prefsSchema` 升到 4：升级时删除已存的 glassUi 一次（回到默认简洁），之后用户再选液态玻璃会保留。液态玻璃仍可选，但只影响原生控件；原生窗口模糊只在弹层/对话框打开期间生效。WebView 层类型、渲染优先级、video 元素样式、PlaybackService 在 v1.34/v1.35 都没动过（已核对）。契约测试 tests/js/v1351.test.js（页面样式表不许出现 backdrop-filter/blur(/will-change/透镜/弹簧，玻璃规则不许 transition/transform/filter，播放器按钮无阴影）+ JUnit V1351Test。**以后不要在网页端加 backdrop-filter、持续动画或叠在视频上的滤镜。**

## 起播提速：请求无广告位的播放信息（v1.37）
- 问题：点视频后黑屏数秒。YouTube 的 player 回复里有广告位（adSlots/adPlacements）时，视频服务器（SABR）会按广告时长约 80% 先不给首批媒体数据（backoff）。只在回复里删/改名广告键（`07-ad-removal.js` 的 JSON.parse/fetch 钩子、`WatchPageFilter`）挡得住广告显示，挡不住这段等待。模拟器（API 34、WebView 113）实测 v1.36.2 点视频→画面前进中位数约 10.9 s，13/13 次分到广告位。
- 做法：
  - 请求侧：`07-ad-removal.js` 钩 `JSON.stringify`，在页面序列化（YouTube 之后自己 gzip）之前把 player 请求的 `params` 设为 `NOAD_PARAMS = 'eAFgAQ'`。识别：/youtubei/v1/player 是 `{context, videoId, playbackContext}`；get_watch 是外层 `{context, playerRequest:{videoId, playbackContext}}`（`playerReqOf`，2877d1c 修过：get_watch 的 context 在外层）。回复侧去广告原样保留（第二道防线）。
  - 整页加载：`WatchPageFilter` 原生抓 /watch 时用 `Logic.watchFetchUrl` 把 `pp=` 设为同一值（WebView 地址栏的 URL 不变）。
  - fetch 钩子：`PRUNE_URL` 命中的回复改为 TransformStream 边收边改名（`renameChunk` 只扣住结尾可能是半个 `"adSl…` 的尾巴），get_watch 里先到的 player 部分不再等整包。
  - 远程规则可选 `playerParams`（`[A-Za-z0-9_-]{0,40}`，空串 = 关闭请求侧；页面 `00-head-config.js` 与原生 `RemoteRules.applyPlayerParams` 两边都读）。YouTube 若让这个值失效/出错，优先改 rules.json 而不是发版。**v1.38 起改读 `noAdParams`，`playerParams` 只给 1.37.0 用且必须一直保持 `""`（见下节）。**
  - Java 常量 `Logic.NOAD_PARAMS` 与脚本里的值由 v137 测试保持一致；测试 `tests/js/v137.test.js`、JUnit `V137Test`。
- 发版前实测（2026-12-22，perf-cmp run4，5 台模拟器）：候选包 46/46 个 player/get_watch 请求带 eAFgAQ，回复 0/46 有广告位，0 次 backoff；点视频→画面前进中位数 2.8 s（n=7，1.7–6.7 s），同批 v1.36.2 为 19.8 s（14/14 分到广告位）。整页加载带 pp= 后 HTML 里没有广告键（v1.36.2 有、靠改名），无 backoff；整页加载/冷启动链接打开耗时与 v1.36.2 相当（不同批次，未见改善也未见变差）。模拟器上 LOGIN_REQUIRED（机房 IP 被要求登录）对新旧版本同样出现，与 params 无关。
- 共用脚本：Windows 版下次构建也会带上这段（未单独在 Windows 上测）。
- 测量方法：临时工作流 perf-cmp（见维护环境 /workspace/work/perfcmp/harness：cmp.py 通过 WebView DevTools 拦截 player/get_watch 请求体看 params、读回复里的广告键、解析 SABR 控制回复里的 backoff；推 `perf-cmp/<label>` 分支触发，结果推到 `perf-cmp-out-<label>-jN`，用完删分支）。

## 播着播着没声音：eAFgAQ 带来的 muteOnStart（v1.38）
- 现象（2026-12-23 用户 OPPO 真机，v1.37.0）：播着播着突然没声。
- 根因：`eAFgAQ` 是 YouTube 首页静音预览用的播放上下文，服务器回复里会带 `playerConfig.audioConfig.muteOnStart: true`（brave-youtube-fix README「Keep your volume」一节有同样结论：只要用这个上下文就有该标志，去掉字段 12 也照样静音）。v1.37.0 只在 `'playing'` 时把元素 `v.muted=false` 一次（每个视频一次），播放器内部仍是静音状态，之后切清晰度/后台低画质/息屏/续播下一个时把静音重新写回元素 → 中途没声。
- 止血（不发版）：rules.json v2 设 `playerParams: ""`（2026-12-23），1.37.0 一天内拉到后不再发无广告位请求（起播慢回 1.36 水平，但有声）。**这个键以后一直保持 `""`**，因为 1.37.0 不会去掉 muteOnStart。
- 修法（v1.38.0）：
  - `07-ad-removal.js`：请求侧记下改过 params 的 videoId（最近 30 个，`noteNoAd`）；`rebuildPR` 里 `unmuteStart` 只对这些视频、以及页面自己的第一份 `ytInitialPlayerResponse`（`firstPR`，即整页加载的观看页）删掉 `muteOnStart`。`YAHI…` 开头的 params（YouTube 首页静音预览）不改、不记。
  - 原生：`WatchPageFilter` 带 `pp=` 抓观看页时，`Logic.watchRenameKeys` 在广告键之外加 `muteOnStart`（改名为 `muteOnStart_ytl`，流式与整读两条路径）。
  - 声音保护（`11-player-events.js`，`unmuteMain`）：观看页主视频在播放中变成静音（`volumechange`）或以静音开始播放（`'playing'`，不再限每个视频一次），就用 `movie_player.unMute()` + `v.muted=false` 恢复。广告期间（`adMuted`/`adNow()`）不动；1.5 s 内有触摸/按键的静音算用户的，本视频不再动（`muteFix.user`）；每个视频最多 6 次；音量从不改（睡眠淡出、音量均衡用它）。日志 tag `unmute`。
  - 远程规则键改名 `noAdParams`（`Logic.NOAD_RULE_KEY`），1.38 起不读 `playerParams`；`noAdParams: ""` = 关闭请求侧。
  - 测试 `tests/js/v138.test.js`、JUnit `V138Test`；`v137.test.js` 的远程规则用例改为 `noAdParams`。
- 证据（2026-12-23）：GitHub runner 上直接取 `m.youtube.com/watch?v=dQw4w9WgXcQ`，不带 pp 的 ytInitialPlayerResponse 的 audioConfig 没有 muteOnStart；带 `pp=eAFgAQ` 的有 `"muteOnStart": true`（其余字段相同）。临时工作流 probe（.probe/probe.py，已删）。
- 模拟器实测（2026-12-23，perf-cmp/audio5，API 34，结果摘要在维护环境 /workspace/work/perfcmp/audio5-summary.md）：runner 上只有 dQw4w9WgXcQ 能播（其余 LOGIN_REQUIRED），每 3 s 采样 ~12.5 分钟（前台→HOME→息屏→续播链）。v1.37.0+eAFgAQ（2 台）：解析后的 player response 带 muteOnStart，`movie_player.isMuted()` 整个视频都是 true，元素只是被 'playing' 取消了一次静音；续播到下一个视频时元素变成 muted。候选包（3 台）：请求带 eAFgAQ、muteOnStart 被删（unmuteStart=1），isMuted() false，下一个视频元素不静音，音频解码字节持续增长；一台里声音保护触发 1 次。1.36.2 也偶发「播放器内部静音、元素有声」（1/2 台），说明这个不一致状态以前就会随机出现，eAFgAQ 让它每个视频都出现。没测到的：真机、能完整播放的续播下一个视频、换清晰度/息屏后元素被重新静音的那一刻（模拟器 150 s 窗口内元素未被重新静音）。脚本 /workspace/work/perfcmp/harness-audio/（audio.py，推 `perf-cmp/<label>` 触发）。
