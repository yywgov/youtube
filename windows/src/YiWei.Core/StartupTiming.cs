using System.Text;
using System.Text.Json.Nodes;

namespace YiWei.Core;

/// <summary>
/// Start-up stopwatch: named marks in milliseconds since the process started (first value of a name wins), plus
/// every navigation that started before the first page finished (a redirect there means the first page loads twice).
/// Written to the local diagnostics log on every start and to the CI smoke report.
/// </summary>
public sealed class StartupTiming
{
    /// <summary>
    /// Marks in the order the start-up usually reaches them (Windows app): main = managed code starts, env = Edge's
    /// browser process is up, window = first frame of the window drawn, webview = WebView2 ready, navStart = first
    /// request, dom = first page's DOMContentLoaded, shown = web view revealed, navDone = first page finished,
    /// content = its largest contentful paint (what looks "loaded").
    /// </summary>
    public static readonly string[] Order = { "main", "loaded", "env", "window", "webview", "navStart", "dom", "shown", "navDone", "content" };

    private readonly Dictionary<string, long> marks = new();
    private readonly List<string> navs = new();
    private bool firstPageDone;

    public long? this[string name] { get { lock (marks) return marks.TryGetValue(name, out var v) ? v : null; } }

    public void Mark(string name, double msSinceStart)
    {
        lock (marks)
        {
            if (marks.ContainsKey(name)) return;
            marks[name] = (long)Math.Round(Math.Max(0, msSinceStart));
            if (name == "navDone") firstPageDone = true;
        }
    }

    /// <summary>A navigation started; only the ones before the first page finished are kept (at most 10).</summary>
    public void Navigation(string uri, bool redirect)
    {
        lock (marks)
        {
            if (firstPageDone || navs.Count >= 10) return;
            var shown = uri;
            if (Uri.TryCreate(uri, UriKind.Absolute, out var u)) shown = u.Host + u.AbsolutePath;
            navs.Add((redirect ? "302→" : "") + shown);
        }
    }

    public IReadOnlyList<string> Navigations { get { lock (marks) return navs.ToArray(); } }

    /// <summary>One line: "main 210 · window 640 · … · navDone 2950 ms · navs m.youtube.com/".</summary>
    public string Summary()
    {
        var sb = new StringBuilder();
        lock (marks)
        {
            foreach (var k in Order.Concat(marks.Keys.Except(Order)))
                if (marks.TryGetValue(k, out var v)) sb.Append(sb.Length == 0 ? "" : " · ").Append(k).Append(' ').Append(v);
            sb.Append(" ms · navs ").Append(navs.Count == 0 ? "-" : string.Join(" > ", navs));
        }
        return sb.ToString();
    }

    public JsonObject ToJson()
    {
        var o = new JsonObject();
        lock (marks)
        {
            foreach (var k in Order.Concat(marks.Keys.Except(Order)))
                if (marks.TryGetValue(k, out var v)) o[k] = v;
            o["navs"] = new JsonArray(navs.Select(n => (JsonNode?)JsonValue.Create(n)).ToArray());
        }
        return o;
    }
}
