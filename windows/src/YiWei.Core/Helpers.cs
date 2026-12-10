using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace YiWei.Core;

/// <summary>SponsorBlock: same privacy-preserving lookup as Android (hash prefix, 410).</summary>
public static partial class SponsorBlockApi
{
    [GeneratedRegex(@"^[A-Za-z0-9_-]{6,20}$")]
    private static partial Regex VideoIdRe();

    public static bool ValidVideoId(string? id) => id != null && VideoIdRe().IsMatch(id);

    /// <summary>First 4 hex digits of sha256(videoId).</summary>
    public static string Prefix(string videoId)
    {
        var d = SHA256.HashData(Encoding.UTF8.GetBytes(videoId));
        return d[0].ToString("x2") + d[1].ToString("x2");
    }

    public static string Url(string videoId, IReadOnlyList<string> cats) =>
        "https://sponsor.ajay.app/api/skipSegments/" + Prefix(videoId) + "?categories=" + Uri.EscapeDataString(JsonSerializer.Serialize(cats));

    /// <summary>[[start,end,category],...] for this video from a bucket answer, chosen categories and "skip" only.</summary>
    public static string Segments(string json, string videoId, IReadOnlyList<string> cats)
    {
        var outList = new List<object[]>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var v in doc.RootElement.EnumerateArray())
            {
                if (v.ValueKind != JsonValueKind.Object || !v.TryGetProperty("videoID", out var vid) || vid.GetString() != videoId) continue;
                if (!v.TryGetProperty("segments", out var segs) || segs.ValueKind != JsonValueKind.Array) continue;
                foreach (var o in segs.EnumerateArray())
                {
                    if (!o.TryGetProperty("segment", out var seg) || seg.ValueKind != JsonValueKind.Array || seg.GetArrayLength() < 2) continue;
                    var cat = o.TryGetProperty("category", out var c) ? c.GetString() ?? "sponsor" : "sponsor";
                    var action = o.TryGetProperty("actionType", out var at) ? at.GetString() ?? "skip" : "skip";
                    if (action != "skip" || !cats.Contains(cat)) continue;
                    outList.Add(new object[] { seg[0].GetDouble(), seg[1].GetDouble(), cat });
                }
            }
        }
        return JsonSerializer.Serialize(outList);
    }
}

/// <summary>YouTube addresses: the app always shows the mobile site m.youtube.com (the shared script is written for it).</summary>
public static class YouTubeUrls
{
    public const string Home = "https://m.youtube.com/";
    public const string Subs = "https://m.youtube.com/feed/subscriptions";

    public static bool IsYouTubeHost(string? host)
    {
        if (string.IsNullOrEmpty(host)) return false;
        var h = host.ToLowerInvariant();
        return h == "youtube.com" || h.EndsWith(".youtube.com", StringComparison.Ordinal);
    }

    /// <summary>
    /// www.youtube.com / youtube.com page address → the same page on m.youtube.com, or null when it should load as is
    /// (already mobile, not YouTube, or a sign-in / account / embed path that must stay where it is).
    /// youtu.be/ID → m.youtube.com/watch?v=ID.
    /// </summary>
    public static string? ToMobile(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "https" && u.Scheme != "http")) return null;
        var host = u.Host.ToLowerInvariant();
        if (host == "youtu.be")
        {
            var id = u.AbsolutePath.Trim('/');
            return SponsorBlockApi.ValidVideoId(id) ? Home + "watch?v=" + id : null;
        }
        if (host != "www.youtube.com" && host != "youtube.com") return null;
        var p = u.AbsolutePath;
        string[] keep = { "/signin", "/logout", "/embed", "/account", "/t/", "/howyoutubeworks", "/premium", "/oops", "/redirect" };
        if (keep.Any(k => p.StartsWith(k, StringComparison.OrdinalIgnoreCase))) return null;
        var query = string.Join("&", (u.Query.TrimStart('?')).Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(q => !q.StartsWith("app=", StringComparison.Ordinal) && !q.StartsWith("persist_app=", StringComparison.Ordinal)));
        return "https://m.youtube.com" + p + (query.Length > 0 ? "?" + query : "") + u.Fragment;
    }

    /// <summary>
    /// The PREF cookie value with app=m (mobile site for a desktop browser; checked 2026-12: without it
    /// m.youtube.com answers a desktop UA with a redirect to www) and, on first run, f6=400 (dark theme).
    /// Returns null when the value already has app=m.
    /// </summary>
    public static string? PrefWithMobile(string? current)
    {
        var parts = (current ?? "").Split('&', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (parts.Contains("app=m")) return null;
        parts.RemoveAll(p => p.StartsWith("app=", StringComparison.Ordinal));
        if (current == null) parts.Add("f6=400");   // no PREF at all: first run, ask for YouTube's dark theme like Android
        parts.Add("app=m");
        return string.Join("&", parts);
    }

    /// <summary>Address for "refresh": as Android's hardReload, the current list (home on a video page) with a cache-busting ytlr param.</summary>
    public static string HardReloadUrl(string? current, long nowMs)
    {
        string baseUrl = Home;
        if (current != null && Uri.TryCreate(current, UriKind.Absolute, out var u) && u.Scheme == "https" && IsYouTubeHost(u.Host)
            && !u.AbsolutePath.StartsWith("/watch", StringComparison.Ordinal) && !u.AbsolutePath.StartsWith("/shorts", StringComparison.Ordinal))
            baseUrl = current;
        var b = new UriBuilder(baseUrl);
        var q = (b.Query.TrimStart('?')).Split('&', StringSplitOptions.RemoveEmptyEntries).Where(x => !x.StartsWith("ytlr=", StringComparison.Ordinal)).ToList();
        q.Add("ytlr=" + ToBase36(nowMs));
        b.Query = string.Join("&", q);
        b.Port = -1;
        return b.Uri.AbsoluteUri;
    }

    /// <summary>
    /// Where to return after the page process crashed (Android 242): the video that was open at the second it had
    /// reached (5 s or more), else the current YouTube page, else home.
    /// </summary>
    public static string ResumeUrl(string? videoId, long posMs, string? current)
    {
        if (SponsorBlockApi.ValidVideoId(videoId))
            return Home + "watch?v=" + videoId + (posMs >= 5000 ? "&t=" + (posMs / 1000) + "s" : "");
        if (current != null && Uri.TryCreate(current, UriKind.Absolute, out var u) && u.Scheme == "https" && IsYouTubeHost(u.Host))
            return current;
        return Home;
    }

    private static string ToBase36(long v)
    {
        const string d = "0123456789abcdefghijklmnopqrstuvwxyz";
        if (v <= 0) return "0";
        var sb = new StringBuilder();
        while (v > 0) { sb.Insert(0, d[(int)(v % 36)]); v /= 36; }
        return sb.ToString();
    }
}

/// <summary>Remote rules: rules/rules.json from this repository, accepted only when it matches rules.json.sha256 (as Android RemoteRules).</summary>
public static class RemoteRulesCheck
{
    public const string RulesUrl = "https://raw.githubusercontent.com/yywgov/youtube/main/rules/rules.json";
    public const string ShaUrl = "https://raw.githubusercontent.com/yywgov/youtube/main/rules/rules.json.sha256";

    /// <summary>The rules JSON when bytes match the published hash and schema is 1 with a positive version; else null.</summary>
    public static string? Verify(byte[] rules, string shaText, out int version)
    {
        version = 0;
        var want = Releases.ParseShaFile(shaText);
        if (want == null) return null;
        var got = Convert.ToHexString(SHA256.HashData(rules)).ToLowerInvariant();
        if (got != want) return null;
        try
        {
            var text = Encoding.UTF8.GetString(rules);
            using var doc = JsonDocument.Parse(text);
            var r = doc.RootElement;
            if (!r.TryGetProperty("schema", out var sc) || sc.ValueKind != JsonValueKind.Number || sc.GetInt32() != 1) return null;
            if (!r.TryGetProperty("version", out var v) || v.ValueKind != JsonValueKind.Number || v.GetInt32() < 1) return null;
            version = v.GetInt32();
            return text;
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }
}

/// <summary>Saved window position and size (device-independent units).</summary>
public sealed class WindowPlacement
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool Maximized { get; set; }

    public const double MinWidth = 480, MinHeight = 360;

    /// <summary>
    /// The placement to restore, or null when it does not fit: too small, or less than 120×80 of it on the
    /// visible desktop (a monitor that is gone). Size is clamped to the desktop.
    /// </summary>
    public WindowPlacement? FitInto(double vLeft, double vTop, double vWidth, double vHeight)
    {
        if (!(Width >= MinWidth && Height >= MinHeight) || double.IsNaN(Left) || double.IsNaN(Top) || vWidth <= 0 || vHeight <= 0) return null;
        double w = Math.Min(Width, vWidth), h = Math.Min(Height, vHeight);
        double ix = Math.Min(Left + w, vLeft + vWidth) - Math.Max(Left, vLeft);
        double iy = Math.Min(Top + h, vTop + vHeight) - Math.Max(Top, vTop);
        if (ix < 120 || iy < 80) return null;
        return new WindowPlacement { Left = Left, Top = Top, Width = w, Height = h, Maximized = Maximized };
    }
}
