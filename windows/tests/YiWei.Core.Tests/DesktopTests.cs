using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace YiWei.Core.Tests;

/// <summary>win-v1.0.2: desktop experience, recovery, single instance, monitors, updater resume, packaging.</summary>
public class DesktopTests
{
    [Theory]
    [InlineData("看这个 https://youtu.be/dQw4w9WgXcQ?si=abc 哈哈", "https://m.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ&t=42s。", "https://m.youtube.com/watch?v=dQw4w9WgXcQ&t=42s")]
    [InlineData("(https://youtube.com/@LofiGirl/videos)", "https://m.youtube.com/@LofiGirl/videos")]
    [InlineData("https://m.youtube.com/watch?v=jNQXAC9IVRw", "https://m.youtube.com/watch?v=jNQXAC9IVRw")]
    [InlineData("https://music.youtube.com/watch?v=jNQXAC9IVRw", "https://music.youtube.com/watch?v=jNQXAC9IVRw")]
    public void Clipboard_link_is_found_and_opened_on_the_mobile_site(string text, string want) =>
        Assert.Equal(want, Desktop.FindYouTubeLink(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("没有链接")]
    [InlineData("https://evil.example/?u=https://youtube.com")]
    [InlineData("https://youtu.be/")]
    [InlineData("https://notyoutube.com/watch?v=dQw4w9WgXcQ")]
    public void No_link_in_other_text(string? text) => Assert.Null(Desktop.FindYouTubeLink(text));

    [Theory]
    [InlineData("#000000", true)]
    [InlineData("#0f0f0f", true)]
    [InlineData("#ffffff", false)]
    [InlineData("#FFF", false)]
    [InlineData("rgb(15, 15, 15)", true)]
    [InlineData("rgba(255,255,255,0.9)", false)]
    public void Page_colour_decides_the_title_bar(string css, bool dark) => Assert.Equal(dark, Desktop.IsDarkColor(css));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("red")]
    [InlineData("#12")]
    public void Unknown_colour_is_unknown(string? css) => Assert.Null(Desktop.IsDarkColor(css));

    [Theory]
    [InlineData("HostNameNotResolved", true)]
    [InlineData("Disconnected", true)]
    [InlineData("CannotConnect", true)]
    [InlineData("Timeout", true)]
    [InlineData("OperationCanceled", false)]   // the app's own www → m redirect cancels a navigation
    [InlineData("CertificateExpired", false)]
    [InlineData(null, false)]
    public void Only_network_failures_get_the_offline_page(string? status, bool offline) => Assert.Equal(offline, Desktop.IsOfflineError(status));

    [Fact]
    public void Page_menu_keeps_editing_and_drops_developer_entries()
    {
        foreach (var keep in new[] { "copy", "paste", "cut", "selectAll", "back", "forward", "reload", "copyLinkLocation", "copyImage", "undo", "redo", "emoji" })
            Assert.True(Desktop.KeepMenuItem(keep), keep);
        foreach (var drop in new[] { "inspectElement", "print", "saveAs", "createQrCode", "share", "webCapture", "saveImageAs", "openLinkInNewWindow" })
            Assert.False(Desktop.KeepMenuItem(drop), drop);
        Assert.False(Desktop.KeepMenuItem(null));
    }

    [Fact]
    public void Shortcut_list_names_every_key_the_app_handles()
    {
        var all = string.Join(" ", Desktop.Shortcuts.Select(s => s.keys));
        foreach (var k in new[] { "空格", "K", "J", "L", "F", "M", "Esc", "F11", "Alt + ←", "Ctrl + L", "F5", "Ctrl + ,", "右键", "鼠标侧键" })
            Assert.Contains(k, all);
    }

    [Fact]
    public void Crash_recovery_never_loops()
    {
        var g = new CrashGuard();
        var t = new DateTime(2026, 12, 11, 10, 0, 0);
        Assert.True(g.ShouldRecover(t));
        Assert.True(g.ShouldRecover(t.AddSeconds(10)));
        Assert.True(g.ShouldRecover(t.AddSeconds(20)));
        Assert.False(g.ShouldRecover(t.AddSeconds(30)));          // 4th within 2 minutes: show a page instead
        Assert.True(g.ShouldRecover(t.AddMinutes(5)));            // old ones expired
        g.Reset();
        Assert.True(g.ShouldRecover(t.AddMinutes(5).AddSeconds(1)));
    }

    [Theory]
    [InlineData("dQw4w9WgXcQ", 83_500, null, "https://m.youtube.com/watch?v=dQw4w9WgXcQ&t=83s")]
    [InlineData("dQw4w9WgXcQ", 2_000, null, "https://m.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("", 0, "https://m.youtube.com/feed/subscriptions", "https://m.youtube.com/feed/subscriptions")]
    [InlineData("bad id!", 0, "https://evil.example/", "https://m.youtube.com/")]
    public void After_a_crash_the_same_video_and_second(string id, long pos, string? cur, string want) =>
        Assert.Equal(want, YouTubeUrls.ResumeUrl(id, pos, cur));

    [Fact]
    public void Second_start_hands_over_only_youtube_links()
    {
        Assert.Equal(InstanceMessage.Show, InstanceMessage.Encode(null));
        var enc = InstanceMessage.Encode("https://m.youtube.com/watch?v=dQw4w9WgXcQ");
        Assert.Equal("https://m.youtube.com/watch?v=dQw4w9WgXcQ", InstanceMessage.Decode(enc));
        Assert.Null(InstanceMessage.Decode(InstanceMessage.Show));
        Assert.Null(InstanceMessage.Decode("open\thttps://evil.example/x"));
        Assert.Null(InstanceMessage.Decode("open\tjavascript:alert(1)"));
        Assert.Null(InstanceMessage.Decode("open\thttp://m.youtube.com/"));
        Assert.Null(InstanceMessage.Decode(null));
        Assert.DoesNotContain("\n", InstanceMessage.Encode("https://m.youtube.com/\nshow"));
        Assert.Equal("https://m.youtube.com/watch?v=dQw4w9WgXcQ", InstanceMessage.FromArgument("https://youtu.be/dQw4w9WgXcQ"));
        Assert.Null(InstanceMessage.FromArgument("--updated"));
        Assert.Null(InstanceMessage.FromArgument("https://example.com/"));
    }

    private static readonly PixelRect Primary = new(0, 0, 1920, 1040);          // 1080p minus taskbar
    private static readonly PixelRect Right = new(1920, 0, 1920 + 2560, 1400);  // taller monitor to the right

    [Fact]
    public void Window_on_a_monitor_stays()
    {
        Assert.Null(MonitorFit.Fit(new PixelRect(100, 100, 1380, 900), new[] { Primary, Right }));
        Assert.Null(MonitorFit.Fit(new PixelRect(2000, 300, 3200, 1100), new[] { Primary, Right }));
        // partly off the left edge but the title bar shows enough
        Assert.Null(MonitorFit.Fit(new PixelRect(-600, 50, 700, 800), new[] { Primary }));
    }

    [Fact]
    public void Window_on_an_unplugged_monitor_moves_to_one_that_exists()
    {
        var f = MonitorFit.Fit(new PixelRect(2000, 300, 3200, 1100), new[] { Primary })!.Value;
        Assert.Equal(1200, f.Width);
        Assert.Equal(800, f.Height);
        Assert.True(f.Left >= 0 && f.Right <= 1920 && f.Top >= 0 && f.Bottom <= 1040);
    }

    [Fact]
    public void Window_in_the_dead_corner_of_an_L_shaped_desktop_moves()
    {
        // below the 1080p monitor, beside the taller one: inside the bounding box, on no screen
        var f = MonitorFit.Fit(new PixelRect(200, 1100, 1400, 1380), new[] { Primary, Right })!.Value;
        Assert.True(f.Bottom <= 1040 || f.Left >= 1920);
    }

    [Fact]
    public void Title_bar_above_the_screen_or_window_larger_than_it_is_corrected()
    {
        var up = MonitorFit.Fit(new PixelRect(100, -300, 1300, 500), new[] { Primary })!.Value;
        Assert.Equal(0, up.Top);
        var big = MonitorFit.Fit(new PixelRect(0, 0, 3000, 2000), new[] { Primary })!.Value;
        Assert.Equal(new PixelRect(0, 0, 1920, 1040), big);
        Assert.Null(MonitorFit.Fit(new PixelRect(0, 0, 10, 10), Array.Empty<PixelRect>()));
    }

    [Fact]
    public void Download_resumes_only_where_it_stopped()
    {
        Assert.Equal(Releases.ResumeAction.Append, Releases.ResumeFrom(1000, 206, 1000));
        Assert.Equal(Releases.ResumeAction.Restart, Releases.ResumeFrom(1000, 206, 0));      // range ignored partly
        Assert.Equal(Releases.ResumeAction.Restart, Releases.ResumeFrom(1000, 200, null));   // server sends the whole file
        Assert.Equal(Releases.ResumeAction.Restart, Releases.ResumeFrom(0, 200, null));
        Assert.Equal(Releases.ResumeAction.Discard, Releases.ResumeFrom(5000, 416, null));
        var sha = new string('a', 64);
        Assert.Equal("YiWei-Windows-1.0.3.exe.aaaaaaaaaaaaaaaa.part", Releases.PartFileName("YiWei-Windows-1.0.3.exe", sha));
        Assert.NotEqual(Releases.PartFileName("YiWei-Windows-1.0.3.exe", sha), Releases.PartFileName("YiWei-Windows-1.0.3.exe", new string('b', 64)));
        Assert.True(Releases.LooksLikeExe(Encoding.ASCII.GetBytes("MZ\x90")));
        Assert.False(Releases.LooksLikeExe(Encoding.ASCII.GetBytes("<!DOCTYPE html>")));
        Assert.False(Releases.LooksLikeExe(Array.Empty<byte>()));
    }

    /// <summary>The 1.0.0 / 1.0.1 updaters (same PickNewest) find a 1.0.2 release exactly as CI publishes it.</summary>
    [Fact]
    public void Older_versions_find_the_new_release_assets()
    {
        var wf = Repo.Read(".github", "workflows", "windows.yml");
        Assert.Contains("\"dist/YiWei-Windows-$v.exe\" \"dist/YiWei-Windows-$v.exe.sha256\"", wf);
        Assert.Contains("--latest=false", wf);
        var json = "[{\"tag_name\":\"win-v1.0.2\",\"draft\":false,\"prerelease\":false,\"body\":\"x\",\"html_url\":\"h\",\"assets\":[" +
                   "{\"name\":\"YiWei-Windows-1.0.2.exe\",\"size\":150000000,\"browser_download_url\":\"https://github.com/yywgov/youtube/releases/download/win-v1.0.2/YiWei-Windows-1.0.2.exe\"}," +
                   "{\"name\":\"YiWei-Windows-1.0.2.exe.sha256\",\"size\":65,\"browser_download_url\":\"https://github.com/yywgov/youtube/releases/download/win-v1.0.2/YiWei-Windows-1.0.2.exe.sha256\"}]}," +
                   "{\"tag_name\":\"v1.35.1\",\"draft\":false,\"prerelease\":false,\"assets\":[{\"name\":\"YiWei-1.35.1.apk\",\"browser_download_url\":\"a\"}]}]";
        var r = Releases.PickNewest(json)!;
        Assert.Equal("1.0.2", r.Version);
        Assert.True(Releases.CompareVersions(r.Version, "1.0.1") > 0 && Releases.CompareVersions(r.Version, "1.0.0") > 0);
        Assert.EndsWith(".sha256", r.ShaUrl);
    }

    // ---------- packaging and the desktop stylesheet ----------

    [Fact]
    public void Release_exe_has_no_ReadyToRun_and_leaves_Windows_Forms_out()
    {
        var csproj = Repo.Read("windows", "src", "YiWei.Windows", "YiWei.Windows.csproj");
        Assert.Contains("<PublishReadyToRun Condition=\"'$(PublishReadyToRun)' == ''\">false</PublishReadyToRun>", csproj);
        Assert.Contains("<EnableCompressionInSingleFile Condition=\"'$(EnableCompressionInSingleFile)' == ''\">false</EnableCompressionInSingleFile>", csproj);
        var unused = Regex.Match(csproj, "<YiWeiUnused>([^<]*)</YiWeiUnused>").Groups[1].Value.Split(';');
        Assert.Contains("System.Windows.Forms", unused);
        // never the parts a WPF + WebView2 app loads
        foreach (var keep in new[] { "PresentationFramework", "PresentationCore", "WindowsBase", "System.Xaml", "Microsoft.Web.WebView2.Wpf",
                                     "Microsoft.Web.WebView2.Core", "System.Windows.Controls.Ribbon", "System.Drawing.Primitives", "Microsoft.Win32.SystemEvents" })
            Assert.DoesNotContain(keep, unused);
        Assert.Contains("LogicalName=\"desktop.css\"", csproj);
    }

    [Fact]
    public void Desktop_stylesheet_is_static_and_never_blurs()
    {
        var css = Regex.Replace(Repo.Read("windows", "src", "YiWei.Windows", "web", "desktop.css"), @"/\*.*?\*/", "", RegexOptions.Singleline);
        foreach (Match m in Regex.Matches(css, @"backdrop-filter\s*:\s*([^;!}]+)")) Assert.Equal("none", m.Groups[1].Value.Trim());
        Assert.DoesNotMatch(@"(?<![-\w])(animation|transition)\s*:", css);
        Assert.DoesNotMatch(@"@keyframes", css);
        Assert.DoesNotMatch(@"(?<![-\w])(transform|filter|will-change)\s*:", css);
        Assert.Contains("grid-template-columns", css);
        Assert.Contains("@media (hover: hover) and (pointer: fine)", css);
    }

    [Fact]
    public void Android_bridge_has_no_desktop_flag()
    {
        // the shared script opens the card menu on a right click only when the bridge says desktop: true (Windows)
        var java = Repo.Java(Path.Combine("webview", "WebAppInterface.java"));
        Assert.DoesNotMatch(@"\bdesktop\b", java);
        var script = string.Join("\n", Directory.GetFiles(Path.Combine(Repo.Root, "src", "js"), "*.js").Select(File.ReadAllText));
        Assert.Contains("B.desktop !== true", script);
        Assert.Contains("desktop: true", Repo.Read("windows", "src", "YiWei.Windows", "web", "bridge.js"));
    }
}
