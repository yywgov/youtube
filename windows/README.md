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

## 启动速度（win-v1.0.1 起）
用户反馈 win-v1.0.0「加载很慢」后做的排查与改动（CI 实测见下表）：
- **打包**：单文件不压缩（`EnableCompressionInSingleFile=false`）。压缩包每次启动都要把用到的程序集（CoreLib、PresentationFramework、PresentationCore …几十 MB）在内存里解压后才能开窗口；
  不压缩时直接从 exe 映射。WPF 不支持裁剪（NETSDK1168），所以不裁剪。
  win-v1.0.2 起：**不再 ReadyToRun**（同机复测只让窗口首帧快约 60 ms、首页完成在波动范围内，却多 19 MB）；**不带 Windows Forms**（自包含的 Windows Desktop 运行库会把整个 WinForms 打进来，
  约 23 MB；按程序集引用核对，本程序用到的 WPF / WebView2 / .NET 程序集都不引用它，见 csproj 的 `YiWeiUnused`，`-p:YiWeiKeepAll=true` 可打全量版对比）。exe 192 MB → 约 150 MB。
  原生 DLL（8.2 MB：D3DCompiler_47 4.7、wpfgfx、PresentationNative、PenImc、vcruntime、WebView2Loader）仍需每个版本首次启动解压一次到 `%TEMP%\.net\YiWei`：WPF 不能从 bundle 里加载它们，而且每个都要用（硬件渲染着色器编译、触屏输入），之后复用。
  不做 framework-dependent：exe 会小到约 1 MB，但要另装 .NET 8 桌面运行库，没装时程序打不开。
- **WebView2**：浏览器进程在 `App.OnStartup` 一开始就创建（`WebEnv`），与 WPF 建窗口并行；以前要等窗口 Loaded 之后才开始。用户数据仍在 `%LocalAppData%\YiWei\WebView2`。
  关闭 SmartScreen 信誉检查（`IsReputationCheckingRequired=false`：程序内只开 YouTube / Google 登录，其它网站都交给默认浏览器）。
- **首个请求**：PREF cookie（`app=m`）与注入脚本注册并行；需要写 cookie 时写完再读一次确认，保证第一个请求就带上它、直接落在 m.youtube.com（CI 记录的首屏导航链只有一跳 `m.youtube.com/`，没有 302 到 www）。
- **网络拦截**：本来就只为拦截名单注册 WebResourceRequested 过滤器（没有 `*`），视频流、页面、缩略图不经过程序；回调里只做字符串匹配，无 IO、无锁。未改。
- **远程规则 / 更新检查 / SponsorBlock**：本来就在首页加载完 8 秒后（或用到时）后台进行，带缓存与超时，不挡首屏。未改。
- **系统媒体控制（SMTC）+ 任务栏按钮**：改到首页加载完、界面空闲时再初始化（它要加载很大的 WinRT 投影），之前的页面状态会补发。
- **诊断日志**：写文件改为后台线程排队写，页面消息和启动步骤不再等磁盘。
- **首屏**：窗口一出来就显示静态的「一维视频 / 正在打开 YouTube…」（无动画），网页在首个页面 DOMContentLoaded 时再显示（最多等 10 秒），不再先看到一块空白。
- **注入脚本**：与安卓同一份（压缩后约 90 KB），只有一个节流的 MutationObserver，挂在内容根节点，后台时断开；无 backdrop-filter、无持续动画。未改（安卓不受影响）。
- **启动计时**：每次启动在 `logs\diag.log` 写一行 `[startup]`：进程启动后 main（托管代码开始）/ env（Edge 进程就绪）/ window（窗口首帧）/ webview / navStart / dom / shown / navDone / content（首页最大内容绘制）毫秒数，以及首页之前的导航链。慢的时候看这一行就知道慢在哪一段。

| windows-latest 实测（毫秒，自进程启动） | 窗口首帧 | WebView2 就绪 | 首页 DOM | 首页完成 | 首页主要内容 | exe 字节 |
|---|---|---|---|---|---|---|
| win-v1.0.0 方式（压缩、无 R2R），热启动 2 次 | 929 / 968 | 890 / 925 | 1293 / 1287 | 1315 / 1439 | 未测 | 73,181,390 |
| win-v1.0.1 方式（不压缩 + R2R + 全量），热启动 2 次，与下一行同一台机器 | 338 / 360 | 530 / 529 | 1008 / 891 | 1044 / 926 | 1197 / 1040 | 191,977,542 |
| **win-v1.0.2**（不压缩、无 R2R、不带 WinForms），热启动 2 次 | 405 / 405 | 562 / 575 | 983 / 872 | 1018 / 907 | 1183 / 1050 | 149,903,965 |
| 不压缩、无 R2R、全量（只差 WinForms），热启动 2 次 | 430 / 419 | 605 / 598 | 985 / 958 | 1023 / 995 | 1212 / 1136 | 173,101,599 |
| win-v1.0.1，冷启动（构建机第一次运行） | 1490 | 2289 | 2839 | 2947 | 3290 | |
| win-v1.0.2，冷启动（构建机第一次运行） | 1343 | 1985 | 2559 | 2662 | 2935 | |

（1.0.2 行来自 run 48613119382；1.0.1 冷启动来自 1.0.1 发版时的 run，不是同一台机器。不带 WinForms 对启动时间没有影响，只省体积。）
构建机（CI 的 Windows 虚拟机、未登录、美国机房网络）不代表用户电脑：真机上网络（代理）、杀毒软件扫描、磁盘速度都会有影响，以 diag.log 的 `[startup]` 行为准。
CI 的 `windows/ci/smoke.ps1` 每次构建跑 1 次冷启动 + 2 次热启动，结果作为 notice 显示在公开的 run 页面；main 上还会对比「1.0.1 方式（R2R + 全量）」和「全量无 R2R」两种打包。
最后一次热启动还做「桌面巡检」（`--tour`，用 DevTools 协议发真实键盘 / 鼠标输入）：设置窗口开关、右键卡片菜单、频道页网格（两种宽度）、搜索列表宽度、观看页布局、M/K/L/F/Esc、鼠标后退键、Ctrl + L，结果也在 notice 里。

## 桌面适配（win-v1.0.2 起）
自审清单见仓库 `docs/windows-audit.md`（W1–W34）。
- **排版**（`web/desktop.css`，只给 Windows，bridge 在文档开始时放进页面；只用静态 CSS：无 backdrop-filter、无动画 / 过渡、不对视频及其祖先用 transform / filter，单测守着）：
  - 去掉 m.youtube 自带的全部磨砂模糊（底栏 blur(24px) 等，滚动时每帧重模糊），底栏改不透明纯色，三个按钮居中。
  - 视频网格（首页、订阅、频道「视频」）改为 CSS Grid：每列至少 288 px、最大 2000 px 居中、缩略图在上文字在下（开「首页紧凑列表」时每列 400 px 横卡）。CI：1028 px 宽 3 列、1534 px 宽 4 列。
  - 单列列表（搜索、历史、播放列表、稍后观看）最大 1000 px 居中。
  - 观看页沿用 YouTube 自己的横屏分栏（左视频+标题、右相关列表），只把视频高度限制在窗口高度减 168 px 以内（保持全宽，播放器内留黑边），全屏时不限。
  - 鼠标悬停：卡片浅色底、圆形图标按钮、底栏按钮，只变颜色。
- **鼠标**：右键视频卡片 = 安卓长按菜单（共享脚本只在桥上有 `desktop: true` 时响应右键，安卓不变；设置可关）；侧键后退 / 前进；网页其他地方的右键菜单去掉了「检查 / 打印 / 另存为 / 二维码 / 分享」。
- **键盘**（设置 →「外观与交互」→「键盘与鼠标」有完整列表）：空格 / K 播放暂停、J / L 快退快进 10 秒、F 视频全屏、M 静音（只在观看页、不在输入框里）；Esc 退出全屏；F11 窗口全屏；
  Alt + ← / → 后退前进；Ctrl + L 打开剪贴板里的 YouTube 链接；F5 刷新；Ctrl + , 设置；Ctrl + 滚轮缩放。
- **稳定**：页面进程崩溃 / 无响应 → 回到原视频原秒数并提示（2 分钟内最多 3 次，之后给「重新加载」按钮）；Edge 浏览器进程退出 → 程序自动重开一次；
  断网 → 「连不上 YouTube」页面 +「重试」，网络恢复时 / 每 20 秒自动重试；再次启动 exe（可带 YouTube 链接）→ 已开的窗口到前台并打开链接（命名管道，仅当前用户）。不注册系统链接打开方式。
- **窗口**：标题栏随网页明暗（按颜色亮度判断）；位置按每台显示器的工作区校正（拔掉显示器、L 形多屏空角、标题栏跑到屏幕上方都会移回来），显示器变化时也检查。
- **更新器**：断点续传（部分文件以期望 SHA-256 命名，7 天内保留）、3 次重试、30 秒无数据算断线、进度百分比；大小、exe 头「MZ」、SHA-256 任一不符都不替换。

## 发版与更新（与安卓隔离）
- Windows 版 tag：`win-vX.Y.Z`（注释 tag，内容即中文更新说明）。版本号来自 tag；main 上的构建为 `X.Y.Z-dev.N`。
- 工作流 `.github/workflows/windows.yml`（windows-latest）：共享 JS 测试（原版 + 压缩版）→ 0 错 0 警构建 → xUnit → 单文件发布 → 启动冒烟与启动计时（1 冷 + 2 热）→
  tag 时 `gh release create ... --latest=false`，资产只有 `YiWei-Windows-X.Y.Z.exe` 和 `.exe.sha256`，发布说明末尾写 SHA-256。
- **安卓更新器读的是 `releases/latest`**（取 tag 去掉 v 当版本、取第一个 .apk 资产）。所以 Windows 发布**永远不标 latest**；工作流发布后会核对
  `releases/latest` 仍是 `v*` 且带 .apk，若不是就自动改回最新的安卓发布并让任务失败。安卓工作流只响应 `v*` tag 并忽略 `windows/**` 的改动；`win-v*` 不会触发安卓构建。
- Windows 更新器只读 releases 列表里 `win-vX.Y.Z`、非草稿、非预发布、带同名 exe 的发布；下载后必须与 GitHub 资产 digest 和 `.sha256` 一致（两者都有时必须相同，都没有则拒绝安装），
  然后把正在运行的 exe 改名为 `.old`、放入新版、带 `--updated` 重启（新进程等旧进程退出），下次启动删除 `.old`。启动后每天静默查一次，有新版只在齿轮上显示红点。
  win-v1.0.2 起下载可续传、自动重试 3 次；1.0.0 / 1.0.1 用的是它们自带的旧下载器（无续传），资产名不变所以照样能升级。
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
| 长按视频卡片菜单 | ✅ 触屏长按 + 鼠标右键 | 设置「右键视频卡片弹出快捷菜单」可关 |
| 下拉刷新 / 首页刷新出新视频 | ✅ F5（同样的完整 / 轻量刷新和新视频提示） | |
| 液态玻璃 / 界面效果 | ❌ 不做 | v1.35.1 起网页端不模糊；Windows 恒为简洁，连 YouTube 自带的模糊也去掉（win-v1.0.2） |
| 字号跟随系统 | ❌ 用 Ctrl + 滚轮缩放 | |
| 屏幕刷新率、横竖屏、电池省电降画质 | ❌ 手机专属 | |
| 全屏 | ✅ 视频全屏占满整个屏幕；F11 窗口全屏，Esc 退出 | |
| 窗口记忆尺寸 / 位置 / 最大化 | ✅ | 按每台显示器工作区校正（win-v1.0.2） |
| 高 DPI | ✅ Per-Monitor V2 | |
| App 内更新（SHA-256） | ✅ 只看 win-v* | |
| 登录 YouTube、掉线提示 | ✅ / 提示条改为页面内提示 | Google 是否放行 WebView2 登录未在真机验证 |
| 诊断日志、问题报告 | ✅ 本地日志、页面自检、拦截次数 | 没有「复制问题报告」，可直接打开日志文件 |
| 渲染进程崩溃恢复（242） | ✅ 回到原视频原秒数 | 另有断网提示页、浏览器进程退出自动重开（win-v1.0.2） |
| 键盘快捷键 | ✅ 播放器键、Ctrl + L 等 | 安卓 v1.10 删了它的快捷键；Windows 是桌面必需（win-v1.0.2） |
