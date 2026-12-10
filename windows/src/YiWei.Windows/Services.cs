using System.Net;
using System.Net.Http;
using YiWei.Core;

namespace YiWei.Windows;

internal static class Net
{
    public static readonly HttpClient Http = Create();

    private static HttpClient Create()
    {
        var h = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, ConnectTimeout = TimeSpan.FromSeconds(10) })
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("YiWei-Windows/" + App.Version);
        return h;
    }
}

/// <summary>SponsorBlock lookups, as Android WebAppInterface.fetchSegments: hash prefix, 50 answers kept for 6 hours, one retry.</summary>
internal sealed class SponsorService
{
    private readonly Dictionary<string, (DateTime at, string json)> cache = new();
    private readonly LinkedList<string> order = new();

    /// <summary>Segments JSON for the page ("[]" when none or on failure). retryLater is true when the network failed.</summary>
    public async Task<(string json, bool failed)> Fetch(string videoId, List<string> cats)
    {
        if (cats.Count == 0) return ("[]", false);
        var key = videoId + "|" + string.Join(",", cats);
        lock (cache)
            if (cache.TryGetValue(key, out var hit) && DateTime.UtcNow - hit.at < TimeSpan.FromHours(6)) return (hit.json, false);
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            using var res = await Net.Http.GetAsync(SponsorBlockApi.Url(videoId, cats), cts.Token);
            string json;
            if (res.StatusCode == HttpStatusCode.NotFound) json = "[]";
            else if (res.IsSuccessStatusCode) json = SponsorBlockApi.Segments(await res.Content.ReadAsStringAsync(cts.Token), videoId, cats);
            else return ("[]", true);
            lock (cache)
            {
                cache[key] = (DateTime.UtcNow, json);
                order.Remove(key);
                order.AddLast(key);
                while (order.Count > 50) { cache.Remove(order.First!.Value); order.RemoveFirst(); }
            }
            return (json, false);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            return ("[]", true);
        }
    }
}

/// <summary>Remote hide rules from this repository (rules/rules.json + .sha256), at most once a day, as Android RemoteRules.</summary>
internal static class RulesService
{
    public static string Status { get; private set; } = "未读取";

    /// <summary>The cached, already verified rules (or "{}").</summary>
    public static string Cached()
    {
        try
        {
            if (!File.Exists(Paths.RulesCache)) { Status = "还没有下载过，使用内置规则"; return "{}"; }
            var t = File.ReadAllText(Paths.RulesCache);
            using var d = System.Text.Json.JsonDocument.Parse(t);
            Status = "已用 v" + d.RootElement.GetProperty("version").GetInt32() + "（" + File.GetLastWriteTime(Paths.RulesCache).ToString("M月d日 HH:mm") + " 下载）";
            return t;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Status = "无法读取本地规则，使用内置规则";
            return "{}";
        }
    }

    /// <summary>Fresh rules when the repository has a newer verified version than the cache; null otherwise.</summary>
    public static async Task<string?> Refresh(bool force)
    {
        try
        {
            if (!force && File.Exists(Paths.RulesCache) && DateTime.Now - File.GetLastWriteTime(Paths.RulesCache) < TimeSpan.FromHours(24)) return null;
            var raw = await Net.Http.GetByteArrayAsync(RemoteRulesCheck.RulesUrl);
            var sha = await Net.Http.GetStringAsync(RemoteRulesCheck.ShaUrl);
            var ok = RemoteRulesCheck.Verify(raw, sha, out var version);
            if (ok == null) { Status = "下载的规则校验失败，继续用原来的"; Diag.Log("rules", "verify failed"); return null; }
            int old = 0;
            try
            {
                if (File.Exists(Paths.RulesCache))
                {
                    using var d = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Paths.RulesCache));
                    old = d.RootElement.GetProperty("version").GetInt32();
                }
            }
            catch (Exception) { old = 0; }
            Directory.CreateDirectory(Paths.Root);
            File.WriteAllText(Paths.RulesCache, ok);   // also refreshes the "checked today" time
            Status = "已用 v" + version + "（" + DateTime.Now.ToString("M月d日 HH:mm") + " 下载）";
            Diag.Log("rules", "v" + version + (version > old ? " (new)" : " (same)"));
            return version > old ? ok : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            Status = "无法读取远程规则（" + e.GetType().Name + "），继续用原来的";
            Diag.Log("rules", e.Message);
            return null;
        }
    }
}
