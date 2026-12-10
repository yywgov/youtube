# 一维视频 Windows 版

安卓版「一维视频」的 Windows 桌面版：一个独立的单文件 exe（win-x64，自带 .NET 8 运行库），用微软 WebView2 显示 `m.youtube.com`，
注入的是**和安卓版同一份页面脚本**（`src/js/` → `app/src/main/assets/ytlite.js`），去广告、隐藏 Shorts / 反馈、续播、SponsorBlock、列表过滤、纯黑模式等行为与手机一致。
不属于、也不共用「一维PC工具箱」的任何代码。

## 运行要求
- Windows 10 1809 及以上 / Windows 11，64 位。
- Microsoft Edge WebView2 运行时（常青版 Evergreen）。Windows 11 自带；缺失时程序会提示，并打开微软官方下载页
  <https://developer.microsoft.com/microsoft-edge/webview2/>。安装包里不带任何第三方二进制，也不带 WebView2 运行时本身。
- 数据在 `%LocalAppData%\YiWei`（设置 `settings.json`、登录状态 `WebView2\`、日志 `logs\diag.log`、远程规则缓存）。

## 为什么是 m.youtube.com 而不是 www.youtube.com
共享脚本是按移动版页面（`ytm-*` 元素）写的，用 www 就得再写一套桌面版选择器和逻辑——两份会越走越偏，违背「一份源码」。
移动版页面也更轻，滚动和播放更顺（流畅优先）。代价是桌面上排版偏手机风格。
注意：桌面浏览器直接打开 m.youtube.com 会被 302 跳回 www（2026-12 实测），所以程序启动时给 `.youtube.com` 写入 `PREF` cookie 的 `app=m`
（首次运行同时写 `f6=400` 深色主题，和安卓一致），并把站内跳到 www 的地址改写回 m（登录 / 账号 / embed 等路径除外，同一地址 5 秒内不重复改写防止循环）。

## 结构
- `src/YiWei.Core`（net8.0，无界面）：设置模型（key 名、类型、默认值与安卓 `Prefs`/`PrefsModel` 一致）、给页面脚本的 config（与安卓 `Prefs.jsConfig` 同一组 key）、
  网络拦截名单（与安卓 `AdBlocker.java` 相同）、SponsorBlock 哈希前缀查询、远程规则 SHA-256 校验、更新器选版本逻辑、窗口位置校验。
- `src/YiWei.Windows`（WPF + WebView2）：主窗口、`web/bridge.js`（把安卓的 `window.YTL` Java 桥换成 `chrome.webview.postMessage`，只有胶水，没有页面逻辑）、
  系统媒体控制（SMTC）、设置窗口、更新器。
- 页面脚本不复制：csproj 直接把 `app/src/main/assets/ytlite.js` 和 `adkeys.json` 作为嵌入资源；CI 用与安卓相同的 `tools/minify-js.js` 压缩，并让 jsdom 测试再跑一遍压缩版后才打包。
- `tests/YiWei.Core.Tests`（xUnit）：除逻辑单测外，有读取安卓源码的契约测试——config key 必须与脚本 `cfg` 和安卓 `jsConfig` 完全一致、共享设置默认值与安卓一致、
  拦截名单与 `AdBlocker.java` 一致、脚本调用的每个桥方法要么由 `bridge.js` 转发并在 `MainWindow.Handle` 里处理、要么在「Windows 不做」名单里。
- `tests/js/windows-bridge.test.js`：在 jsdom 里把 `bridge.js` + 共享脚本一起跑，确认脚本在 Windows 桥上正常启动。

## 发版与更新（与安卓隔离）
- Windows 版 tag：`win-vX.Y.Z`（注释 tag，内容即中文更新说明）。版本号来自 tag；main 上的构建为 `X.Y.Z-dev.N`。
- 工作流 `.github/workflows/windows.yml`（windows-latest）：共享 JS 测试（原版 + 压缩版）→ 0 错 0 警构建 → xUnit → 单文件发布 → 启动冒烟 →
  tag 时 `gh release create ... --latest=false`，资产只有 `YiWei-Windows-X.Y.Z.exe` 和 `.exe.sha256`，发布说明末尾写 SHA-256。
- **安卓更新器读的是 `releases/latest`**（取 tag 去掉 v 当版本、取第一个 .apk 资产）。所以 Windows 发布**永远不标 latest**；工作流发布后会核对
  `releases/latest` 仍是 `v*` 且带 .apk，若不是就自动改回最新的安卓发布并让任务失败。安卓工作流只响应 `v*` tag 并忽略 `windows/**` 的改动；`win-v*` 不会触发安卓构建。
- Windows 更新器只读 releases 列表里 `win-vX.Y.Z`、非草稿、非预发布、带同名 exe 的发布；下载后必须与 GitHub 资产 digest 和 `.sha256` 一致（两者都有时必须相同，都没有则拒绝安装），
  然后把正在运行的 exe 改名为 `.old`、放入新版、带 `--updated` 重启（新进程等旧进程退出），下次启动删除 `.old`。启动后每天静默查一次，有新版只在齿轮上显示红点。
- 本地发版：确认 main 上 Windows 工作流通过后 `git tag -a win-vX.Y.Z -F notes.txt && git push origin win-vX.Y.Z`，再把 `windows/Directory.Build.props` 的默认版本调到下一个。

## 功能对应（安卓 → Windows）
| 安卓 | Windows | 说明 |
|---|---|---|
| 去广告：页面脚本（playerResponse 清理、fetch/XHR/JSON 钩子、CSS） | ✅ 同一份脚本 | |
| 去广告：网络层拦截（AdBlocker） | ✅ WebView2 WebResourceRequested | 名单与安卓一致（契约测试）；只为名单内地址注册过滤器，视频流不经过程序 |
| 观看页 HTML 原生改写（WatchPageFilter） | ❌ 不做 | 拦截整页响应会拖慢每次打开视频；脚本里的 ytInitialPlayerResponse / JSON.parse 钩子已覆盖同一数据 |
| 远程规则（rules.json + SHA-256） | ✅ 隐藏选择器、广告字样等交给脚本 | 远程 `blockPaths` 暂不应用到网络拦截 |
| SponsorBlock（哈希前缀、类别、缓存、重试） | ✅ | |
| 设置页 5 组 + 关于与诊断 | ✅ 同名分组、同 key、同默认值 | 手机专属行不显示（见下） |
| 齿轮按钮（网页顶栏）打开设置、更新红点 | ✅ | 也可 Ctrl + , |
| 后台 / 息屏连播（前台服务 + 唤醒锁） | ✅ 最小化 / 被遮挡照常播放与续播；「播放时不让电脑睡眠」（默认开，屏幕可照常关闭） | 关闭窗口即退出，不做托盘常驻 |
| 通知栏 / 锁屏媒体控制、耳机按键 | ✅ Windows 系统媒体控制（媒体键、音量浮层里的播放卡片、蓝牙耳机键）+ 任务栏缩略图上一个 / 播放暂停 / 下一个 | 通知栏「快退快进 / 稍后观看」按钮、耳机多击不做 |
| 月亮按钮播放工具（倍速微调、单曲循环、黑屏、触控锁） | ❌ 不做 | 播放器自带倍速 / 循环；黑屏、触控锁是手机场景 |
| 长按视频卡片菜单 | ✅ 仅触屏 | 鼠标请用 YouTube 自己的 ⋮ 菜单 |
| 下拉刷新 / 首页刷新出新视频 | ✅ F5（同样的完整 / 轻量刷新和新视频提示） | |
| 液态玻璃 / 界面效果 | ❌ 不做 | v1.35.1 起网页端不模糊；Windows 恒为简洁 |
| 字号跟随系统 | ❌ 用 Ctrl + 滚轮缩放 | |
| 屏幕刷新率、横竖屏、电池省电降画质 | ❌ 手机专属 | |
| 全屏 | ✅ 视频全屏占满整个屏幕；F11 窗口全屏，Esc 退出 | |
| 窗口记忆尺寸 / 位置 / 最大化 | ✅ | 显示器拔掉后回到主屏居中 |
| 高 DPI | ✅ Per-Monitor V2 | |
| App 内更新（SHA-256） | ✅ 只看 win-v* | |
| 登录 YouTube、掉线提示 | ✅ / 提示条改为页面内提示 | Google 是否放行 WebView2 登录未在真机验证 |
| 诊断日志、问题报告 | ✅ 本地日志、页面自检、拦截次数 | 没有「复制问题报告」，可直接打开日志文件 |
