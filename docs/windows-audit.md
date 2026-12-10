# 一维视频 Windows 版自审清单（win-v1.0.2）

范围：`windows/`（WPF + WebView2 单文件 exe）、它注入的 `web/bridge.js` / `web/desktop.css`、与 Windows 有关的共享脚本、CI（`.github/workflows/windows.yml`、`windows/ci/smoke.ps1`）。
基线：win-v1.0.1（exe 191,719,459 字节，不压缩 + ReadyToRun）。
证据来源：代码阅读、本地 `dotnet build` / xUnit / jsdom、沙箱 Chromium 实测 m.youtube.com（桌面 UA + `PREF app=m`，未登录）、CI windows-latest 上的启动冒烟与「桌面巡检」（`--tour`：用 DevTools 协议发真实键盘 / 鼠标输入，结果写在公开 run 页的 notice 里）。
严重度：高 = 影响使用或可能丢数据 / 崩溃；中 = 明显体验问题；低 = 打磨。状态：✅ 已修、⏸ 推迟（写明理由）、ℹ️ 核实无需改。

| 编号 | 类别 | 问题 | 证据 | 严重度 | 处理 |
|---|---|---|---|---|---|
| W1 | 体积 / 性能 | ReadyToRun 多 19 MB | 1.0.1 CI：首页完成 R2R 863–988 ms vs 无 R2R 855–1071 ms；本轮同机复测见 README「启动速度」 | 中 | ✅ 去掉 R2R（`PublishReadyToRun=false`）。复测：窗口首帧热启动慢约 60 ms，首页完成差 40–90 ms，在同机波动范围内；19 MB 换 0.06 s 不值 |
| W2 | 体积 | 自包含 Windows Desktop 运行库把整个 Windows Forms 打进了 WPF 程序（约 23 MB） | 发布目录：System.Windows.Forms 13.6 MB、.Design 5.6 MB、.Primitives 3.0 MB 等；用 System.Reflection.Metadata 扫程序集引用：WPF / WebView2.Wpf / 本程序都不引用它们（只有 WinForms 自身、WindowsFormsIntegration、PresentationUI=XPS 查看器、VB / 设计器门面引用） | 中 | ✅ csproj 目标 `YiWeiLeaveOutUnused*` 把它们移出 bundle 和 deps.json（`-p:YiWeiKeepAll=true` 可对比）。WebView2 的 WinForms 包装（39 KB）因在包的 deps 里保留。CI 冒烟打开设置窗口、WPF 右键菜单验证无缺失程序集 |
| W3 | 体积 / 首启 | 单文件每个版本首次启动要把原生 DLL 解压到 `%TEMP%\.net\YiWei` | 读 bundle 清单（/workspace/work/bundlels.py）：7 个原生文件 8.2 MB：D3DCompiler_47_cor3 4.7 MB、wpfgfx 2.0、PresentationNative 1.2、WebView2Loader ×2 0.3、PenImc 0.15、vcruntime 0.12 | 低 | ⏸ 无法再小：WPF 不能从 bundle 内加载原生库，D3DCompiler 是 WPF 硬件渲染编译着色器用的，PenImc 是触屏 / 触控笔输入用的，删任何一个都会退回软件渲染或触屏崩溃。只在每个新版本第一次启动解压一次 |
| W4 | 体积 | 能否 framework-dependent（不自带运行库） | exe 会降到约 1 MB，但要求用户另装 .NET 8 Desktop Runtime（约 55 MB 安装包），没装时只弹系统对话框、程序打不开 | — | ⏸ 不采用：用户要的是「一个 exe 直接能用」，多一步安装且以后 .NET 补丁要自己装 |
| W5 | 体积 | 重新开压缩可回到 ~60 MB | 1.0.1 已测：压缩包每次启动在内存解压几十 MB 程序集，首页慢 0.3–0.5 s | — | ℹ️ 保持不压缩（速度优先，用户此前反馈「加载很慢」） |
| W6 | 流畅 | m.youtube.com 自带的磨砂模糊：底栏 `ytm-pivot-bar-renderer.frosted-glass { backdrop-filter: blur(24px) }`、徽章 / 播放器按钮 / 底部菜单 blur(4–16px)，滚动时每帧重模糊 | 抓取 m.youtube 的 c3 样式表：24 处 backdrop-filter；沙箱 Chromium 实测底栏 blur(24px) | 高 | ✅ desktop.css 全局 `backdrop-filter: none !important`，底栏改为不透明纯色（深色 #0f0f0f / 纯黑 #000 / 浅色 #fff）。CI 巡检：频道页 `blur:0` |
| W7 | 流畅 | 滚轮滚动 | Chromium 平滑滚动默认开，程序没有关它，也没有拦截 wheel；卡顿主要来源是 W6 | 中 | ✅ 随 W6 解决；未加任何滚动脚本（不劫持 wheel） |
| W8 | 桌面体验 | 宽窗口像拉长的手机页：横屏 ≥931 px 时 m.youtube 把卡片变成 200×112 小图横排，列宽由 YouTube 脚本按像素写在每张卡片上；底栏 3 个按钮散在整宽 | c3 样式表 `ytm-media-item:not([use-vertical-layout])` 横屏规则；沙箱截图 1400 px：4 列小横卡 | 高 | ✅ desktop.css：视频网格改 CSS Grid（`auto-fill, minmax(288px,1fr)`，最大 2000 px 居中，开「首页紧凑列表」时 400 px 横卡），卡片上图下文；单列列表（搜索 / 历史 / 播放列表）最大 1000 px 居中；底栏三个按钮居中。CI：1028 px 宽 3 列、1534 px 宽 4 列，卡片缩略图 16:9 |
| W9 | 桌面体验 | 观看页 | CI 巡检：m.youtube 横屏本身就是左侧视频+标题、右侧相关列表（<1280 px 时 256 px，≥1280 px 时 500 px）；但在低而宽的窗口 / 超宽屏视频高度可超出窗口，标题被挤到下面 | 中 | ✅ 只限高：`.player-size` 保持 100% 宽、16:9，`max-height: 100vh - 168px`（播放器内部留黑边），全屏时（bridge 标 `html[data-ytlw-fs]`）和假全屏时不生效。不动 video 及其祖先的 transform / filter |
| W10 | 鼠标 | 没有悬停反馈 | — | 低 | ✅ `@media (hover:hover) and (pointer:fine)`：卡片浅色底、圆形图标按钮、底栏按钮；只变颜色，无过渡 |
| W11 | 鼠标 | 卡片快捷菜单只有触屏长按 | 设置说明「仅触屏」 | 中 | ✅ 右键视频卡片 = 长按菜单（稍后观看 / 不感兴趣 / 本地隐藏 / 不再显示此频道）。共享脚本只在桥上有 `desktop: true` 时响应右键（安卓桥没有这个字段，契约测试 + jsdom 测试确认安卓无变化）；设置页可关。CI 巡检：真实右键 → 「card menu opened」 |
| W12 | 鼠标 | 鼠标侧键后退 / 前进 | WebView2 是否自带不确定；WPF 收不到 WebView 子窗口里的鼠标消息 | 中 | ✅ 页面里拦下 3/4 号键（按下和抬起都 preventDefault，避免浏览器再走一次），抬起时让程序 GoBack / GoForward，各只一次 |
| W13 | 键盘 | 没有播放器快捷键；Esc 在网页有焦点时退不出 F11 窗口全屏（WebView 有焦点时 WPF 只收到带修饰键 / F 键这类「加速键」） | 读 MainWindow.OnKey | 中 | ✅ 页面层：空格 / K 播放暂停，J / L ±10 秒，F 视频全屏，M 静音（只在观看页、不在输入框、无 Ctrl/Alt）；Esc 交给程序退出 F11；Ctrl+L 打开剪贴板里的 YouTube 链接（程序层和页面层各接一次，谁先收到谁处理）；设置页「键盘与鼠标」列出全部 |
| W14 | 桌面体验 | 网页自带右键菜单里有「检查」「打印」「另存为」「二维码」「分享」 | — | 低 | ✅ ContextMenuRequested 里去掉，保留复制 / 粘贴 / 后退 / 刷新等 |
| W15 | 稳定 | 页面进程崩溃 / 无响应时只 Reload：回到的不是原视频进度；无响应反复触发会无限重载 | 读 ProcessFailed | 高 | ✅ 回到原视频原秒数（`watch?v=…&t=…s`，同安卓 242），页面里提示「已自动恢复」；2 分钟内最多 3 次，超过显示「重新加载」页面（CrashGuard，单测） |
| W16 | 稳定 | Edge 浏览器进程退出后窗口成死屏 | 未处理 BrowserProcessExited | 高 | ✅ 自动重启自身一次并回到原视频；2 分钟内再次退出显示「重新打开」按钮页 |
| W17 | 稳定 | 断网时显示 Chromium 自带错误页，不会自己恢复 | NavigationCompleted 失败只记日志 | 中 | ✅ 网络类错误（找不到地址 / 断开 / 超时 / 连接重置等，单测）显示「连不上 YouTube」原生页 +「重试」，网络恢复事件和每 20 秒自动重试，成功后自动回到页面。自己的 www→m 跳转取消（OperationCanceled）不算 |
| W18 | 稳定 | 单实例：再次启动只把窗口提到前面，命令行带的 YouTube 链接丢了 | 读 App.OnStartup（EventWaitHandle 只传「显示」） | 中 | ✅ 命名管道（仅当前用户可连）把链接交给已运行的窗口打开；只接受 https 的 YouTube 地址（单测）；保留 1.0.x 的「显示」事件兼容。按要求不注册 youtube 链接默认打开方式 |
| W19 | 稳定 / 安全 | bridge.js 注释里写着占位符名：程序替换时注释里也被替换，若设置里有含 `*/` 的屏蔽词，整个桥脚本语法错误、去广告全失效 | 本地复现：替换后 `Invalid or unexpected token` | 高 | ✅ 注释不再出现占位符；jsdom 测试：屏蔽词含 `*/`、`</script>` 仍正常，三个占位符各只出现一次 |
| W20 | 日志 | 非 UI 线程的未处理异常、未观察的 Task 异常不进日志 | 读 App | 中 | ✅ AppDomain.UnhandledException / TaskScheduler.UnobservedTaskException 写 diag.log 并立即落盘 |
| W21 | 窗口 | 标题栏颜色只认 `#ffffff` 一个值 | 读 Handle("pageTheme") | 低 | ✅ 按亮度判断（#000 / #0f0f0f / #fff / rgb()，单测）；首帧前默认深色 |
| W22 | 窗口 / 多显示器 | 位置恢复只和「虚拟桌面外接矩形」比：L 形多屏的空角、标题栏在屏幕上方、窗口比显示器大时都会放到看不见的地方 | 读 WindowPlacement.FitInto | 中 | ✅ 按每台显示器工作区（物理像素，EnumDisplayMonitors）判断：标题栏至少 160×24 px 在某台显示器上且不比它大，否则移到重叠最多 / 最近的显示器并缩到其内；显示器插拔 / 分辨率变化时也检查（MonitorFit，单测 5 组） |
| W23 | 窗口 | 最小尺寸 | 已有 480×360（主窗口）、640×420（设置） | 低 | ℹ️ 保持；m.youtube 在 480 px 宽仍是正常手机排版 |
| W24 | 更新器 | 192 MB 下载无续传、无重试；每次启动删整个 updates 目录 | 读 Updater | 高 | ✅ Range 续传（206 且起点一致才追加，200 从头，416 丢弃，单测）；部分文件名带期望 SHA-256 前 16 位，换版本不会接错；3 次尝试、30 秒无数据算断线；启动只清 7 天前的部分文件；进度显示百分比和「接着上次的 x MB」 |
| W25 | 更新器 | 校验失败不替换 | 原本已是：digest 与 .sha256 都对上才装 | 高 | ✅ 加查 exe 头「MZ」（防下到 HTML 错误页），任何不符都删掉下载文件、不动正在用的 exe |
| W26 | 更新器 | 1.0.0 / 1.0.1 能否升到 1.0.2 | 读旧版 PickNewest：只认 tag `win-vX.Y.Z`、非草稿非预发布、资产名 `YiWei-Windows-X.Y.Z.exe` + `.sha256`；工作流按这两个名字上传（契约测试 Older_versions_find_the_new_release_assets） | 高 | ✅ 名字一致。注意：旧版自带的是旧下载器（无续传），从 1.0.0 / 1.0.1 升级这一次没有续传；HttpClient 20 秒超时只管到响应头（ResponseHeadersRead），大文件本身不受限 |
| W27 | 更新器 | exe 放在没有写权限的目录（如 Program Files）时无法替换 | 原本已提示新版下载位置 | 低 | ⏸ 维持提示；个人自用，exe 一般在用户目录 |
| W28 | 可访问性 | 设置里的开关 / 下拉框 / 按钮没有可读名称，读屏只读「复选框」 | 读 Ui.Row | 中 | ✅ 每行右侧控件 AutomationProperties.Name = 行标题、HelpText = 说明；更新进度为 live region；提示页标题作为名称 |
| W29 | 可访问性 | Windows 高对比度主题下原生窗口仍强制深色配色 | 读 Ui.Dark | 低 | ⏸ 推迟：个人自用、未开高对比度；改动牵涉全部原生控件配色 |
| W30 | 高 DPI | Per-Monitor V2 清单已在；WebView2 自己处理 DPI | 读 app.manifest | 低 | ℹ️ 不改；跨不同缩放比例显示器拖动需真机确认（见文末） |
| W31 | 代码质量 | MainWindow 700+ 行混着恢复、输入、页面逻辑；可测逻辑散在窗口里 | — | 低 | ✅ 恢复 / 断网 / Ctrl+L / 右键菜单移到 MainWindow.Desktop.cs，单实例到 SingleInstance.cs；纯逻辑放 YiWei.Core/Desktop.cs（链接、颜色、错误分类、CrashGuard、InstanceMessage、MonitorFit）并补单测 |
| W32 | 测试 / CI | 冒烟只测首页能否注入 | — | 中 | ✅ CI 巡检（最后一次热启动）：设置窗口开关、真实右键开卡片菜单、频道页网格（两种宽度）、搜索列表宽度、观看页布局（两种宽度）、真实按键 M/K/L/F/Esc、鼠标后退键、Ctrl+L；结果写在 run 页 notice。打包对比改为：发布版 vs 1.0.1 方式（R2R+全量）vs 全量无 R2R |
| W33 | 桌面体验 | 未登录 / 登录后的首页、订阅页 | CI 与沙箱都未登录，首页是「搜索视频，开启 YouTube 之旅」空页；网格规则在频道「视频」页（同一个 rich grid 组件）验证 | 中 | ⏸ 登录后首页 / 订阅页的网格需真机确认（规则按组件写，不按页面写） |
| W34 | 播放 | 后台 / 最小化续播、媒体键 | 1.0.0 起已有（启动参数关后台节流 + SMTC），本轮未改 | — | ℹ️ 仍需真机确认 |

## 发布结果
- win-v1.0.2：https://github.com/yywgov/youtube/releases/tag/win-v1.0.2（tag 指向 cf9c678，CI run 48616890360 通过，未标 latest；releases/latest 仍是安卓 v1.35.1）。
- YiWei-Windows-1.0.2.exe 149,908,026 字节，SHA-256 `1259ea4cd832023f971fd875c94d915bdfa92224c43050c1d046ce8c0818add3`（下载后自算，与 .sha256 和说明一致）。
- 同机对比（main run 48615134959，热启动 2 次，ms，首页内容出现）：1.0.2 1347 / 1504；1.0.1 打包方式 1309 / 1472；窗口首帧 564 / 582 vs 509 / 495。体积 191,985,734 → 149,908,061 字节（−22%）。

## 不做（按要求或不合适）
- 注册 youtube 链接的默认打开方式：不做，不改系统默认。
- 托盘常驻、开机自启：未要求，不做。
- 任何 backdrop-filter、持续动画、作用于 video 及其祖先的 transform / filter：一律不加（v1.35.1 规则）；desktop.css 有单测守着。
- 360 / 联想等无关内容：不加。

## 仍需真机确认
1. 登录后的首页 / 订阅页网格与悬停（W8、W10、W33）。
2. 真实鼠标侧键、滚轮手感（W7、W12）。
3. 低矮窗口 / 超宽屏的观看页限高（W9）。
4. 拔掉第二块显示器后重开窗口的位置（W22）。
5. 从 1.0.1 应用内升级到 1.0.2（W26），以及 1.0.2 之后中断再续传（W24）。
6. 断网页与自动恢复（W17）、页面崩溃恢复（W15，可在任务管理器结束 msedgewebview2 渲染进程来试）。
