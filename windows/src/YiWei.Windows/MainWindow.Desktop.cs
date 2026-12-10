using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using YiWei.Core;

namespace YiWei.Windows;

/// <summary>
/// win-v1.0.2: the desktop side of the window — recovery when Edge's page process dies or hangs, the offline page,
/// Ctrl + L, the right-click menu of the page, staying on a monitor that exists.
/// </summary>
internal sealed partial class MainWindow
{
    private bool darkTitle = true;
    private long lastPosMs;
    private ContextMenu? openMenu;
    private readonly CrashGuard crashGuard = new();
    private string? pendingToast;
    private bool offline;
    private string? offlineUrl;
    private readonly DispatcherTimer offlineRetry = new() { Interval = TimeSpan.FromSeconds(20) };

    private void InitDesktop()
    {
        offlineRetry.Tick += (_, _) => RetryOffline(false);
        NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailability;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
    }

    private void CloseDesktop()
    {
        offlineRetry.Stop();
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailability;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
    }

    // ===================== a monitor was unplugged / the resolution changed =====================

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (WindowState != WindowState.Normal || isFull) return;
        if (Native.KeepOnScreen(new WindowInteropHelper(this).Handle)) Diag.Log("window", "display changed, window moved back on screen");
    });

    // ===================== Edge's processes died or hung =====================

    /// <summary>
    /// Page process gone or not answering: reload on the same video (and second) with a note in the page — at most
    /// 3 times in 2 minutes, then a page with a button. Browser process gone: the app starts itself again once.
    /// GPU / helper processes: Edge restarts them by itself, only logged.
    /// </summary>
    private void OnProcessFailed(CoreWebView2ProcessFailedKind kind, string why)
    {
        Diag.Log("renderer", why);
        switch (kind)
        {
            case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                if (smoke != null) { smoke.Done(6, "browser process exited: " + why); return; }
                if (!App.StartedByRestart || (DateTime.Now - Boot.StartedAt) > TimeSpan.FromMinutes(2))
                {
                    App.Restart(ResumeUrl());
                    return;
                }
                ShowNotice("浏览器组件意外退出", "WebView2 的浏览器进程连续退出。可以点「重新打开」再试；仍不行时重启电脑，或重新安装微软官方的 WebView2 运行时。",
                    new[] { NoticeButton("重新打开", true, () => App.Restart(ResumeUrl())) });
                return;
            case CoreWebView2ProcessFailedKind.RenderProcessExited:
            case CoreWebView2ProcessFailedKind.RenderProcessUnresponsive:
                var hung = kind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive;
                if (crashGuard.ShouldRecover(DateTime.Now))
                {
                    pendingToast = hung ? "页面没有响应，已自动重新加载" : "页面意外退出，已自动恢复";
                    Recover();
                    return;
                }
                ShowNotice(hung ? "页面多次没有响应" : "页面多次意外退出",
                    "2 分钟内已自动恢复 " + CrashGuard.Max + " 次。可以点「重新加载」再试；如果一直这样，请在设置 →「关于与诊断」打开诊断日志看看原因。",
                    new[] { NoticeButton("重新加载", true, () => { crashGuard.Reset(); HideNotice(); Recover(); }) });
                return;
            default:
                return;   // GPU process, frame in another process, utilities: Edge handles them
        }
    }

    /// <summary>Where to go back to after a crash: the current video at the current second, else the current page.</summary>
    private string ResumeUrl() => YouTubeUrls.ResumeUrl(currentVideo, lastPosMs, Core?.Source);

    private void Recover()
    {
        var url = ResumeUrl();
        try { Core?.Navigate(url); }
        catch (Exception e) when (e is COMException or InvalidOperationException)
        {
            Diag.Log("renderer", "recover: " + e.Message);
            App.Restart(url);
        }
    }

    // ===================== offline: a friendly page that retries =====================

    /// <summary>Main-frame navigation finished: the offline page comes and goes here.</summary>
    private void NavigationResult(bool ok, string status)
    {
        if (ok)
        {
            if (offline) { offline = false; offlineRetry.Stop(); HideNotice(); crashGuard.Reset(); }
            if (pendingToast != null)
            {
                var t = pendingToast;
                pendingToast = null;
                Js("YTL.toast(" + JsConfig.Quote(t) + ")");
            }
            return;
        }
        if (!Desktop.IsOfflineError(status) || smoke != null) return;
        offlineUrl = Core?.Source is { } src && Uri.TryCreate(src, UriKind.Absolute, out var u) && YouTubeUrls.IsYouTubeHost(u.Host) ? src : YouTubeUrls.Home;
        if (!offline) Diag.Log("net", "offline page (" + status + ")");
        offline = true;
        ShowNotice("连不上 YouTube",
            "请检查网络连接或代理设置（" + StatusText(status) + "）。网络恢复后会自动重新打开，也可以现在点「重试」。",
            new[] { NoticeButton("重试", true, () => RetryOffline(true)) });
        offlineRetry.Start();
    }

    private static string StatusText(string status) => status switch
    {
        "HostNameNotResolved" => "找不到服务器地址",
        "Timeout" => "连接超时",
        "Disconnected" => "网络已断开",
        "ConnectionReset" or "ConnectionAborted" => "连接被中断",
        _ => "无法连接"
    };

    private void OnNetworkAvailability(object? sender, NetworkAvailabilityEventArgs e)
    {
        if (e.IsAvailable) Dispatcher.BeginInvoke(() => RetryOffline(false));
    }

    private void RetryOffline(bool user)
    {
        if (!offline || Core == null) return;
        if (!user && !NetworkInterface.GetIsNetworkAvailable()) return;
        try { Core.Navigate(offlineUrl ?? YouTubeUrls.Home); }
        catch (Exception e) when (e is COMException or InvalidOperationException) { Diag.Log("net", "retry: " + e.Message); }
    }

    private static Button NoticeButton(string text, bool primary, Action click)
    {
        var b = Ui.Button(text, primary);
        b.Click += (_, _) => click();
        return b;
    }

    // ===================== Ctrl + L, links from a second start =====================

    /// <summary>Open the YouTube link on the clipboard (Ctrl + L); a note in the page when there is none.</summary>
    private void PasteLink()
    {
        string? text = null;
        try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); }
        catch (Exception e) when (e is COMException or ExternalException) { Diag.Log("clipboard", e.Message); }
        var link = Desktop.FindYouTubeLink(text);
        if (link == null) { Js("YTL.toast('剪贴板里没有 YouTube 链接')"); return; }
        OpenLink(link);
    }

    /// <summary>A YouTube address from Ctrl + L or from a second start of the exe.</summary>
    public void OpenLink(string link)
    {
        if (Core == null) return;
        if (offline) offlineUrl = link;
        try { Core.Navigate(link); }
        catch (Exception e) when (e is COMException or InvalidOperationException or ArgumentException) { Diag.Log("open", e.Message); }
    }

    // ===================== the page's own right-click menu (not on a video card) =====================

    /// <summary>Copy / paste / back / reload stay; developer tools, print, save-as, share, QR code go.</summary>
    private void OnContextMenu(object? sender, CoreWebView2ContextMenuRequestedEventArgs e)
    {
        try
        {
            var items = e.MenuItems;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var it = items[i];
                if (it.Kind == CoreWebView2ContextMenuItemKind.Separator) continue;
                if (!Desktop.KeepMenuItem(it.Name) && !(smoke != null && it.Name == "inspectElement")) items.RemoveAt(i);
            }
            // no separator at the ends or twice in a row
            for (int i = items.Count - 1; i >= 0; i--)
            {
                bool sep = items[i].Kind == CoreWebView2ContextMenuItemKind.Separator;
                if (sep && (i == 0 || i == items.Count - 1 || items[i - 1].Kind == CoreWebView2ContextMenuItemKind.Separator)) items.RemoveAt(i);
            }
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException) { Diag.Log("menu", ex.Message); }
    }

    // ===================== CI tour (smoke only) =====================

    public void CloseOpenMenu() { if (openMenu != null) openMenu.IsOpen = false; }

    public bool PageFullscreen => pageFullscreen;

    public bool CloseSettings()
    {
        if (settingsWindow == null) return false;
        settingsWindow.Close();
        return true;
    }

    public async Task Go(string url, int waitMs)
    {
        Core?.Navigate(url);
        await Task.Delay(waitMs);
    }

    public void SetZoom(double z) => web.ZoomFactor = z;

    public void FocusPage()
    {
        Activate();
        web.Focus();
    }

    /// <summary>Real (trusted) input through the DevTools protocol, as a user's key / mouse would arrive.</summary>
    public async Task SendKey(string key, string code, int vk, int modifiers = 0, bool text = true)
    {
        if (Core == null) return;
        string Ev(string type) => System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["type"] = type, ["key"] = key, ["code"] = code, ["windowsVirtualKeyCode"] = vk, ["nativeVirtualKeyCode"] = vk,
            ["modifiers"] = modifiers, ["text"] = type == "keyDown" && text ? key : ""
        });
        await Core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", Ev(text ? "keyDown" : "rawKeyDown"));
        await Core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", Ev("keyUp"));
    }

    public async Task Mouse(string button, int x, int y)
    {
        if (Core == null) return;
        string Ev(string type) => System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["type"] = type, ["x"] = x, ["y"] = y, ["button"] = button, ["clickCount"] = 1
        });
        await Core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", Ev("mouseMoved").Replace("\"button\":\"" + button + "\"", "\"button\":\"none\""));
        await Core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", Ev("mousePressed"));
        await Core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", Ev("mouseReleased"));
    }
}
