namespace YiWei.Core;

/// <summary>
/// Network-level blocking of ad / tracking / telemetry requests: the same lists and rule as Android's
/// webview/AdBlocker.java (a unit test reads that file and fails when the two drift apart).
/// Deliberately not blocked: /api/stats/watchtime and /api/stats/playback (history and resume depend on them)
/// and googlevideo.com.
/// </summary>
public static class NetBlock
{
    public static readonly string[] BlockedHostSuffixes =
    {
        "doubleclick.net",
        "googleadservices.com",
        "googlesyndication.com",
        "google-analytics.com",
        "googletagmanager.com",
        "googletagservices.com",
        "adservice.google.com",
        "app-measurement.com",
        "imasdk.googleapis.com",
        "2mdn.net",
    };

    public static readonly string[] BlockedYtPaths =
    {
        "/pagead/",
        "/ptracking",
        "/api/stats/ads",
        "/api/stats/atr",
        "/youtubei/v1/log_event",
        "/youtubei/v1/player/ad_break",
        "/get_midroll_info",
        "/pcs/activeview",
        "/csi_204",
        "/error_204",
    };

    /// <summary>The rule a request falls under, or null (AdBlocker.match).</summary>
    public static string? Match(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return null;
        var host = u.Host.ToLowerInvariant();
        if (host.Length == 0) return null;
        foreach (var s in BlockedHostSuffixes)
            if (host == s || host.EndsWith("." + s, StringComparison.Ordinal)) return s;
        var path = u.AbsolutePath;
        if (host.EndsWith("youtube.com", StringComparison.Ordinal))
            foreach (var p in BlockedYtPaths)
                if (path.StartsWith(p, StringComparison.Ordinal)) return p;
        if (host == "www.google.com" && (path.StartsWith("/pagead/") || path.StartsWith("/ads/"))) return "google.com/ads";
        if (host == "play.google.com" && path.StartsWith("/log")) return "play.google.com/log";
        return null;
    }

    /// <summary>
    /// WebView2 request filters (wildcard URIs) that cover every rule above, so only candidate requests reach
    /// the app; <see cref="Match"/> still decides. Keeps the hot path (video, thumbnails, the page) untouched.
    /// </summary>
    public static IEnumerable<string> WebView2Filters()
    {
        foreach (var s in BlockedHostSuffixes)
        {
            yield return "*://" + s + "/*";
            yield return "*://*." + s + "/*";
        }
        foreach (var p in BlockedYtPaths)
        {
            var path = p.EndsWith('/') ? p + "*" : p + "*";
            yield return "*://*.youtube.com" + path;
            yield return "*://youtube.com" + path;
        }
        yield return "*://www.google.com/pagead/*";
        yield return "*://www.google.com/ads/*";
        yield return "*://play.google.com/log*";
    }
}
