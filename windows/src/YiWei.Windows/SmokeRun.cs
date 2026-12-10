using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace YiWei.Windows;

/// <summary>
/// CI start-up check (--smoke result.json --data-dir dir): start, open m.youtube.com, then report whether the
/// WebView2 runtime ran, the page loaded, the shared script was injected (window.__ytl, its self check) and the
/// bridge answered. Exit codes: 0 injected, 2 page loaded but no injection (e.g. YouTube showed a consent /
/// "unusual traffic" page to the CI machine), 3 WebView2 runtime missing, 4 WebView2 failed to start,
/// 5 timed out, 6 Edge's browser process exited, 1 crash.
/// With --tour (win-v1.0.2) it then walks the desktop parts with real (DevTools-protocol) input: the settings
/// window, the card menu on a right click, a video grid and the watch page layout at two widths, the player keys,
/// the mouse back button and Ctrl + L. The tour reports what it saw; only a crash fails the run.
/// </summary>
internal sealed class SmokeRun
{
    public static bool TourWanted;

    private readonly string output;
    private readonly Dictionary<string, int> messages = new();
    private readonly DispatcherTimer timeout = new();
    private MainWindow? win;
    private bool done, checking;
    private string nav = "";
    private object? tour;

    public SmokeRun(string output)
    {
        this.output = Path.GetFullPath(output);
        timeout.Interval = TimeSpan.FromSeconds(TourWanted ? 260 : 90);
        timeout.Tick += (_, _) => Done(5, "timed out; navigation: " + nav);
    }

    public void Started(MainWindow w)
    {
        win = w;
        timeout.Interval = TimeSpan.FromSeconds(TourWanted ? 260 : 90);
        timeout.Start();
    }

    public void Note(string m) { lock (messages) messages[m] = messages.TryGetValue(m, out var n) ? n + 1 : 1; }

    private int Count(string m) { lock (messages) return messages.TryGetValue(m, out var n) ? n : 0; }

    public async void Loaded(bool ok, string status)
    {
        nav = (ok ? "ok" : "failed") + " " + status;
        if (checking || done || win == null) return;
        checking = true;
        await Task.Delay(TimeSpan.FromSeconds(12));   // the script's deferred start-up work and its self check
        var r = await win.Eval("JSON.stringify({injected:!!window.__ytl,bridge:!!window.YTL,host:location.host,path:location.pathname," +
                               "selfCheck:(window.ytl&&ytl._&&ytl._.selfCheck)?ytl._.selfCheck(true):null,desktopCss:!!document.getElementById('ytlw-desktop'),title:document.title})");
        string page = r == null ? "null" : JsonSerializer.Deserialize<string>(r) ?? "null";
        bool injected = page.Contains("\"injected\":true");
        if (injected && TourWanted)
        {
            try { tour = await Tour(win); }
            catch (Exception e) { tour = "tour failed: " + e.GetType().Name + ": " + e.Message; }
        }
        Done(injected ? 0 : 2, "page: " + page);
    }

    // ===================== --tour =====================

    private const string GridJs = "(function(){var q=function(s){return document.querySelectorAll(s)};var it=[].slice.call(q('ytm-rich-item-renderer')).filter(function(e){return e.offsetParent});" +
        "var xs={};it.forEach(function(e){xs[Math.round(e.getBoundingClientRect().x)]=1});var f=it[0];var fr=f?f.getBoundingClientRect():null;" +
        "var th=f?f.querySelector('img'):null;var tr=th?th.getBoundingClientRect():null;var pb=document.querySelector('ytm-pivot-bar-renderer');" +
        "var bf=[].slice.call(q('*')).filter(function(e){var c=getComputedStyle(e);return c.backdropFilter&&c.backdropFilter!=='none'}).length;" +
        "return JSON.stringify({w:innerWidth,path:location.pathname,cards:it.length,cols:Object.keys(xs).length,card:fr?[Math.round(fr.x),Math.round(fr.width),Math.round(fr.height)]:null," +
        "thumb:tr?[Math.round(tr.width),Math.round(tr.height)]:null,blur:bf,bar:pb?[getComputedStyle(pb).backgroundColor,Math.round(pb.getBoundingClientRect().width)]:null," +
        "css:!!document.getElementById('ytlw-desktop'),sw:document.documentElement.scrollWidth})})()";

    private const string ListJs = "(function(){var e=document.querySelector('ytm-video-with-context-renderer');var r=e?e.getBoundingClientRect():null;" +
        "return JSON.stringify({w:innerWidth,path:location.pathname,item:r?[Math.round(r.x),Math.round(r.width)]:null,sw:document.documentElement.scrollWidth})})()";

    // the watch page: rectangles of its main parts and the first levels of its tree (to tune desktop.css)
    private const string WatchJs = "(function(){function R(e){if(!e)return null;var r=e.getBoundingClientRect();return [Math.round(r.x),Math.round(r.y),Math.round(r.width),Math.round(r.height)]}" +
        "function S(s){return R(document.querySelector(s))}var out=[];function walk(e,d){if(!e||d>3||out.length>40)return;[].forEach.call(e.children,function(c){var r=c.getBoundingClientRect();" +
        "if(r.width>=120&&r.height>=20&&c.tagName!=='svg'){out.push(d+' '+c.tagName.toLowerCase()+(c.id?'#'+c.id:'')+(typeof c.className==='string'&&c.className?'.'+c.className.trim().split(/\\s+/).slice(0,2).join('.'):'')+' '+R(c).join(','));walk(c,d+1)}})}" +
        "walk(document.querySelector('ytm-app')||document.body,0);var v=document.querySelector('video');" +
        "return JSON.stringify({w:innerWidth,h:innerHeight,path:location.pathname,html:document.documentElement.className.slice(0,160),body:(document.body.className||'').slice(0,120)," +
        "player:S('#player-container-id'),size:S('.player-container .player-size'),holder:S('ytm-watch .player-size'),info:S('ytm-slim-video-metadata-section-renderer'),related:S('.related-items-container'),video:R(v),paused:v?v.paused:null,muted:v?v.muted:null,fs:!!document.fullscreenElement,sw:document.documentElement.scrollWidth,sh:document.documentElement.scrollHeight,tree:out})})()";

    private async Task<object> Tour(MainWindow w)
    {
        var r = new Dictionary<string, object?>();
        async Task Step(string name, Func<Task<object?>> f)
        {
            try { r[name] = await f(); }
            catch (Exception e) { r[name] = "error " + e.GetType().Name + ": " + e.Message; }
        }
        async Task<object?> Js(string code)
        {
            var s = await w.Eval(code);
            if (s == null) return null;
            var json = JsonSerializer.Deserialize<string>(s);
            return json == null ? null : JsonSerializer.Deserialize<JsonElement>(json);
        }

        w.Width = 1280;
        w.Height = 800;
        await Task.Delay(500);

        // native windows first: a WPF part missing from the exe would show up here as a crash
        await Step("settings", async () => { w.OpenSettings(); await Task.Delay(1500); var n = w.CloseSettings(); return n ? "opened and closed" : "not open"; });

        await Step("grid", async () => { await w.Go("https://m.youtube.com/@LofiGirl/videos", 9000); return await Js(GridJs); });
        await Step("rightClick", async () =>
        {
            var at = await Js("(function(){var e=[].slice.call(document.querySelectorAll('ytm-rich-item-renderer')).filter(function(x){return x.offsetParent})[0];if(!e)return null;" +
                              "var r=e.getBoundingClientRect();return JSON.stringify([Math.round(r.x+r.width/2),Math.round(r.y+Math.min(r.height/2,60))])})()");
            if (at is not JsonElement p || p.ValueKind != JsonValueKind.Array) return "no card on the page";
            int x = p[0].GetInt32(), y = p[1].GetInt32(), before = Count("cardMenu");
            await w.Mouse("right", x, y);
            await Task.Delay(1500);
            var opened = Count("cardMenu") > before;
            w.CloseOpenMenu();
            return opened ? "card menu opened" : "no card menu";
        });
        await Step("gridWide", async () => { w.SetZoom(0.67); await Task.Delay(2500); var j = await Js(GridJs); w.SetZoom(1); return j; });
        await Step("search", async () => { await w.Go("https://m.youtube.com/results?search_query=lofi", 7000); return await Js(ListJs); });
        await Step("watch", async () => { await w.Go("https://m.youtube.com/watch?v=dQw4w9WgXcQ", 12000); return await Js(WatchJs); });
        await Step("watchWide", async () => { w.SetZoom(0.67); await Task.Delay(2500); var j = await Js(WatchJs); w.SetZoom(1); await Task.Delay(1000); return j; });
        await Step("keys", async () =>
        {
            const string state = "(function(){var v=document.querySelector('video');return JSON.stringify(v?{p:v.paused,m:v.muted,t:Math.round(v.currentTime)}:null)})()";
            w.FocusPage();
            await Task.Delay(300);
            var o = new Dictionary<string, object?> { ["start"] = await Js(state) };
            await w.SendKey("m", "KeyM", 77); await Task.Delay(600); o["m"] = await Js(state);
            await w.SendKey("m", "KeyM", 77); await Task.Delay(600);
            await w.SendKey("k", "KeyK", 75); await Task.Delay(1200); o["k"] = await Js(state);
            await w.SendKey("l", "KeyL", 76); await Task.Delay(800); o["l"] = await Js(state);
            await w.SendKey("f", "KeyF", 70); await Task.Delay(1500);
            o["f"] = new { page = (await Js("JSON.stringify(!!document.fullscreenElement)"))?.ToString(), window = w.PageFullscreen,
                           error = (await Js("JSON.stringify(window.__ytlwFsErr||'')"))?.ToString(), focused = (await Js("JSON.stringify(document.hasFocus())"))?.ToString(),
                           button = (await Js("JSON.stringify(!!document.querySelector('#player-container-id .fullscreen-icon, #player-container-id button[aria-label*=\\'全屏\\']'))"))?.ToString() };
            await w.SendKey("Escape", "Escape", 27, text: false); await Task.Delay(1500);
            o["esc"] = new { page = (await Js("JSON.stringify(!!document.fullscreenElement)"))?.ToString(), window = w.PageFullscreen };
            return o;
        });
        await Step("mouseBack", async () =>
        {
            int before = Count("navBack");
            await w.Mouse("back", 300, 300);
            await Task.Delay(4000);
            return new { message = Count("navBack") - before, path = (await Js("JSON.stringify(location.pathname)"))?.ToString() };
        });
        await Step("ctrlL", async () =>
        {
            Clipboard.SetText("看看这个 https://youtu.be/jNQXAC9IVRw?si=abc");
            int before = Count("pasteLink");
            await w.SendKey("l", "KeyL", 76, modifiers: 2, text: false);
            await Task.Delay(5000);
            return new { message = Count("pasteLink") - before, url = w.Core?.Source };
        });
        return r;
    }

    public void Done(int code, string detail)
    {
        if (done) return;
        done = true;
        timeout.Stop();
        Dictionary<string, int> seen;
        lock (messages) seen = new Dictionary<string, int>(messages);
        var o = new
        {
            code,
            detail,
            app = App.Version,
            webView2 = win?.WebViewVersion ?? "无法读取",
            media = win?.MediaStatus ?? "",
            blocked = win?.BlockedToday ?? 0,
            timing = Boot.Timing.ToJson(),
            bridgeMessages = seen.Keys.OrderBy(x => x).ToArray(),
            tour,
            at = DateTimeOffset.Now.ToString("o")
        };
        try { File.WriteAllText(output, JsonSerializer.Serialize(o, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Diag.Log("smoke", e.Message); }
        Application.Current.Dispatcher.BeginInvoke(() => Application.Current.Shutdown(code));
    }
}
