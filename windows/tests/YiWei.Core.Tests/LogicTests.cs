using System.Text;
using Xunit;

namespace YiWei.Core.Tests;

public class ReleaseTests
{
    private static string Rel(string tag, bool draft = false, bool pre = false, bool withExe = true, string? digest = null, string body = "说明") =>
        "{\"tag_name\":\"" + tag + "\",\"draft\":" + (draft ? "true" : "false") + ",\"prerelease\":" + (pre ? "true" : "false") +
        ",\"html_url\":\"https://github.com/yywgov/youtube/releases/tag/" + tag + "\",\"body\":\"" + body + "\",\"assets\":[" +
        (withExe ? "{\"name\":\"YiWei-Windows-" + (Releases.WinVersion(tag) ?? "x") + ".exe\",\"size\":123,\"browser_download_url\":\"https://e/" + tag + "\"" +
                   (digest != null ? ",\"digest\":\"sha256:" + digest + "\"" : "") + "}," +
                   "{\"name\":\"YiWei-Windows-" + (Releases.WinVersion(tag) ?? "x") + ".exe.sha256\",\"browser_download_url\":\"https://e/" + tag + ".sha256\"}"
                 : "{\"name\":\"YiWei-1.35.1.apk\",\"browser_download_url\":\"https://e/apk\"}") + "]}";

    [Fact]
    public void Only_windows_tags_count()
    {
        Assert.Equal("1.0.0", Releases.WinVersion("win-v1.0.0"));
        Assert.Null(Releases.WinVersion("v1.35.1"));
        Assert.Null(Releases.WinVersion("win-v1.0"));
        Assert.Null(Releases.WinVersion("win-v1.0.0-beta"));
        Assert.Null(Releases.WinVersion(null));
    }

    [Fact]
    public void Picks_newest_published_windows_release_and_ignores_android()
    {
        var hex = new string('a', 64);
        var json = "[" + string.Join(",",
            Rel("v9.9.9", withExe: false),           // Android, higher number: never picked
            Rel("win-v1.2.0", pre: true),            // pre-release
            Rel("win-v1.3.0", draft: true),          // draft
            Rel("win-v1.0.0"),
            Rel("win-v1.1.0", digest: hex),
            Rel("win-v1.10.0", withExe: false)) + "]"; // no exe asset
        var r = Releases.PickNewest(json)!;
        Assert.Equal("win-v1.1.0", r.Tag);
        Assert.Equal("1.1.0", r.Version);
        Assert.Equal("YiWei-Windows-1.1.0.exe", r.ExeName);
        Assert.Equal(hex, r.DigestSha256);
        Assert.Equal("https://e/win-v1.1.0.sha256", r.ShaUrl);
        Assert.Equal(123, r.ExeSize);
    }

    [Fact]
    public void Android_only_list_has_no_windows_release()
    {
        Assert.Null(Releases.PickNewest("[" + Rel("v1.35.1", withExe: false) + "]"));
        Assert.Null(Releases.PickNewest("[]"));
        Assert.Throws<FormatException>(() => Releases.PickNewest("{\"message\":\"API rate limit exceeded\"}"));
    }

    [Theory]
    [InlineData("1.0.0", "1.0.0", 0)]
    [InlineData("1.10.0", "1.9.0", 1)]
    [InlineData("win-v1.0.1", "1.0.0", 1)]
    [InlineData("1.0.0-dev.3", "1.0.0", -1)]
    [InlineData("v2.0", "1.99.99", 1)]
    [InlineData("1.0.0+build", "1.0.0", 0)]
    public void Compares_versions_like_android(string a, string b, int want) => Assert.Equal(want, Math.Sign(Releases.CompareVersions(a, b)));

    [Fact]
    public void Sha_file_and_notes()
    {
        var hex = "ABCDEF0123456789abcdef0123456789ABCDEF0123456789abcdef0123456789";
        Assert.Equal(hex.ToLowerInvariant(), Releases.ParseShaFile(hex + "  YiWei-Windows-1.0.0.exe\n"));
        Assert.Equal(hex.ToLowerInvariant(), Releases.ParseShaFile(hex));
        Assert.Null(Releases.ParseShaFile("not a hash"));
        Assert.Equal("新功能", Releases.CleanNotes("新功能\n\nSHA-256（YiWei-Windows-1.0.0.exe）：`abc`\n"));
        using var ms = new MemoryStream(Encoding.ASCII.GetBytes("abc"));
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", Releases.Sha256Hex(ms));
    }
}

public class SettingsTests
{
    [Fact]
    public void Bad_or_missing_file_gives_defaults()
    {
        Assert.Equal("auto", Settings.Parse("not json").Quality);
        Assert.True(Settings.Parse("{}").SponsorBlock);
        var s = Settings.Parse("{\"quality\":\"8k\",\"seenMin\":33,\"rate\":\"9\",\"sponsorCats\":\"intro,bogus,sponsor\",\"nextSource\":\"x\"}");
        Assert.Equal("auto", s.Quality);
        Assert.Equal(80, s.SeenMin);
        Assert.Equal("1", s.Rate);
        Assert.Equal("sponsor,intro", s.SponsorCats);   // known ones, canonical order
        Assert.Equal("rec", s.NextSource);
    }

    [Fact]
    public void Round_trip_keeps_values_and_window()
    {
        var s = new Settings { Quality = "720", Amoled = false, BlockWords = "a\nb", Window = new WindowPlacement { Left = 10, Top = 20, Width = 900, Height = 700, Maximized = true } };
        var t = Settings.Parse(s.ToJson());
        Assert.Equal("720", t.Quality);
        Assert.False(t.Amoled);
        Assert.Equal(new[] { "a", "b" }, Settings.Lines(t.BlockWords));
        Assert.True(t.Window!.Maximized);
        Assert.Equal(900, t.Window.Width);
    }

    [Fact]
    public void Lines_trim_dedupe()
    {
        Assert.Equal(new[] { "x", "y" }, Settings.Lines(" x \r\n\r\ny\nx\n"));
        Assert.Empty(Settings.Lines(null));
    }

    [Fact]
    public void Save_and_load_file()
    {
        var dir = Path.Combine(Path.GetTempPath(), "yiwei-test-" + Guid.NewGuid().ToString("N"));
        var f = Path.Combine(dir, "settings.json");
        new Settings { StartPage = "subs" }.Save(f);
        Assert.Equal("subs", Settings.Load(f).StartPage);
        Assert.False(File.Exists(f + ".tmp"));
        Directory.Delete(dir, true);
        Assert.Equal("home", Settings.Load(f).StartPage);
    }

    [Fact]
    public void Window_placement_fits_the_desktop()
    {
        var p = new WindowPlacement { Left = 100, Top = 100, Width = 1200, Height = 800 };
        Assert.NotNull(p.FitInto(0, 0, 1920, 1080));
        Assert.Null(p.FitInto(-3000, 0, 1920, 1080));                                   // its monitor is gone
        Assert.Null(new WindowPlacement { Width = 100, Height = 100 }.FitInto(0, 0, 1920, 1080)); // too small
        var big = new WindowPlacement { Left = 0, Top = 0, Width = 5000, Height = 3000 }.FitInto(0, 0, 1920, 1080)!;
        Assert.Equal(1920, big.Width);
        Assert.Equal(1080, big.Height);
    }
}

public class WebTests
{
    [Fact]
    public void Net_block_matches_like_android()
    {
        Assert.Equal("doubleclick.net", NetBlock.Match("https://static.doubleclick.net/instream/ad_status.js"));
        Assert.Equal("/pagead/", NetBlock.Match("https://m.youtube.com/pagead/viewthroughconversion/1"));
        Assert.Equal("/youtubei/v1/log_event", NetBlock.Match("https://m.youtube.com/youtubei/v1/log_event?alt=json"));
        Assert.Equal("google.com/ads", NetBlock.Match("https://www.google.com/ads/x"));
        Assert.Null(NetBlock.Match("https://m.youtube.com/api/stats/watchtime?x=1"));   // history must keep working
        Assert.Null(NetBlock.Match("https://rr1---sn.googlevideo.com/videoplayback?x"));
        Assert.Null(NetBlock.Match("https://m.youtube.com/youtubei/v1/player"));
        Assert.Null(NetBlock.Match("https://notdoubleclick.net/x"));
        Assert.Null(NetBlock.Match("garbage"));
    }

    [Fact]
    public void Every_block_rule_has_a_webview2_filter()
    {
        var f = NetBlock.WebView2Filters().ToList();
        Assert.Contains("*://*.doubleclick.net/*", f);
        Assert.Contains("*://*.youtube.com/pagead/*", f);
        Assert.Contains("*://*.youtube.com/youtubei/v1/log_event*", f);
        Assert.DoesNotContain(f, x => x.Contains("googlevideo"));
        Assert.Equal(NetBlock.BlockedHostSuffixes.Length * 2 + NetBlock.BlockedYtPaths.Length * 2 + 3, f.Count);
    }

    [Fact]
    public void Youtube_addresses_go_to_the_mobile_site()
    {
        Assert.Equal("https://m.youtube.com/watch?v=dQw4w9WgXcQ&t=5", YouTubeUrls.ToMobile("https://www.youtube.com/watch?v=dQw4w9WgXcQ&t=5"));
        Assert.Equal("https://m.youtube.com/?x=1", YouTubeUrls.ToMobile("https://www.youtube.com/?app=desktop&x=1"));
        Assert.Equal("https://m.youtube.com/watch?v=dQw4w9WgXcQ", YouTubeUrls.ToMobile("https://youtu.be/dQw4w9WgXcQ"));
        Assert.Null(YouTubeUrls.ToMobile("https://m.youtube.com/watch?v=dQw4w9WgXcQ"));
        Assert.Null(YouTubeUrls.ToMobile("https://www.youtube.com/signin?next=/"));      // sign-in stays where it is
        Assert.Null(YouTubeUrls.ToMobile("https://accounts.google.com/"));
        Assert.Null(YouTubeUrls.ToMobile("javascript:alert(1)"));
        Assert.True(YouTubeUrls.IsYouTubeHost("m.youtube.com"));
        Assert.False(YouTubeUrls.IsYouTubeHost("youtube.com.evil.cn"));
    }

    [Fact]
    public void Pref_cookie_gets_app_m()
    {
        Assert.Equal("f6=400&app=m", YouTubeUrls.PrefWithMobile(null));        // first run: dark theme too
        Assert.Equal("f6=40000000&app=m", YouTubeUrls.PrefWithMobile("f6=40000000&app=desktop"));
        Assert.Equal("tz=Asia.Shanghai&app=m", YouTubeUrls.PrefWithMobile("tz=Asia.Shanghai"));
        Assert.Null(YouTubeUrls.PrefWithMobile("f6=400&app=m"));
    }

    [Fact]
    public void Hard_reload_url_like_android()
    {
        Assert.StartsWith("https://m.youtube.com/?ytlr=", YouTubeUrls.HardReloadUrl("https://m.youtube.com/watch?v=dQw4w9WgXcQ", 1000));
        var u = YouTubeUrls.HardReloadUrl("https://m.youtube.com/feed/subscriptions?ytlr=old", 36);
        Assert.Equal("https://m.youtube.com/feed/subscriptions?ytlr=10", u);
        Assert.StartsWith("https://m.youtube.com/?ytlr=", YouTubeUrls.HardReloadUrl("https://evil.example/", 1));
    }

    [Fact]
    public void Sponsorblock_prefix_and_segments()
    {
        Assert.Equal("5f6b", SponsorBlockApi.Prefix("dQw4w9WgXcQ"));
        Assert.True(SponsorBlockApi.ValidVideoId("dQw4w9WgXcQ"));
        Assert.False(SponsorBlockApi.ValidVideoId("bad id!"));
        Assert.Contains("/api/skipSegments/5f6b?categories=", SponsorBlockApi.Url("dQw4w9WgXcQ", new[] { "sponsor" }));
        var answer = "[{\"videoID\":\"other\",\"segments\":[{\"segment\":[1,2],\"category\":\"sponsor\",\"actionType\":\"skip\"}]}," +
                     "{\"videoID\":\"dQw4w9WgXcQ\",\"segments\":[{\"segment\":[10.5,20],\"category\":\"sponsor\",\"actionType\":\"skip\"}," +
                     "{\"segment\":[30,40],\"category\":\"intro\",\"actionType\":\"skip\"},{\"segment\":[50,60],\"category\":\"sponsor\",\"actionType\":\"mute\"}]}]";
        Assert.Equal("[[10.5,20,\"sponsor\"]]", SponsorBlockApi.Segments(answer, "dQw4w9WgXcQ", new[] { "sponsor" }));
        Assert.Equal("[]", SponsorBlockApi.Segments("[]", "dQw4w9WgXcQ", new[] { "sponsor" }));
    }
}

public class StartupTimingTests
{
    [Fact]
    public void First_mark_wins_and_summary_keeps_start_up_order()
    {
        var t = new YiWei.Core.StartupTiming();
        t.Mark("navDone", 3000.4);
        t.Mark("main", 120);
        t.Mark("window", 480.6);
        t.Mark("main", 999);
        Assert.Equal(120, t["main"]);
        Assert.Equal(481, t["window"]);
        Assert.Null(t["dom"]);
        Assert.StartsWith("main 120 · window 481 · navDone 3000 ms", t.Summary());
        Assert.Equal(3000, (long)t.ToJson()["navDone"]!);
    }

    [Fact]
    public void Navigations_are_kept_only_until_the_first_page_is_done()
    {
        var t = new YiWei.Core.StartupTiming();
        t.Navigation("https://m.youtube.com/?x=1", false);
        t.Navigation("https://www.youtube.com/", true);
        t.Mark("navDone", 10);
        t.Navigation("https://m.youtube.com/watch?v=abc", false);
        Assert.Equal(new[] { "m.youtube.com/", "302→www.youtube.com/" }, t.Navigations);
        Assert.Contains("navs m.youtube.com/ > 302→www.youtube.com/", t.Summary());
    }
}
