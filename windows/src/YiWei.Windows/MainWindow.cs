using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using YiWei.Core;

namespace YiWei.Windows;

/// <summary>
/// The one window: a WebView2 showing m.youtube.com with the shared page script, plus the native parts the
/// script expects from its host (Android: MainActivity + WebAppInterface + PlaybackService).
/// </summary>
internal sealed partial class MainWindow : Window
{
    public const string RuntimePage = "https://developer.microsoft.com/microsoft-edge/webview2/";

    private readonly WebView2 web = new() { DefaultBackgroundColor = System.Drawing.Color.Black };
    private readonly Grid root = new();
    private readonly StackPanel notice = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 560 };
    // static "opening" text while Edge starts and the first page loads (no animation: v1.35.1 rule)
    private readonly StackPanel loading = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly System.Windows.Threading.DispatcherTimer revealTimer = new() { Interval = TimeSpan.FromSeconds(10) };
    private bool revealed, mediaReady;
    private readonly MediaControls media;
    private readonly SponsorService sponsor = new();
    private readonly string sharedScript, bridgeTemplate, desktopCss;
    private readonly List<string> adKeys;
    private readonly string? startUrl;
    private readonly SmokeRun? smoke;
    private string? scriptId;
    private string remoteRules = "{}";
    private bool background, appFullscreen, pageFullscreen;
    private WindowState preFullState;
    private WindowStyle preFullStyle;
    private ResizeMode preFullResize;
    private string currentVideo = "";
    private SettingsWindow? settingsWindow;
    private int blockedToday;
    private DateTime blockedDay = DateTime.Today;
    private DateTime lastRedirect = DateTime.MinValue;
    private string lastRedirectUrl = "";

    public Settings S { get; }
    public CoreWebView2? Core => web.CoreWebView2;
    public string WebViewVersion { get; private set; } = "无法读取";
    public string MediaStatus => media.Status;
    public int BlockedToday => blockedDay == DateTime.Today ? blockedToday : 0;

    public MainWindow(Settings settings, string? startUrl, SmokeRun? smoke)
    {
        S = settings;
        this.startUrl = startUrl;
        this.smoke = smoke;
        Title = JsConfig.AppName;
        Width = 1280;
        Height = 800;
        MinWidth = WindowPlacement.MinWidth;
        MinHeight = WindowPlacement.MinHeight;
        Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/app.ico"));
        Ui.Dark(this);
        loading.Children.Add(Ui.Text(JsConfig.AppName, 22, true));
        var sub = Ui.Sub("正在打开 YouTube…");
        sub.FontSize = 14;
        sub.Margin = new Thickness(0, 10, 0, 0);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        loading.Children.Add(sub);
        ((FrameworkElement)loading.Children[0]).HorizontalAlignment = HorizontalAlignment.Center;
        root.Children.Add(loading);
        // the web view stays hidden (but loading) until the first page has its DOM, so the window never shows a
        // blank black area while Edge starts; 10 s at most
        web.Visibility = Visibility.Hidden;
        root.Children.Add(web);
        root.Children.Add(notice);
        notice.Visibility = Visibility.Collapsed;
        Content = root;
        revealTimer.Tick += (_, _) => Reveal();

        remoteRules = S.RemoteRules ? RulesService.Cached() : "{}";
        sharedScript = Resource("ytlite.js");
        bridgeTemplate = Resource("bridge.js");
        desktopCss = Resource("desktop.css");
        adKeys = JsConfig.AdKeys(Resource("adkeys.json"));
        media = new MediaControls(this, Command, () => S.KeepAwake);

        SourceInitialized += (_, _) =>
        {
            RestorePlacement();
            var hwnd = new WindowInteropHelper(this).Handle;
            Native.DarkTitleBar(hwnd, darkTitle);
            // Windows media controls load the large WinRT projection: after the first page, never before it
        };
        InitDesktop();
        Loaded += async (_, _) => { Boot.Mark("loaded"); await StartWeb(); };
        ContentRendered += (_, _) => Boot.Mark("window");
        StateChanged += (_, _) => SetBackground(WindowState == WindowState.Minimized);
        Closing += (_, _) => { SavePlacement(); media.Close(); SaveSettings(); CloseDesktop(); };
        PreviewKeyDown += OnKey;
    }

    private static string Resource(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("missing resource " + name);
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    // ===================== WebView2 =====================

    private async Task StartWeb()
    {
        if (WebEnv.Pending == null) WebEnv.Start();   // "重新检测" after installing the runtime
        var pending = WebEnv.Pending;
        if (pending == null)
        {
            ShowRuntimeMissing();
            return;
        }
        WebViewVersion = WebEnv.Version ?? "无法读取";
        Diag.Log("start", "app " + App.Version + ", WebView2 " + WebViewVersion);
        revealTimer.Start();
        try
        {
            var env = await pending;   // started in App.OnStartup, before the window was built
            await web.EnsureCoreWebView2Async(env);
            Boot.Mark("webview");
        }
        catch (Exception e)
        {
            Diag.Log("start", "webview2: " + e);
            WebEnvFailed();
            ShowNotice("无法启动 WebView2", "错误：" + e.Message + "\n可以先重启电脑；仍不行时重新安装微软官方的 WebView2 运行时。", true);
            smoke?.Done(4, "webview2 init failed: " + e.Message);
            return;
        }
        var core = web.CoreWebView2;
        var st = core.Settings;
        st.IsStatusBarEnabled = false;
        st.IsGeneralAutofillEnabled = false;
        st.IsPasswordAutosaveEnabled = false;
        st.IsSwipeNavigationEnabled = false;
        st.AreDevToolsEnabled = smoke != null;
        st.IsZoomControlEnabled = true;          // Ctrl + wheel
        st.AreDefaultContextMenusEnabled = true;
        // no SmartScreen reputation lookup before each page: the app only shows YouTube / Google sign-in, every other
        // site opens in the default browser (which keeps its own SmartScreen)
        try { st.IsReputationCheckingRequired = false; } catch (Exception e) when (e is NotImplementedException or InvalidCastException or COMException) { }

        foreach (var f in NetBlock.WebView2Filters()) core.AddWebResourceRequestedFilter(f, CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            var rule = NetBlock.Match(e.Request.Uri);
            if (rule == null) return;
            e.Response = core.Environment.CreateWebResourceResponse(null, 204, "No Content", "");
            if (blockedDay != DateTime.Today) { blockedDay = DateTime.Today; blockedToday = 0; }
            blockedToday++;
        };
        core.WebMessageReceived += OnMessage;
        core.NavigationStarting += OnNavigationStarting;
        core.NewWindowRequested += (_, e) => { e.Handled = true; Open(e.Uri); };
        core.ContainsFullScreenElementChanged += (_, _) => { pageFullscreen = core.ContainsFullScreenElement; SetFullscreen(pageFullscreen || appFullscreen); };
        core.DocumentTitleChanged += (_, _) =>
        {
            var t = (core.DocumentTitle ?? "").Replace(" - YouTube", "").Trim();
            Title = t.Length == 0 || t == "YouTube" ? JsConfig.AppName : t + " - " + JsConfig.AppName;
        };
        core.ProcessFailed += (_, e) =>
        {
            var kind = e.ProcessFailedKind;
            var why = kind + " " + e.Reason + " exit " + e.ExitCode;
            Dispatcher.BeginInvoke(() => OnProcessFailed(kind, why));
        };
        core.ContextMenuRequested += OnContextMenu;
        core.NavigationCompleted += OnNavigationCompleted;
        core.DOMContentLoaded += (_, _) => { Boot.Mark("dom"); Reveal(); };

        // both are round trips to Edge and do not depend on each other
        await Task.WhenAll(RegisterScript(), EnsurePrefCookie(core));

        var url = startUrl ?? (S.StartPage == "subs" ? YouTubeUrls.Subs : YouTubeUrls.Home);
        core.Navigate(url);
        smoke?.Started(this);
    }

    private void ShowRuntimeMissing()
    {
        Diag.Log("start", "WebView2 runtime not found");
        ShowNotice("需要 Microsoft Edge WebView2 运行时",
            "一维视频用微软的 WebView2 显示 YouTube。这台电脑上没有找到它（Windows 11 自带；部分 Windows 10 / 精简版系统需要另装）。\n" +
            "点下面的按钮打开微软官方下载页，下载「常青版（Evergreen）引导程序」安装后，点「重新检测」。", true);
        smoke?.Done(3, "WebView2 runtime not installed on this machine");
    }

    /// <summary>Show the web view (first page has its DOM, finished, or 10 s passed).</summary>
    private void Reveal()
    {
        if (revealed) return;
        revealed = true;
        revealTimer.Stop();
        loading.Visibility = Visibility.Collapsed;
        if (notice.Visibility != Visibility.Visible) web.Visibility = Visibility.Visible;
        Boot.Mark("shown");
    }

    private static void WebEnvFailed() => WebEnv.Reset();

    private void ShowNotice(string title, string body, bool runtimeButtons) =>
        ShowNotice(title, body, runtimeButtons ? RuntimeButtons() : Array.Empty<Button>());

    /// <summary>A static native page instead of the web view (no runtime, offline, repeated crashes).</summary>
    private void ShowNotice(string title, string body, Button[] buttons)
    {
        revealTimer.Stop();
        loading.Visibility = Visibility.Collapsed;
        web.Visibility = Visibility.Collapsed;
        notice.Children.Clear();
        var t = Ui.Text(title, 20, true);
        notice.Children.Add(t);
        var b = Ui.Sub(body);
        b.FontSize = 14;
        b.Margin = new Thickness(0, 12, 0, 20);
        notice.Children.Add(b);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < buttons.Length; i++)
        {
            if (i == 0) buttons[i].Margin = new Thickness(0);
            row.Children.Add(buttons[i]);
        }
        notice.Children.Add(row);
        notice.Visibility = Visibility.Visible;
        System.Windows.Automation.AutomationProperties.SetName(notice, title);
        if (buttons.Length > 0) buttons[0].Focus();
    }

    private void HideNotice()
    {
        if (notice.Visibility != Visibility.Visible) return;
        notice.Visibility = Visibility.Collapsed;
        loading.Visibility = Visibility.Collapsed;
        web.Visibility = Visibility.Visible;
    }

    private Button[] RuntimeButtons()
    {
        var get = Ui.Button("打开微软官方下载页", true);
        get.Click += (_, _) => App.OpenExternal(RuntimePage);
        var again = Ui.Button("重新检测", false);
        again.Click += async (_, _) =>
        {
            try { CoreWebView2Environment.GetAvailableBrowserVersionString(); }
            catch (WebView2RuntimeNotFoundException) { MessageBox.Show(this, "仍然没有找到 WebView2 运行时。", JsConfig.AppName); return; }
            notice.Visibility = Visibility.Collapsed;
            web.Visibility = Visibility.Visible;
            await StartWeb();
        };
        return new[] { get, again };
    }

    /// <summary>
    /// The mobile site for a desktop browser needs PREF app=m (else m.youtube.com redirects to www); first run also
    /// asks for YouTube's dark theme (f6=400), as Android does.
    /// </summary>
    private static async Task EnsurePrefCookie(CoreWebView2 core)
    {
        try
        {
            var list = await core.CookieManager.GetCookiesAsync("https://m.youtube.com");
            var pref = list.FirstOrDefault(c => c.Name == "PREF");
            var val = YouTubeUrls.PrefWithMobile(pref?.Value);
            if (val == null) return;
            var c = core.CookieManager.CreateCookie("PREF", val, ".youtube.com", "/");
            c.IsSecure = true;
            c.Expires = DateTime.Now.AddYears(2);
            core.CookieManager.AddOrUpdateCookie(c);
            // read back once: the cookie store has the new PREF before the first request leaves, so m.youtube.com is
            // not answered with a redirect to www (which would load the first page twice)
            await core.CookieManager.GetCookiesAsync("https://m.youtube.com");
        }
        catch (Exception e) { Diag.Log("cookie", e.Message); }
    }

    /// <summary>(Re)register bridge + shared script as one document-start script, with the current config inside.</summary>
    private async Task RegisterScript()
    {
        var core = Core;
        if (core == null) return;
        var cfg = JsConfig.GetConfig(S, !string.IsNullOrEmpty(S.UpdateReady), !SystemParameters.ClientAreaAnimation, background, adKeys);
        var bridge = bridgeTemplate.Replace("__YTL_CONFIG__", JsConfig.Quote(cfg)).Replace("__YTL_RULES__", JsConfig.Quote(remoteRules))
            .Replace("__YTLW_DESKTOP_CSS__", JsConfig.Quote(desktopCss));
        var id = await core.AddScriptToExecuteOnDocumentCreatedAsync(bridge + "\n;\n" + sharedScript);
        if (scriptId != null) core.RemoveScriptToExecuteOnDocumentCreated(scriptId);
        scriptId = id;
    }

    /// <summary>Settings changed: next documents get them via getConfig, the open page at once via ytl.cfg (as Android).</summary>
    public async void ApplySettings()
    {
        SaveSettings();
        media.KeepAwakeChanged();
        if (Core == null) return;
        await RegisterScript();
        var cfg = JsConfig.Settings(S, !string.IsNullOrEmpty(S.UpdateReady), !SystemParameters.ClientAreaAnimation).ToJsonString();
        Js("ytl.cfg(" + cfg + ")");
    }

    public void SaveSettings()
    {
        try { S.Save(Paths.SettingsFile); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Diag.Log("settings", "save: " + e.Message); }
    }

    public void Js(string code)
    {
        try { _ = Core?.ExecuteScriptAsync("try{if(window.ytl){" + code + "}}catch(e){}"); }
        catch (Exception e) { Diag.Log("js", e.Message); }
    }

    /// <summary>Evaluate an expression in the page; "无法读取" when there is no page or it threw.</summary>
    public async Task<string?> Eval(string expr)
    {
        if (Core == null) return null;
        try
        {
            var r = await Core.ExecuteScriptAsync("(function(){try{return " + expr + "}catch(e){return null}})()");
            return r == "null" ? null : r;
        }
        catch (Exception) { return null; }
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        Boot.Mark("navStart");
        Boot.Timing.Navigation(e.Uri, e.IsRedirected);
        if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var u)) return;
        if (u.Scheme is not ("http" or "https")) { e.Cancel = true; return; }
        var mobile = YouTubeUrls.ToMobile(e.Uri);
        if (mobile != null)
        {
            // never loop: the same address twice within 5 s loads as is
            if (!(mobile == lastRedirectUrl && DateTime.Now - lastRedirect < TimeSpan.FromSeconds(5)))
            {
                e.Cancel = true;
                lastRedirect = DateTime.Now;
                lastRedirectUrl = mobile;
                Dispatcher.BeginInvoke(() => Core?.Navigate(mobile));
                return;
            }
            Diag.Log("nav", "www kept (redirected back): " + e.Uri);
            return;
        }
        if (!AllowedInApp(u.Host))
        {
            // other sites open in the default browser, as Android hands them to the system
            e.Cancel = true;
            App.OpenExternal(e.Uri);
        }
    }

    /// <summary>YouTube and the Google sign-in / consent pages stay in the app.</summary>
    private static bool AllowedInApp(string host)
    {
        host = host.ToLowerInvariant();
        string[] ok = { "youtube.com", "google.com", "gstatic.com", "googleusercontent.com", "youtube-nocookie.com", "googleapis.com", "ytimg.com", "ggpht.com" };
        if (ok.Any(d => host == d || host.EndsWith("." + d, StringComparison.Ordinal))) return true;
        // country Google domains used by sign-in (accounts.google.com.hk, google.co.jp ...)
        return host.Contains(".google.", StringComparison.Ordinal) || host.StartsWith("google.", StringComparison.Ordinal);
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!e.IsSuccess) Diag.Log("nav", "failed: " + e.WebErrorStatus + " " + Core?.Source);
        NavigationResult(e.IsSuccess, e.WebErrorStatus.ToString());
        Boot.Mark("navDone");
        Reveal();
        if (!contentMeasured) { contentMeasured = true; _ = MeasureFirstContent(); }
        if (!mediaReady)
        {
            mediaReady = true;
            // Windows media controls + taskbar buttons once the first page is in (they need nothing from it)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () => media.Init(new WindowInteropHelper(this).Handle));
        }
        smoke?.Loaded(e.IsSuccess, e.WebErrorStatus.ToString());
        if (!firstLoadDone && e.IsSuccess)
        {
            firstLoadDone = true;
            // like Android: update check and remote rules only after the first page is in, never during it
            _ = AfterFirstLoad();
        }
    }

    private bool firstLoadDone, contentMeasured;

    /// <summary>
    /// Start-up timing, last step: when the first page painted its main content (largest contentful paint, what the
    /// eye reads as "loaded"), plus how many video cards were there. Read once, ~10 s after the first page; logged locally.
    /// </summary>
    private async Task MeasureFirstContent()
    {
        await Eval("(function(){if(window.__ytlwLcp===undefined){window.__ytlwLcp=0;try{new PerformanceObserver(function(l){var e=l.getEntries();" +
                   "if(e.length)window.__ytlwLcp=e[e.length-1].startTime}).observe({type:'largest-contentful-paint',buffered:true})}catch(e){}}return 1})()");
        await Task.Delay(TimeSpan.FromSeconds(smoke != null ? 9 : 15));
        var r = await Eval("JSON.stringify({lcp:window.__ytlwLcp||0,origin:performance.timeOrigin," +
                           "cards:document.querySelectorAll('ytm-rich-item-renderer,ytm-video-with-context-renderer,ytm-compact-video-renderer').length})");
        try
        {
            if (r != null && JsonSerializer.Deserialize<string>(r) is { } json)
            {
                using var d = JsonDocument.Parse(json);
                var lcp = d.RootElement.GetProperty("lcp").GetDouble();
                if (lcp > 0) Boot.MarkAtEpoch("content", d.RootElement.GetProperty("origin").GetDouble() + lcp);
                Boot.Timing.Mark("cards", d.RootElement.GetProperty("cards").GetInt32());
            }
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { }
        Boot.LogOnce();
    }

    private async Task AfterFirstLoad()
    {
        await Task.Delay(TimeSpan.FromSeconds(8));
        if (smoke != null) return;
        if (S.RemoteRules)
        {
            var fresh = await RulesService.Refresh(false);
            if (fresh != null)
            {
                remoteRules = fresh;
                await RegisterScript();
                Js("ytl.remote(" + JsConfig.Quote(fresh) + ")");
            }
        }
        await Updater.AutoCheck(S, _ => ApplySettings());
        SaveSettings();
    }

    public async Task RefreshRulesNow()
    {
        var fresh = await RulesService.Refresh(true);
        if (fresh != null)
        {
            remoteRules = fresh;
            await RegisterScript();
            Js("ytl.remote(" + JsConfig.Quote(fresh) + ")");
        }
    }

    public async Task RulesSwitched()
    {
        remoteRules = S.RemoteRules ? RulesService.Cached() : "{}";
        await RegisterScript();
    }

    // ===================== messages from the page (the YTL bridge) =====================

    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        // only YouTube pages may talk to the app (Android 409)
        if (!Uri.TryCreate(e.Source, UriKind.Absolute, out var src) || !YouTubeUrls.IsYouTubeHost(src.Host)) return;
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var m = doc.RootElement.GetProperty("m").GetString() ?? "";
            var a = doc.RootElement.TryGetProperty("a", out var arr) && arr.ValueKind == JsonValueKind.Array ? arr.EnumerateArray().ToArray() : Array.Empty<JsonElement>();
            Handle(m, a);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Diag.Log("bridge", ex.Message);
        }
    }

    private static string Str(JsonElement[] a, int i) => i < a.Length && a[i].ValueKind == JsonValueKind.String ? a[i].GetString() ?? "" : i < a.Length ? a[i].ToString() : "";
    private static long Num(JsonElement[] a, int i) => i < a.Length && a[i].ValueKind == JsonValueKind.Number ? (long)a[i].GetDouble() : 0;
    private static bool Bool(JsonElement[] a, int i) => i < a.Length && a[i].ValueKind == JsonValueKind.True;

    private void Handle(string m, JsonElement[] a)
    {
        smoke?.Note(m);
        switch (m)
        {
            case "mediaMeta":
                currentVideo = Str(a, 4);
                media.Meta(Str(a, 0), Str(a, 1), Str(a, 2), Num(a, 3));
                break;
            case "mediaState":
                lastPosMs = Num(a, 1);
                media.State(Str(a, 0), lastPosMs);
                break;
            case "openSettings":
                OpenSettings();
                break;
            case "hardReload":
                HardReload();
                break;
            case "reloadPage":
                Core?.Reload();
                break;
            case "saveRate":
                if (S.RememberRate && double.TryParse(Str(a, 0), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) && r >= 0.25 && r <= 2)
                {
                    S.Rate = r.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    SaveSettings();
                }
                break;
            case "cardMenu":
                CardMenu(Str(a, 0));
                break;
            case "pageTheme":
                // title bar follows the page: dark / pure black / light (win-v1.0.2: reads the colour, not one value)
                darkTitle = Desktop.IsDarkColor(Str(a, 0)) ?? true;
                Native.DarkTitleBar(new WindowInteropHelper(this).Handle, darkTitle);
                break;
            case "escape":
                if (appFullscreen && !pageFullscreen) { appFullscreen = false; SetFullscreen(false); }
                break;
            case "pasteLink":
                PasteLink();
                break;
            case "navBack":
                if (Core?.CanGoBack == true) Core.GoBack();
                break;
            case "navForward":
                if (Core?.CanGoForward == true) Core.GoForward();
                break;
            case "confirmRefresh":
                if (MessageBox.Show(this, "正在播放，刷新会停止当前视频。仍要刷新吗？", "刷新", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
                    Js("ytl.refresh(true)");
                break;
            case "loginLost":
                Js("YTL.toast('YouTube 已退出登录，点右上角头像可重新登录')");
                break;
            case "fetchSegments":
                _ = Segments(Str(a, 0), 0);
                break;
            case "log":
                Diag.Log("page:" + Str(a, 0), Str(a, 1));
                break;
            case "logAd":
                Diag.Log("ad", Str(a, 0) + " " + Str(a, 1) + " @" + Str(a, 2) + " " + Str(a, 3) + " wv=" + WebViewVersion);
                break;
            case "selfCheckFailed":
                Diag.Log("selfcheck", "FAIL " + Str(a, 0));
                break;
            case "netStalled":
                Diag.Log("net", Bool(a, 0) ? "stalled" : "back");
                break;
            case "mediaLive": case "savePos": case "loginChanged": case "loginState": case "loginHint":
                break;   // Android-only uses (lock-screen seek bar, resume prompt, watch-later row)
            default:
                Diag.Log("bridge", "unknown " + m);
                break;
        }
    }

    private async Task Segments(string id, int attempt)
    {
        if (!SponsorBlockApi.ValidVideoId(id)) return;
        var (json, failed) = await sponsor.Fetch(id, S.SponsorBlock ? S.SponsorCategoryList() : new List<string>());
        Js("ytl.onSegments(" + JsConfig.Quote(id) + "," + json + ")");
        if (failed && attempt == 0)
        {
            await Task.Delay(TimeSpan.FromSeconds(30));
            if (currentVideo == id) await Segments(id, 1);
        }
    }

    /// <summary>Touch-screen long press on a video card (Android 123): the same rows as Android's sheet.</summary>
    private void CardMenu(string json)
    {
        string id, title, channel, key;
        bool wl;
        try
        {
            using var d = JsonDocument.Parse(json);
            var o = d.RootElement;
            id = o.GetProperty("id").GetString() ?? "";
            title = o.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
            channel = o.TryGetProperty("channel", out var c) ? c.GetString() ?? "" : "";
            key = o.TryGetProperty("key", out var k) ? k.GetString() ?? "" : "";
            wl = o.TryGetProperty("wl", out var w) && w.ValueKind == JsonValueKind.True;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return; }
        if (!SponsorBlockApi.ValidVideoId(id)) return;
        if (!System.Text.RegularExpressions.Regex.IsMatch(key, @"^(@[^\s|]{1,58}|UC[\w-]{10,40})$")) key = "";
        var menu = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        openMenu = menu;
        menu.Closed += (_, _) => { if (openMenu == menu) openMenu = null; };
        menu.Items.Add(new MenuItem { Header = title.Length == 0 ? "视频" : (title.Length > 40 ? title[..40] + "…" : title), IsEnabled = false });
        menu.Items.Add(new Separator());
        if (!wl) Item(menu, "稍后观看", () => Js("ytl.watchLater(" + JsConfig.Quote(id) + ")"));
        Item(menu, wl ? "移除 / 更多" : "不感兴趣 / 更多", () => Js("ytl.openCardMenu()"));
        Item(menu, "本地隐藏", () => Js("ytl.hideVideo(" + JsConfig.Quote(id) + ")"));
        if (channel.Length > 0 || key.Length > 0)
            Item(menu, "不再显示此频道", () =>
            {
                var line = key.Length == 0 ? channel : key + "|" + channel;
                var lines = Settings.Lines(S.BlockChannels);
                if (!lines.Contains(line)) lines.Add(line);
                S.BlockChannels = string.Join("\n", lines);
                ApplySettings();
                Js("YTL.toast(" + JsConfig.Quote("已屏蔽：" + (channel.Length > 0 ? channel : key)) + ")");
            });
        menu.IsOpen = true;
    }

    private static void Item(ContextMenu m, string text, Action a)
    {
        var i = new MenuItem { Header = text };
        i.Click += (_, _) => a();
        m.Items.Add(i);
    }

    /// <summary>Media keys, Windows media flyout and taskbar buttons → the page.</summary>
    private void Command(string c)
    {
        switch (c)
        {
            case "play": Js("ytl.play()"); break;
            case "pause": Js("ytl.pause()"); break;
            case "next": Js("ytl.next()"); break;
            case "prev": Js("ytl.prev()"); break;
        }
    }

    private void HardReload()
    {
        var core = Core;
        if (core == null) return;
        var url = YouTubeUrls.HardReloadUrl(core.Source, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        try
        {
            var req = core.Environment.CreateWebResourceRequest(url, "GET", null, "Cache-Control: no-cache\r\nPragma: no-cache");
            core.NavigateWithWebResourceRequest(req);
        }
        catch (Exception e)
        {
            Diag.Log("refresh", e.Message);
            core.Navigate(url);
        }
    }

    private void SetBackground(bool bg)
    {
        if (bg == background) return;
        background = bg;
        // minimized: the script stops its DOM work but keeps playing / continuing (Android: app in background)
        Js("ytl.bg(" + (bg ? "true" : "false") + ")");
    }

    public void OpenSettings()
    {
        if (settingsWindow != null) { settingsWindow.Activate(); return; }
        settingsWindow = new SettingsWindow(this) { Owner = this };
        settingsWindow.Closed += (_, _) => settingsWindow = null;
        settingsWindow.Show();
    }

    public static void Open(string url)
    {
        var mobile = YouTubeUrls.ToMobile(url);
        if (mobile != null || (Uri.TryCreate(url, UriKind.Absolute, out var u) && YouTubeUrls.IsYouTubeHost(u.Host)))
        {
            if (Application.Current.MainWindow is MainWindow w) w.Core?.Navigate(mobile ?? url);
            return;
        }
        App.OpenExternal(url);
    }

    public void ShowFromOtherInstance()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    // ===================== keys, fullscreen, window placement =====================

    private void OnKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.F11) { appFullscreen = !appFullscreen; SetFullscreen(appFullscreen || pageFullscreen); e.Handled = true; }
        else if (key == Key.Escape && appFullscreen && !pageFullscreen) { appFullscreen = false; SetFullscreen(false); e.Handled = true; }
        else if (key == Key.F5) { Js("ytl.refresh&&ytl.refresh()"); e.Handled = true; }
        else if (key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control) { OpenSettings(); e.Handled = true; }
        else if (key == Key.L && Keyboard.Modifiers == ModifierKeys.Control) { PasteLink(); e.Handled = true; }
        else if (key == Key.BrowserBack || (key == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt)) { if (Core?.CanGoBack == true) Core.GoBack(); e.Handled = true; }
        else if (key == Key.BrowserForward || (key == Key.Right && Keyboard.Modifiers == ModifierKeys.Alt)) { if (Core?.CanGoForward == true) Core.GoForward(); e.Handled = true; }
    }

    private bool isFull;

    private void SetFullscreen(bool on)
    {
        if (on == isFull) return;
        isFull = on;
        if (on)
        {
            preFullState = WindowState;
            preFullStyle = WindowStyle;
            preFullResize = ResizeMode;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;   // re-maximize so it covers the taskbar
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowStyle = preFullStyle;
            ResizeMode = preFullResize;
            WindowState = preFullState == WindowState.Minimized ? WindowState.Normal : preFullState;
        }
    }

    private void RestorePlacement()
    {
        var p = S.Window?.FitInto(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (p == null)
        {
            Width = Math.Min(1280, SystemParameters.WorkArea.Width * 0.9);
            Height = Math.Min(800, SystemParameters.WorkArea.Height * 0.9);
            Left = SystemParameters.WorkArea.Left + (SystemParameters.WorkArea.Width - Width) / 2;
            Top = SystemParameters.WorkArea.Top + (SystemParameters.WorkArea.Height - Height) / 2;
            return;
        }
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = p.Left;
        Top = p.Top;
        Width = p.Width;
        Height = p.Height;
        // the saved spot may lie in a dead corner of today's monitors (win-v1.0.2): move it onto one first,
        // so maximizing also happens on a screen that exists
        if (Native.KeepOnScreen(new WindowInteropHelper(this).Handle)) Diag.Log("window", "saved position was off screen, moved");
        if (p.Maximized) WindowState = WindowState.Maximized;
    }

    private void SavePlacement()
    {
        if (smoke != null) return;
        var b = isFull || WindowState != WindowState.Normal ? RestoreBounds : new Rect(Left, Top, Width, Height);
        if (b.IsEmpty || b.Width < WindowPlacement.MinWidth) return;
        bool max = isFull ? preFullState == WindowState.Maximized : WindowState == WindowState.Maximized;
        S.Window = new WindowPlacement { Left = b.Left, Top = b.Top, Width = b.Width, Height = b.Height, Maximized = max };
    }
}
