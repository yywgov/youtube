using System.Globalization;
using System.Text.RegularExpressions;

namespace YiWei.Core;

/// <summary>Desktop helpers of the Windows app (win-v1.0.2) that need no window: testable here.</summary>
public static partial class Desktop
{
    // ---------- Ctrl + L: a YouTube link from the clipboard (Android Logic.findYouTubeLink, same pattern) ----------

    [GeneratedRegex(@"https?://(?:[\w-]+\.)?(?:youtube\.com|youtu\.be)/\S+", RegexOptions.IgnoreCase)]
    private static partial Regex YtLink();

    /// <summary>
    /// The first YouTube link in a text, as the address the app opens (m.youtube.com; youtu.be → watch?v=), or
    /// null. Only youtube.com / youtu.be hosts count, so "evil.com/?youtube.com/x" is not a link.
    /// </summary>
    public static string? FindYouTubeLink(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        foreach (Match m in YtLink().Matches(text.Length > 4000 ? text[..4000] : text))
        {
            var raw = m.Value.TrimEnd('.', ',', ')', ']', '>', '"', '\'', '。', '，', '）');
            if (!Uri.TryCreate(raw, UriKind.Absolute, out var u)) continue;
            var host = u.Host.ToLowerInvariant();
            if (host != "youtu.be" && !YouTubeUrls.IsYouTubeHost(host)) continue;
            var mobile = YouTubeUrls.ToMobile(raw);
            if (mobile != null) return mobile;
            if (host == "youtu.be") continue;   // youtu.be without a valid video id
            return "https://" + host + u.PathAndQuery + u.Fragment;
        }
        return null;
    }

    // ---------- title bar colour from the page's theme colour ----------

    /// <summary>True for a dark CSS colour (#rgb, #rrggbb, rgb()/rgba()); null when it cannot be read.</summary>
    public static bool? IsDarkColor(string? css)
    {
        if (string.IsNullOrWhiteSpace(css)) return null;
        var c = css.Trim().ToLowerInvariant();
        int r, g, b;
        if (c.StartsWith('#'))
        {
            var h = c[1..];
            if (h.Length == 3) h = string.Concat(h.Select(x => new string(x, 2)));
            if (h.Length != 6 || !int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)) return null;
            r = (v >> 16) & 255; g = (v >> 8) & 255; b = v & 255;
        }
        else
        {
            var m = Regex.Match(c, @"^rgba?\(\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})");
            if (!m.Success) return null;
            r = Math.Min(255, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
            g = Math.Min(255, int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
            b = Math.Min(255, int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture));
        }
        // perceived brightness (ITU-R BT.601)
        return (0.299 * r + 0.587 * g + 0.114 * b) < 128;
    }

    // ---------- navigation errors: which ones mean "no network" (friendly page + retry) ----------

    private static readonly HashSet<string> OfflineStatuses = new(StringComparer.Ordinal)
    {
        "CannotConnect", "HostNameNotResolved", "Disconnected", "ConnectionAborted", "ConnectionReset",
        "Timeout", "ServerUnreachable"
    };

    /// <summary>A CoreWebView2WebErrorStatus name that means the network (not the page) failed.</summary>
    public static bool IsOfflineError(string? webErrorStatus) => webErrorStatus != null && OfflineStatuses.Contains(webErrorStatus);

    // ---------- right-click menu of the page (not on a video card): no developer / print / share entries ----------

    private static readonly HashSet<string> DroppedMenuItems = new(StringComparer.OrdinalIgnoreCase)
    {
        "saveAs", "print", "createQrCode", "inspectElement", "share", "webCapture", "saveImageAs", "saveLinkAs",
        "saveMediaAs", "saveFrameAs", "sendTabToSelf", "openLinkInNewWindow", "copyLinkToHighlight", "loop",
        "showAllControls", "pictureInPicture", "castMedia", "readAloud", "translate", "visualSearch", "spellCheck", "other"
    };

    /// <summary>True for the default context-menu entries the app keeps (copy, paste, back, reload ...).</summary>
    public static bool KeepMenuItem(string? name) => !string.IsNullOrEmpty(name) && !DroppedMenuItems.Contains(name);

    // ---------- keyboard and mouse: one list, shown in the settings window ----------

    public static readonly (string keys, string what)[] Shortcuts =
    {
        ("空格 / K", "播放 / 暂停（观看页）"),
        ("J / L", "快退 / 快进 10 秒"),
        ("F", "视频全屏 / 退出"),
        ("M", "静音 / 取消静音"),
        ("Esc", "退出全屏"),
        ("F11", "窗口全屏"),
        ("Alt + ← / →、鼠标侧键", "后退 / 前进"),
        ("Ctrl + L", "打开剪贴板里的 YouTube 链接"),
        ("F5", "刷新首页（出新视频）"),
        ("Ctrl + ,", "设置"),
        ("Ctrl + 滚轮 / Ctrl + 加减号", "缩放页面"),
        ("右键视频卡片", "快捷菜单（稍后观看、本地隐藏、屏蔽频道）"),
    };
}

/// <summary>
/// The page's process died or hung: recover by reloading, but never loop. At most <see cref="Max"/> recoveries within
/// <see cref="Window"/>; after that the app shows a notice with a button instead.
/// </summary>
public sealed class CrashGuard
{
    public const int Max = 3;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(2);
    private readonly Queue<DateTime> recent = new();

    /// <summary>Record a failure at <paramref name="now"/>; true when the app should recover by itself.</summary>
    public bool ShouldRecover(DateTime now)
    {
        while (recent.Count > 0 && now - recent.Peek() > Window) recent.Dequeue();
        recent.Enqueue(now);
        return recent.Count <= Max;
    }

    /// <summary>"Try again" pressed by the user: start counting afresh.</summary>
    public void Reset() => recent.Clear();
}

/// <summary>A second start of the exe hands its YouTube link (if any) to the running window over a named pipe.</summary>
public static class InstanceMessage
{
    public const string Show = "show";
    private const string OpenPrefix = "open\t";

    public static string Encode(string? url) => string.IsNullOrEmpty(url) ? Show : OpenPrefix + url.Replace('\n', ' ').Replace('\r', ' ');

    /// <summary>The address to open (null = just bring the window to the front). Only YouTube addresses pass.</summary>
    public static string? Decode(string? line)
    {
        if (line == null || !line.StartsWith(OpenPrefix, StringComparison.Ordinal) || line.Length > 4096) return null;
        var url = line[OpenPrefix.Length..].Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != "https") return null;
        return YouTubeUrls.IsYouTubeHost(u.Host) ? url : null;
    }

    /// <summary>The page address for a start argument (a YouTube link), or null.</summary>
    public static string? FromArgument(string arg)
    {
        if (!arg.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return null;
        return YouTubeUrls.ToMobile(arg) ?? (Uri.TryCreate(arg, UriKind.Absolute, out var u) && u.Scheme == "https" && YouTubeUrls.IsYouTubeHost(u.Host) ? arg : null);
    }
}

/// <summary>An integer rectangle in physical screen pixels (Win32 RECT).</summary>
public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;

    public PixelRect Intersect(PixelRect o)
    {
        int l = Math.Max(Left, o.Left), t = Math.Max(Top, o.Top), r = Math.Min(Right, o.Right), b = Math.Min(Bottom, o.Bottom);
        return r > l && b > t ? new PixelRect(l, t, r, b) : default;
    }

    public long Area => (long)Math.Max(0, Width) * Math.Max(0, Height);
}

/// <summary>
/// Keep a restored window on a monitor that exists now (multi-monitor setups change: a screen unplugged, another
/// resolution, an L-shaped desktop whose bounding box has dead corners).
/// </summary>
public static class MonitorFit
{
    /// <summary>Visible part of the title bar needed to call the position fine: 160 × 24 px on one monitor.</summary>
    public const int GripWidth = 160, GripHeight = 24;

    /// <summary>
    /// The corrected window rectangle, or null when it can stay as it is. Fine = the top 24 px of the window (the
    /// title bar) show at least 160 px on one monitor's work area, and the window is not larger than that monitor.
    /// Otherwise: the monitor with the biggest overlap (the nearest one when none overlaps), the size clamped to
    /// its work area and the window moved fully inside it.
    /// </summary>
    public static PixelRect? Fit(PixelRect window, IReadOnlyList<PixelRect> workAreas)
    {
        if (workAreas.Count == 0 || window.Width <= 0 || window.Height <= 0) return null;
        var grip = new PixelRect(window.Left, window.Top, window.Right, window.Top + Math.Min(GripHeight, window.Height));
        foreach (var wa in workAreas)
        {
            var g = grip.Intersect(wa);
            if (g.Width >= Math.Min(GripWidth, window.Width) && g.Height > 0 && window.Top >= wa.Top
                && window.Width <= wa.Width && window.Height <= wa.Height)
                return null;
        }
        // the monitor to land on
        PixelRect best = workAreas[0];
        long bestArea = -1;
        foreach (var wa in workAreas)
        {
            var a = window.Intersect(wa).Area;
            if (a > bestArea) { bestArea = a; best = wa; }
        }
        if (bestArea <= 0)
        {
            double cx = (window.Left + window.Right) / 2.0, cy = (window.Top + window.Bottom) / 2.0, bestD = double.MaxValue;
            foreach (var wa in workAreas)
            {
                double dx = Math.Max(0, Math.Max(wa.Left - cx, cx - wa.Right)), dy = Math.Max(0, Math.Max(wa.Top - cy, cy - wa.Bottom));
                var d = dx * dx + dy * dy;
                if (d < bestD) { bestD = d; best = wa; }
            }
        }
        int w = Math.Min(window.Width, best.Width), h = Math.Min(window.Height, best.Height);
        int x = Math.Clamp(window.Left, best.Left, best.Right - w), y = Math.Clamp(window.Top, best.Top, best.Bottom - h);
        return new PixelRect(x, y, x + w, y + h);
    }
}
