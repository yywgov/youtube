using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using YiWei.Core;

namespace YiWei.Windows;

/// <summary>
/// Windows updater. Reads the repository's release list and only looks at win-vX.Y.Z tags (Android's vX.Y.Z
/// releases are never considered, and Windows releases are never marked "latest", which is what the Android
/// updater reads). The download is checked against the GitHub asset digest and the .sha256 asset; no checksum,
/// no install. Install = rename the running exe to .old, put the new one in its place, start it, quit.
/// </summary>
internal static class Updater
{
    public static async Task<Releases.WinRelease?> FetchNewest()
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, Releases.ListApi);
        req.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var res = await Net.Http.SendAsync(req);
        if (res.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            throw new InvalidOperationException("GitHub 接口访问太频繁，请稍后再试");
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException("GitHub 返回 HTTP " + (int)res.StatusCode);
        return Releases.PickNewest(await res.Content.ReadAsStringAsync());
    }

    /// <summary>Daily silent check on start: only remembers a newer tag (red dot on the gear + settings card).</summary>
    public static async Task AutoCheck(Settings s, Action<string> onNewer)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (s.LastUpdateCheck > 0 && now - s.LastUpdateCheck < 24 * 3600_000L && now >= s.LastUpdateCheck) return;
        s.LastUpdateCheck = now;
        try
        {
            var r = await FetchNewest();
            s.UpdateLastResult = DateTime.Now.ToString("M月d日 HH:mm") + " " + (r == null ? "还没有 Windows 版发布" : Releases.CompareVersions(r.Version, App.Version) > 0 ? "有新版本 " + r.Version : "已是最新");
            if (r != null && Releases.CompareVersions(r.Version, App.Version) > 0) { s.UpdateReady = r.Tag; onNewer(r.Tag); }
            else s.UpdateReady = "";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException or FormatException)
        {
            s.UpdateLastResult = DateTime.Now.ToString("M月d日 HH:mm") + " 检查失败：" + Short(e);
            Diag.Log("update", e.Message);
        }
    }

    /// <summary>Settings → 检查更新.</summary>
    public static async Task CheckNow(Window owner, Settings s, Action saved)
    {
        Releases.WinRelease? r;
        try
        {
            r = await FetchNewest();
            s.LastUpdateCheck = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException or FormatException)
        {
            s.UpdateLastResult = DateTime.Now.ToString("M月d日 HH:mm") + " 检查失败：" + Short(e);
            saved();
            MessageBox.Show(owner, "无法读取更新信息：" + Short(e), "检查更新", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        bool newer = r != null && Releases.CompareVersions(r.Version, App.Version) > 0;
        s.UpdateLastResult = DateTime.Now.ToString("M月d日 HH:mm") + " " + (r == null ? "还没有 Windows 版发布" : newer ? "有新版本 " + r.Version : "已是最新");
        s.UpdateReady = newer ? r!.Tag : "";
        saved();
        if (!newer)
        {
            MessageBox.Show(owner, r == null ? "还没有找到 Windows 版的发布。" : "已是最新版本（" + App.Version + "）。", "检查更新", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        new UpdateWindow(r!) { Owner = owner }.ShowDialog();
    }

    private static string Short(Exception e) => e is TaskCanceledException ? "连接超时" : e.Message;

    /// <summary>
    /// Delete what an earlier update left behind: the renamed old exe and finished downloads. A partial download
    /// (.part, named after the expected SHA-256) is kept for 7 days so 「下载并安装」 continues where it stopped.
    /// </summary>
    public static void Cleanup()
    {
        try { var old = Paths.Exe + ".old"; if (File.Exists(old)) File.Delete(old); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        try
        {
            if (!Directory.Exists(Paths.Updates)) return;
            foreach (var f in Directory.GetFiles(Paths.Updates))
            {
                bool keep = f.EndsWith(".part", StringComparison.OrdinalIgnoreCase) && DateTime.Now - File.GetLastWriteTime(f) < TimeSpan.FromDays(7);
                if (!keep) File.Delete(f);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public const int Attempts = 3;

    /// <summary>
    /// Download (resuming a partial file, up to 3 attempts), verify, swap. Returns an error text, or null when the new
    /// version is starting. Nothing is replaced unless size, "MZ" header and SHA-256 all match.
    /// </summary>
    public static async Task<string?> DownloadAndInstall(Releases.WinRelease r, IProgress<(long got, long total, string? note)> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Paths.Updates);
        string? expect = r.DigestSha256;
        string? fromFile = null;
        if (r.ShaUrl != null)
        {
            try { fromFile = Releases.ParseShaFile(await Net.Http.GetStringAsync(r.ShaUrl, ct)); }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { fromFile = null; }
        }
        if (expect != null && fromFile != null && expect != fromFile) return "发布页上的两个校验值不一致，已取消";
        expect ??= fromFile;
        if (expect == null) return "无法读取安装包的 SHA-256，为安全起见已取消";

        var file = Path.Combine(Paths.Updates, r.ExeName);
        var part = Path.Combine(Paths.Updates, Releases.PartFileName(r.ExeName, expect));
        string? lastError = null;
        for (int attempt = 1; attempt <= Attempts; attempt++)
        {
            try
            {
                var done = await DownloadOnce(r, part, progress, ct);
                if (done) { lastError = null; break; }
                lastError = "下载不完整";
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return "已取消（已下载的部分会保留，下次继续）"; }
            catch (Exception e) when (e is HttpRequestException or IOException or TimeoutException or OperationCanceledException)
            {
                lastError = e is OperationCanceledException or TimeoutException ? "连接超时" : e.Message;
                Diag.Log("update", "attempt " + attempt + ": " + lastError);
            }
            if (attempt < Attempts)
            {
                long have = File.Exists(part) ? new FileInfo(part).Length : 0;
                progress.Report((have, r.ExeSize, $"网络中断，{2 * attempt} 秒后第 {attempt + 1} 次尝试（已下载的 {have / 1048576.0:0.0} MB 会接着下载）"));
                try { await Task.Delay(TimeSpan.FromSeconds(2 * attempt), ct); }
                catch (OperationCanceledException) { return "已取消（已下载的部分会保留，下次继续）"; }
            }
        }
        if (lastError != null) return "下载失败：" + lastError + "。已下载的部分会保留，再点一次会接着下载";

        try
        {
            if (r.ExeSize > 0 && new FileInfo(part).Length != r.ExeSize) { File.Delete(part); return "下载的文件大小不对，已删除，请重试"; }
            string actual;
            var head = new byte[2];
            await using (var fs = File.OpenRead(part))
            {
                int n = await fs.ReadAsync(head, ct);
                if (!Releases.LooksLikeExe(head.AsSpan(0, n))) actual = "";
                else { fs.Position = 0; actual = Releases.Sha256Hex(fs); }
            }
            if (actual != expect)
            {
                File.Delete(part);
                Diag.Log("update", "verify failed, got " + (actual.Length == 0 ? "not an exe" : actual));
                return "校验失败（SHA-256 不一致），没有替换程序，已删除下载的文件";
            }
            File.Move(part, file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "无法读取下载的文件：" + e.Message; }

        var exe = Paths.Exe;
        var old = exe + ".old";
        try
        {
            if (File.Exists(old)) File.Delete(old);
            File.Move(exe, old);          // a running exe can be renamed, not overwritten
            try { File.Copy(file, exe); }
            catch { File.Move(old, exe); throw; }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Diag.Log("update", "swap failed: " + e.Message);
            return "无法替换程序文件（" + e.Message + "）。新版本已下载到：" + file;
        }
        Diag.Log("update", "installed " + r.Version + ", restarting");
        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, Arguments = "--updated" });
        return null;
    }

    /// <summary>One request, continuing <paramref name="part"/> when the server allows it. True when the file is complete.</summary>
    private static async Task<bool> DownloadOnce(Releases.WinRelease r, string part, IProgress<(long got, long total, string? note)> progress, CancellationToken ct)
    {
        long have = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (r.ExeSize > 0 && have > r.ExeSize) { File.Delete(part); have = 0; }
        if (r.ExeSize > 0 && have == r.ExeSize) return true;
        using var req = new HttpRequestMessage(HttpMethod.Get, r.ExeUrl);
        if (have > 0) req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(have, null);
        using var res = await Net.Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        var action = Releases.ResumeFrom(have, (int)res.StatusCode, res.Content.Headers.ContentRange?.From);
        if (action == Releases.ResumeAction.Discard) { File.Delete(part); throw new IOException("服务器不接受续传，已从头开始"); }
        if (!res.IsSuccessStatusCode) throw new HttpRequestException("HTTP " + (int)res.StatusCode);
        bool append = action == Releases.ResumeAction.Append;
        if (!append) have = 0;
        long total = r.ExeSize > 0 ? r.ExeSize : (res.Content.Headers.ContentLength ?? 0) + have;
        await using var src = await res.Content.ReadAsStreamAsync(ct);
        await using var dst = new FileStream(part, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true);
        var buf = new byte[1 << 16];
        long got = have, reported = 0;
        progress.Report((got, total, have > 0 ? $"接着上次的 {have / 1048576.0:0.0} MB 继续下载" : null));
        while (true)
        {
            // a connection that stops sending for 30 s counts as broken (the next attempt resumes)
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
            stall.CancelAfter(TimeSpan.FromSeconds(30));
            int n = await src.ReadAsync(buf, stall.Token);
            if (n == 0) break;
            await dst.WriteAsync(buf.AsMemory(0, n), ct);
            got += n;
            if (got - reported >= 256 * 1024) { reported = got; progress.Report((got, total, null)); }
        }
        progress.Report((got, total, null));
        return r.ExeSize <= 0 || got == r.ExeSize;
    }
}

/// <summary>The update dialog: version, notes, size, then download progress in the same window.</summary>
internal sealed class UpdateWindow : Window
{
    private readonly Releases.WinRelease r;
    private readonly CancellationTokenSource cts = new();

    public UpdateWindow(Releases.WinRelease r)
    {
        this.r = r;
        Title = "发现新版本 " + r.Version;
        Width = 520;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Ui.Dark(this);
        var box = new StackPanel { Margin = new Thickness(24) };
        box.Children.Add(Ui.Text("一维视频 Windows 版 " + r.Version, 18, true));
        box.Children.Add(Ui.Sub("当前 " + App.Version + "，安装包 " + (r.ExeSize > 0 ? (r.ExeSize / 1048576.0).ToString("0.0") + " MB" : "大小无法读取") + "，下载后校验 SHA-256 再安装"));
        var notes = Releases.CleanNotes(r.Notes);
        box.Children.Add(new TextBox
        {
            Text = notes.Length > 0 ? notes : "（这次发布没有写更新说明）",
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 260, Margin = new Thickness(0, 16, 0, 16),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Ui.Surface, Foreground = Ui.Fg, BorderBrush = Ui.LineBrush,
            Padding = new Thickness(10)
        });
        var bar = new ProgressBar { Height = 6, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 8), Foreground = Ui.Accent };
        var label = Ui.Sub("");
        label.Visibility = Visibility.Collapsed;
        box.Children.Add(bar);
        box.Children.Add(label);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var later = Ui.Button("以后再说", false);
        var page = Ui.Button("发布页", false);
        var go = Ui.Button("下载并安装", true);
        buttons.Children.Add(page);
        buttons.Children.Add(later);
        buttons.Children.Add(go);
        box.Children.Add(buttons);
        Content = box;
        later.Click += (_, _) => { cts.Cancel(); Close(); };
        AutomationProperties.SetName(bar, "下载进度");
        AutomationProperties.SetLiveSetting(label, AutomationLiveSetting.Polite);
        page.Click += (_, _) => App.OpenExternal(string.IsNullOrEmpty(r.Page) ? Releases.ReleasesPage : r.Page);
        go.Click += async (_, _) =>
        {
            go.IsEnabled = false;
            bar.Visibility = Visibility.Visible;
            label.Visibility = Visibility.Visible;
            label.Text = "正在下载…";
            var p = new Progress<(long got, long total, string? note)>(t =>
            {
                var text = t.total > 0 ? $"已下载 {t.got / 1048576.0:0.0} / {t.total / 1048576.0:0.0} MB（{100.0 * t.got / t.total:0}%）" : $"已下载 {t.got / 1048576.0:0.0} MB";
                if (t.total > 0) { bar.IsIndeterminate = false; bar.Maximum = t.total; bar.Value = Math.Min(t.got, t.total); }
                else bar.IsIndeterminate = true;
                label.Text = t.note == null ? text : text + "\n" + t.note;
            });
            var err = await Updater.DownloadAndInstall(r, p, cts.Token);
            if (err == null) { label.Text = "校验通过，正在重启…"; Application.Current.Shutdown(); return; }
            label.Text = err;
            go.Content = "重试";
            go.IsEnabled = true;
        };
        Closed += (_, _) => cts.Cancel();
    }
}
