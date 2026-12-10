using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using YiWei.Core;

namespace YiWei.Windows;

/// <summary>
/// Settings: the same groups, rows, wording and keys as Android's SettingsPage (播放 / 后台播放 / 首页与内容 /
/// 外观与交互 / 数据与更新 / 关于与诊断). Rows that only make sense on a phone are left out (see windows/README.md).
/// Every change applies at once (Android: "即时生效").
/// </summary>
internal sealed class SettingsWindow : Window
{
    private readonly MainWindow main;
    private readonly Settings s;
    private readonly ListBox nav = new() { Width = 180, BorderThickness = new Thickness(0), Padding = new Thickness(8) };
    private readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(24, 8, 24, 24) };
    private readonly (string title, string sub, Action<StackPanel> build)[] pages;

    public SettingsWindow(MainWindow main)
    {
        this.main = main;
        s = main.S;
        Title = "设置 - " + JsConfig.AppName;
        Width = 820;
        Height = 640;
        MinWidth = 640;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Ui.Dark(this);
        nav.Background = Ui.Bg;
        nav.Foreground = Ui.Fg;
        pages = new (string, string, Action<StackPanel>)[]
        {
            ("播放", "画质、速度、字幕、SponsorBlock", PlayPage),
            ("后台播放", "接下来播放、媒体键、睡眠", BgPage),
            ("首页与内容", "启动页、已看完、过滤、搜索", ListPage),
            ("外观与交互", "主题、列表样式、流畅度", LookPage),
            ("数据与更新", "更新、远程规则", DataPage),
            ("关于与诊断", "版本、WebView2、日志", AboutPage),
        };
        foreach (var p in pages)
        {
            var item = new StackPanel { Margin = new Thickness(6, 8, 6, 8) };
            item.Children.Add(Ui.Text(p.title, 14.5, true));
            var sub = Ui.Sub(p.sub);
            sub.FontSize = 11.5;
            item.Children.Add(sub);
            nav.Items.Add(new ListBoxItem { Content = item, Foreground = Ui.Fg });
        }
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new Border { BorderBrush = Ui.LineBrush, BorderThickness = new Thickness(0, 0, 1, 0), Child = nav });
        Grid.SetColumn(scroll, 1);
        grid.Children.Add(scroll);
        Content = grid;
        nav.SelectionChanged += (_, _) => Show(nav.SelectedIndex);
        nav.SelectedIndex = string.IsNullOrEmpty(s.UpdateReady) ? 0 : 4;
    }

    private void Show(int i)
    {
        if (i < 0 || i >= pages.Length) return;
        var box = new StackPanel();
        box.Children.Add(Ui.Text(pages[i].title, 22, true));
        if (i == 0) StatusCard(box);
        pages[i].build(box);
        scroll.Content = box;
        scroll.ScrollToTop();
    }

    private void Refresh() => Show(nav.SelectedIndex);

    private void Changed()
    {
        s.Normalize();
        main.ApplySettings();
    }

    /// <summary>Only when something needs attention (Android 225): a newer version.</summary>
    private void StatusCard(StackPanel box)
    {
        if (string.IsNullOrEmpty(s.UpdateReady)) return;
        var c = Ui.Card(box, null);
        var go = Ui.Button("查看", true);
        go.Click += async (_, _) => await Updater.CheckNow(this, s, main.ApplySettings);
        c.Children.Add(Ui.Row("发现新版本 " + s.UpdateReady, "点此下载并安装，不会自动弹窗打扰", go));
    }

    private void Toggle(StackPanel c, string title, string sub, Func<bool> get, Action<bool> set) =>
        c.Children.Add(Ui.Row(title, sub, Ui.Switch(get(), v => { set(v); Changed(); })));

    private void Pick<T>(StackPanel c, string title, string sub, string[] labels, T[] values, T cur, Action<T> set) =>
        c.Children.Add(Ui.Row(title, sub, Ui.Choice(labels, values, cur, v => { set(v); Changed(); })));

    // ===================== 1. 播放 =====================

    private void PlayPage(StackPanel box)
    {
        var q = Ui.Card(box, "画质");
        // Android: "Wi-Fi 最高，流量 720p"; a PC is never on metered data here, so it means the highest
        Pick(q, "默认画质", "每个视频开始时设一次，之后可手动改", new[] { "自动（YouTube 决定）", "最高", "1080p", "720p", "480p" },
            new[] { "auto", "wifiMax", "1080", "720", "480" }, s.Quality, v => s.Quality = v);
        var sp = Ui.Card(box, "声音、速度与续播");
        Toggle(sp, "记住播放速度", "下一个视频沿用上次选的速度（最高 2 倍）", () => s.RememberRate, v => s.RememberRate = v);
        var c = Ui.Card(box, "字幕与片段");
        Pick(c, "默认字幕", "跟随 YouTube 时不做任何改动；人工字幕优先于自动字幕",
            new[] { "跟随 YouTube", "默认关闭", "有中文字幕时打开", "有简体中文时打开（无则其他中文）", "有繁体中文时打开（无则其他中文）", "有英文字幕时打开" },
            new[] { "yt", "off", "zh", "zhHans", "zhHant", "en" }, s.Captions, v => s.Captions = v);
        Pick(c, "字幕大小", "只改显示大小，不影响字幕内容", new[] { "默认", "小", "大", "特大" }, new[] { "default", "s", "l", "xl" }, s.SubSize, v => s.SubSize = v);
        Toggle(c, "视频结束不显示推荐墙", "只隐藏片尾推荐网格，自动续播倒计时照常", () => s.NoEndWall, v => s.NoEndWall = v);

        var sb = Ui.Card(box, "SponsorBlock");
        var cats = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        Toggle(sb, "自动跳过片段（总开关）", "跳过后 2 秒内可撤销；按视频编号哈希的前 4 位查询，不上报你看的视频",
            () => s.SponsorBlock, v => { s.SponsorBlock = v; cats.IsEnabled = v; });
        var chosen = s.SponsorCategoryList();
        var wrap = new WrapPanel();
        for (int i = 0; i < Settings.SponsorCategories.Length; i++)
        {
            var key = Settings.SponsorCategories[i];
            var cb = new CheckBox { Content = Settings.SponsorLabels[i], IsChecked = chosen.Contains(key), Foreground = Ui.Fg, Margin = new Thickness(0, 4, 18, 4), MinWidth = 120 };
            cb.Checked += (_, _) => SetCat(key, true);
            cb.Unchecked += (_, _) => SetCat(key, false);
            wrap.Children.Add(cb);
        }
        cats.Children.Add(Ui.Sub("跳过的类别（默认只跳赞助）："));
        cats.Children.Add(wrap);
        cats.IsEnabled = s.SponsorBlock;
        sb.Children.Add(cats);
    }

    private void SetCat(string key, bool on)
    {
        var l = s.SponsorCategoryList();
        l.Remove(key);
        if (on) l.Add(key);
        s.SponsorCats = string.Join(",", l);
        Changed();
    }

    // ===================== 2. 后台播放 =====================

    private void BgPage(StackPanel box)
    {
        var n = Ui.Card(box, "续播");
        Pick(n, "接下来播放", "屏蔽的频道和本地隐藏的视频不会被自动播放", new[] { "YouTube 推荐", "同一频道", "当前播放列表" },
            new[] { "rec", "channel", "playlist" }, s.NextSource, v => s.NextSource = v);
        Toggle(n, "推荐模式下跳过已看完的视频", "只在「YouTube 推荐」时生效", () => s.SkipWatchedNext, v => s.SkipWatchedNext = v);
        Toggle(n, "播放列表播完后接着放推荐", "默认在列表末尾停下", () => s.ListEndNext, v => s.ListEndNext = v);
        var w = Ui.Card(box, "最小化与媒体键");
        Toggle(w, "播放时不让电脑睡眠", "像手机息屏播放：屏幕可以照常关闭，但播放中系统不会进入睡眠；暂停后恢复系统设置",
            () => s.KeepAwake, v => s.KeepAwake = v);
        w.Children.Add(Ui.Row("最小化后继续播放", "一直开启：最小化或被其他窗口挡住时照常播放并自动续播", null));
        w.Children.Add(Ui.Row("媒体键与系统媒体控制", main.MediaStatus + "。键盘/耳机的播放、暂停、上一个、下一个，任务栏缩略图上也有这三个按钮", null));
    }

    // ===================== 3. 首页与内容 =====================

    private void ListPage(StackPanel box)
    {
        var h = Ui.Card(box, "首页");
        Pick(h, "打开 App 时进入", "启动时的第一页", new[] { "首页", "订阅" }, new[] { "home", "subs" }, s.StartPage, v => s.StartPage = v);
        int watched = s.HideWatched ? s.SeenMin : 0;
        Pick(h, "隐藏已看完的视频", "看了一部分的保留", new[] { "不隐藏", "看过 50%", "看过 80%（默认）", "看过 95%" }, new[] { 0, 50, 80, 95 }, watched,
            v => { s.HideWatched = v > 0; if (v > 0) s.SeenMin = v; });
        Toggle(h, "播放页的相关视频也隐藏", "跟随上一项", () => s.HideWatchedRelated, v => s.HideWatchedRelated = v);
        Pick(h, "刷新（F5）", "完整刷新最容易出新视频", new[] { "完整刷新（默认）", "轻量刷新（实验）" }, new[] { false, true }, s.LightRefresh, v => s.LightRefresh = v);
        Toggle(h, "刷新后提示「更新了 N 个新视频」", "", () => s.RefreshCount, v => s.RefreshCount = v);

        var f = Ui.Card(box, "内容过滤（首页和「接下来播放」）");
        Lines(f, "屏蔽的频道", "每行一个频道名；长按（触屏）视频卡片 →「不再显示此频道」加入的形如「@频道号|频道名」，改名后也有效",
            () => s.BlockChannels, v => s.BlockChannels = v);
        Lines(f, "屏蔽的关键词", "每行一个词，不区分大小写；标题含这些词就不显示，搜索结果也生效；re: 开头是正则（≤100 字），! 开头是放行词",
            () => s.BlockWords, v => s.BlockWords = v);
        Pick(f, "隐藏短视频", "按卡片上的时长判断", new[] { "不隐藏", "短于 1 分钟", "短于 3 分钟", "短于 5 分钟", "短于 10 分钟" }, new[] { 0, 1, 3, 5, 10 }, s.MinDur, v => s.MinDur = v);
        Pick(f, "隐藏旧视频", "按「x 天前」这类发布时间判断", new[] { "不隐藏", "超过 7 天", "超过 30 天", "超过半年", "超过 1 年" }, new[] { 0, 7, 30, 180, 365 }, s.MaxAgeDays, v => s.MaxAgeDays = v);
        Toggle(f, "隐藏直播、首映和即将开播", "只在首页和「接下来播放」里生效", () => s.HideLive, v => s.HideLive = v);

        var l = Ui.Card(box, "本地");
        var restore = Ui.Button("全部恢复", false);
        var hiddenRow = Ui.Row("本地隐藏的视频", "正在读取…", restore);
        l.Children.Add(hiddenRow);
        restore.Click += (_, _) => { main.Js("ytl.unhideAll()"); SetSub(hiddenRow, "0 个"); };
        _ = FillHidden(hiddenRow);
        var clear = Ui.Button("清空", false);
        clear.Click += (_, _) =>
        {
            var nc = Settings.Lines(s.BlockChannels).Count;
            var nw = Settings.Lines(s.BlockWords).Count;
            if (MessageBox.Show(this, $"屏蔽的频道 {nc} 个、关键词 {nw} 个会被删除。", "清空屏蔽列表？", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            s.BlockChannels = "";
            s.BlockWords = "";
            Changed();
            Refresh();
        };
        l.Children.Add(Ui.Row("清空屏蔽列表", "删除全部屏蔽的频道和关键词", clear));

        var m = Ui.Card(box, "隐藏模块与搜索");
        Toggle(m, "隐藏首页货架", "新闻、合集、「可能喜欢」等横向模块", () => s.HideShelves, v => s.HideShelves = v);
        Toggle(m, "搜索结果只留视频和频道", "隐藏「人们还看了」等插入模块和自动生成的合辑",
            () => s.HideSearchExtras && s.HideSearchMix, v => { s.HideSearchExtras = v; s.HideSearchMix = v; });
    }

    private async Task FillHidden(Grid row)
    {
        var r = await main.Eval("window.ytl&&ytl.hiddenCount?ytl.hiddenCount():null");
        SetSub(row, r == null ? "无法读取（页面还没加载好）" : r + " 个，长按菜单里「本地隐藏」过的视频");
    }

    private static void SetSub(Grid row, string text)
    {
        if (row.Children[0] is StackPanel p && p.Children.Count > 1 && p.Children[1] is TextBlock t) t.Text = text;
    }

    private void Lines(StackPanel c, string title, string sub, Func<string> get, Action<string> set)
    {
        var tb = new TextBox
        {
            Text = string.Join("\r\n", Settings.Lines(get())), AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, Height = 96,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Ui.Surface2, Foreground = Ui.Fg, CaretBrush = Ui.Fg,
            BorderBrush = Ui.LineBrush, Padding = new Thickness(6), Margin = new Thickness(0, 6, 0, 6)
        };
        var save = Ui.Button("保存", false);
        save.Margin = new Thickness(0);
        save.HorizontalAlignment = HorizontalAlignment.Right;
        save.Click += (_, _) => { set(string.Join("\n", Settings.Lines(tb.Text))); Changed(); tb.Text = string.Join("\r\n", Settings.Lines(get())); };
        c.Children.Add(Ui.Row(title, sub + "（现有 " + Settings.Lines(get()).Count + " 条）", null));
        c.Children.Add(tb);
        c.Children.Add(save);
    }

    // ===================== 4. 外观与交互 =====================

    private void LookPage(StackPanel box)
    {
        var c = Ui.Card(box, "主题");
        Toggle(c, "纯黑主题（AMOLED）", "深色模式下网页背景是纯黑，夜里不刺眼（默认开）", () => s.Amoled, v => s.Amoled = v);
        c.Children.Add(Ui.Row("字号", "按 Ctrl + 鼠标滚轮 / Ctrl + 加减号缩放页面", null));
        var l = Ui.Card(box, "列表样式");
        Toggle(l, "首页紧凑列表", "小图在左、标题在右，一屏看更多", () => s.Compact, v => s.Compact = v);
        Toggle(l, "统一卡片样式", "缩略图圆角统一、标题两行、时长和进度条更醒目", () => s.CardStyle, v => s.CardStyle = v);
        Toggle(l, "深色模式压暗缩略图", "夜里看列表不刺眼", () => s.DimThumbs, v => s.DimThumbs = v);
        var p = Ui.Card(box, "滑动流畅度");
        Toggle(p, "列表渲染优化", "屏幕外的卡片不渲染、去掉骨架闪烁；排版异常时可关闭", () => s.PerfCss, v => s.PerfCss = v);
        var k = Ui.Card(box, "键盘与鼠标");
        Toggle(k, "右键视频卡片弹出快捷菜单", "稍后观看、不感兴趣、本地隐藏、不再显示此频道；触屏长按也是它", () => s.LongPress, v => s.LongPress = v);
        var grid = new Grid { Margin = new Thickness(0, 6, 0, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < Desktop.Shortcuts.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var keys = Ui.Text(Desktop.Shortcuts[i].keys, 13.5, true);
            keys.Margin = new Thickness(0, 5, 12, 5);
            var what = Ui.Sub(Desktop.Shortcuts[i].what);
            what.Margin = new Thickness(0, 6, 0, 5);
            Grid.SetRow(keys, i);
            Grid.SetRow(what, i);
            Grid.SetColumn(what, 1);
            grid.Children.Add(keys);
            grid.Children.Add(what);
        }
        k.Children.Add(grid);
    }

    // ===================== 5. 数据与更新 =====================

    private void DataPage(StackPanel box)
    {
        var u = Ui.Card(box, "更新");
        var check = Ui.Button("检查更新", true);
        check.Click += async (_, _) => { check.IsEnabled = false; await Updater.CheckNow(this, s, main.ApplySettings); check.IsEnabled = true; Refresh(); };
        u.Children.Add(Ui.Row("检查更新", "当前 " + App.Version + "；" + (string.IsNullOrEmpty(s.UpdateLastResult) ? "还没有检查过（启动后每天自动查一次，有新版只在齿轮上显示红点）" : "上次：" + s.UpdateLastResult)
            + "。只看 Windows 版（win-v 开头）的发布，下载后校验 SHA-256", check));
        var r = Ui.Card(box, "远程屏蔽规则");
        Toggle(r, "自动更新屏蔽规则", "每天最多一次，只从本项目仓库下载并校验 SHA-256；" + RulesService.Status, () => s.RemoteRules,
            v => { s.RemoteRules = v; _ = main.RulesSwitched(); });
        var now = Ui.Button("立即更新", false);
        now.Click += async (_, _) => { now.IsEnabled = false; await main.RefreshRulesNow(); now.IsEnabled = true; Refresh(); };
        r.Children.Add(Ui.Row("立即更新规则", RulesService.Status, now));
    }

    // ===================== 6. 关于与诊断 =====================

    private void AboutPage(StackPanel box)
    {
        var c = Ui.Card(box, null);
        c.Children.Add(Ui.Row(JsConfig.AppName + " Windows 版 " + App.Version, "个人自用的精简 YouTube 客户端；与安卓版共用同一份页面脚本", null));
        c.Children.Add(Ui.Row("WebView2 运行时", main.WebViewVersion, null));
        c.Children.Add(Ui.Row("系统", Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? "，64 位" : ""), null));
        c.Children.Add(Ui.Row("系统媒体控制", main.MediaStatus, null));
        var selfRow = Ui.Row("页面自检", "正在读取…", null);
        c.Children.Add(selfRow);
        _ = FillSelfCheck(selfRow);
        c.Children.Add(Ui.Row("网络拦截", "本次运行今天拦截 " + main.BlockedToday + " 次广告 / 跟踪请求", null));
        var d = Ui.Card(box, "问题与日志");
        var open = Ui.Button("打开", false);
        open.Click += (_, _) => { if (File.Exists(Diag.File)) App.OpenExternal(Diag.File); else MessageBox.Show(this, "还没有日志。", JsConfig.AppName); };
        var lines = Diag.Lines();
        d.Children.Add(Ui.Row("诊断日志", (lines < 0 ? "无法读取" : lines + " 行") + "，只存在本机", open));
        var folder = Ui.Button("打开", false);
        folder.Click += (_, _) => { Directory.CreateDirectory(Paths.Root); Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Paths.Root + "\"")); };
        d.Children.Add(Ui.Row("数据文件夹", Paths.Root + "（设置、登录状态、日志）", folder));
        var gh = Ui.Button("打开", false);
        gh.Click += (_, _) => App.OpenExternal(Releases.ReleasesPage);
        d.Children.Add(Ui.Row("发布页", Releases.ReleasesPage, gh));
    }

    private async Task FillSelfCheck(Grid row)
    {
        var r = await main.Eval("window.ytl&&ytl._&&ytl._.selfCheck?JSON.stringify(ytl._.selfCheck(true)):null");
        if (r == null) { SetSub(row, "无法读取（页面还没加载好）"); return; }
        try
        {
            var json = System.Text.Json.JsonSerializer.Deserialize<string>(r) ?? "{}";
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var bad = doc.RootElement.EnumerateObject().Where(p => p.Value.ValueKind == System.Text.Json.JsonValueKind.False).Select(p => p.Name).ToList();
            SetSub(row, bad.Count == 0 ? "去广告钩子全部就位" : "缺少：" + string.Join("、", bad));
        }
        catch (System.Text.Json.JsonException) { SetSub(row, "无法读取"); }
    }
}
