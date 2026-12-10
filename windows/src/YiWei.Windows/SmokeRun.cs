using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace YiWei.Windows;

/// <summary>
/// CI start-up check (--smoke result.json --data-dir dir): start, open m.youtube.com, then report whether the
/// WebView2 runtime ran, the page loaded, the shared script was injected (window.__ytl, its self check) and the
/// bridge answered. Exit codes: 0 injected, 2 page loaded but no injection (e.g. YouTube showed a consent /
/// "unusual traffic" page to the CI machine), 3 WebView2 runtime missing, 4 WebView2 failed to start,
/// 5 timed out, 1 crash.
/// </summary>
internal sealed class SmokeRun
{
    private readonly string output;
    private readonly HashSet<string> messages = new();
    private readonly DispatcherTimer timeout = new() { Interval = TimeSpan.FromSeconds(90) };
    private MainWindow? win;
    private bool done, checking;
    private string nav = "";

    public SmokeRun(string output)
    {
        this.output = Path.GetFullPath(output);
        timeout.Tick += (_, _) => Done(5, "timed out; navigation: " + nav);
    }

    public void Started(MainWindow w)
    {
        win = w;
        timeout.Start();
    }

    public void Note(string m) { lock (messages) messages.Add(m); }

    public async void Loaded(bool ok, string status)
    {
        nav = (ok ? "ok" : "failed") + " " + status;
        if (checking || done || win == null) return;
        checking = true;
        await Task.Delay(TimeSpan.FromSeconds(12));   // the script's deferred start-up work and its self check
        var r = await win.Eval("JSON.stringify({injected:!!window.__ytl,bridge:!!window.YTL,host:location.host,path:location.pathname," +
                               "selfCheck:(window.ytl&&ytl._&&ytl._.selfCheck)?ytl._.selfCheck(true):null,title:document.title})");
        string page = r == null ? "null" : JsonSerializer.Deserialize<string>(r) ?? "null";
        bool injected = page.Contains("\"injected\":true");
        Done(injected ? 0 : 2, "page: " + page);
    }

    public void Done(int code, string detail)
    {
        if (done) return;
        done = true;
        timeout.Stop();
        string[] seen;
        lock (messages) seen = messages.OrderBy(x => x).ToArray();
        var o = new
        {
            code,
            detail,
            app = App.Version,
            webView2 = win?.WebViewVersion ?? "无法读取",
            media = win?.MediaStatus ?? "",
            blocked = win?.BlockedToday ?? 0,
            timing = Boot.Timing.ToJson(),
            bridgeMessages = seen,
            at = DateTimeOffset.Now.ToString("o")
        };
        try { File.WriteAllText(output, JsonSerializer.Serialize(o, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Diag.Log("smoke", e.Message); }
        Application.Current.Dispatcher.BeginInvoke(() => Application.Current.Shutdown(code));
    }
}
