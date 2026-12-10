using System.Text.Json;
using System.Text.Json.Serialization;

namespace YiWei.Core;

/// <summary>
/// Windows settings. Every key that also exists on Android keeps the Android name, type and default
/// (app/src/main/java/.../Prefs.java + PrefsModel.java), so the page script gets the same config either way.
/// Windows-only keys are marked. Stored as settings.json under %LocalAppData%\YiWei.
/// </summary>
public sealed class Settings
{
    // ---- 播放 ----
    [JsonPropertyName("quality")] public string Quality { get; set; } = "auto";          // auto | wifiMax | 1080 | 720 | 480
    [JsonPropertyName("rememberRate")] public bool RememberRate { get; set; }
    [JsonPropertyName("rate")] public string Rate { get; set; } = "1";
    [JsonPropertyName("captions")] public string Captions { get; set; } = "yt";          // yt | off | zh | zhHans | zhHant | en
    [JsonPropertyName("subSize")] public string SubSize { get; set; } = "default";       // default | s | l | xl
    [JsonPropertyName("subBg")] public string SubBg { get; set; } = "default";
    [JsonPropertyName("sponsorBlock")] public bool SponsorBlock { get; set; } = true;
    [JsonPropertyName("sponsorCats")] public string SponsorCats { get; set; } = "sponsor";
    [JsonPropertyName("noEndWall")] public bool NoEndWall { get; set; } = true;
    [JsonPropertyName("resumeLocal")] public bool ResumeLocal { get; set; } = true;      // no row (as on Android since v1.10)

    // ---- 后台播放 ----
    [JsonPropertyName("nextSource")] public string NextSource { get; set; } = "rec";     // rec | channel | playlist
    [JsonPropertyName("skipWatchedNext")] public bool SkipWatchedNext { get; set; }
    [JsonPropertyName("listEndNext")] public bool ListEndNext { get; set; }
    /// <summary>Windows only: keep the PC from sleeping while a video plays (the screen may still turn off).</summary>
    [JsonPropertyName("winKeepAwake")] public bool KeepAwake { get; set; } = true;

    // ---- 首页与内容 ----
    [JsonPropertyName("startPage")] public string StartPage { get; set; } = "home";      // home | subs
    [JsonPropertyName("hideWatched")] public bool HideWatched { get; set; } = true;
    [JsonPropertyName("seenMin")] public int SeenMin { get; set; } = 80;
    [JsonPropertyName("hideWatchedRelated")] public bool HideWatchedRelated { get; set; }
    [JsonPropertyName("lightRefresh")] public bool LightRefresh { get; set; }
    [JsonPropertyName("refreshCount")] public bool RefreshCount { get; set; } = true;
    [JsonPropertyName("blockChannels")] public string BlockChannels { get; set; } = "";  // one per line
    [JsonPropertyName("blockWords")] public string BlockWords { get; set; } = "";        // one per line
    [JsonPropertyName("minDur")] public int MinDur { get; set; }
    [JsonPropertyName("maxAgeDays")] public int MaxAgeDays { get; set; }
    [JsonPropertyName("hideLive")] public bool HideLive { get; set; }
    [JsonPropertyName("hideShelves")] public bool HideShelves { get; set; }
    [JsonPropertyName("subsOnlyVideos")] public bool SubsOnlyVideos { get; set; }
    [JsonPropertyName("hideSearchExtras")] public bool HideSearchExtras { get; set; } = true;
    [JsonPropertyName("hideSearchMix")] public bool HideSearchMix { get; set; }

    // ---- 外观与交互 ----
    [JsonPropertyName("amoled")] public bool Amoled { get; set; } = true;
    [JsonPropertyName("compact")] public bool Compact { get; set; }
    [JsonPropertyName("cardStyle")] public bool CardStyle { get; set; }
    [JsonPropertyName("dimThumbs")] public bool DimThumbs { get; set; }
    [JsonPropertyName("perfCss")] public bool PerfCss { get; set; } = true;
    [JsonPropertyName("longPress")] public bool LongPress { get; set; } = true;          // touch screens only
    [JsonPropertyName("keepScroll")] public bool KeepScroll { get; set; } = true;
    [JsonPropertyName("searchFocus")] public bool SearchFocus { get; set; } = true;
    [JsonPropertyName("searchChips")] public bool SearchChips { get; set; } = true;

    // ---- 数据与更新 ----
    [JsonPropertyName("remoteRules")] public bool RemoteRules { get; set; } = true;

    // ---- state (not shown as settings) ----
    [JsonPropertyName("winWindow")] public WindowPlacement? Window { get; set; }
    [JsonPropertyName("lastUpdateCheck")] public long LastUpdateCheck { get; set; }
    [JsonPropertyName("updateReady")] public string UpdateReady { get; set; } = "";
    [JsonPropertyName("updateLastResult")] public string UpdateLastResult { get; set; } = "";

    public static readonly string[] SponsorCategories = { "sponsor", "selfpromo", "interaction", "intro", "outro", "preview", "music_offtopic", "filler" };
    public static readonly string[] SponsorLabels = { "赞助", "自我推广", "求订阅/互动", "片头", "片尾", "预告/回顾", "非音乐部分", "离题闲聊" };

    /// <summary>Chosen SponsorBlock categories, known ones only, in the canonical order.</summary>
    public List<string> SponsorCategoryList()
    {
        var chosen = (SponsorCats ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return SponsorCategories.Where(c => chosen.Contains(c)).ToList();
    }

    /// <summary>Lines of a multi-line setting: trimmed, no empties, no duplicates, at most 500.</summary>
    public static List<string> Lines(string? s) =>
        (s ?? "").Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().Take(500).ToList();

    /// <summary>Puts the values back into their allowed sets (a hand-edited or old file never breaks the page).</summary>
    public void Normalize()
    {
        Quality = OneOf(Quality, "auto", "auto", "wifiMax", "1080", "720", "480");
        Captions = OneOf(Captions, "yt", "yt", "off", "zh", "zhHans", "zhHant", "en");
        SubSize = OneOf(SubSize, "default", "default", "s", "l", "xl");
        SubBg = OneOf(SubBg, "default", "default", "half", "none");
        NextSource = OneOf(NextSource, "rec", "rec", "channel", "playlist");
        StartPage = OneOf(StartPage, "home", "home", "subs");
        if (SeenMin is not (50 or 80 or 95)) SeenMin = 80;
        if (MinDur is not (0 or 1 or 3 or 5 or 10)) MinDur = 0;
        if (MaxAgeDays is not (0 or 7 or 30 or 180 or 365)) MaxAgeDays = 0;
        if (!double.TryParse(Rate, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) || r < 0.25 || r > 2) Rate = "1";
        SponsorCats = string.Join(",", SponsorCategoryList());
        BlockChannels ??= "";
        BlockWords ??= "";
        UpdateReady ??= "";
        UpdateLastResult ??= "";
    }

    private static string OneOf(string? v, string def, params string[] allowed) => v != null && allowed.Contains(v) ? v : def;

    // ---------- storage ----------

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Parse(string json)
    {
        Settings? s = null;
        try { s = JsonSerializer.Deserialize<Settings>(json, Json); } catch (JsonException) { }
        s ??= new Settings();
        s.Normalize();
        return s;
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static Settings Load(string path)
    {
        try { return File.Exists(path) ? Parse(File.ReadAllText(path)) : new Settings(); }
        catch (IOException) { return new Settings(); }
        catch (UnauthorizedAccessException) { return new Settings(); }
    }

    /// <summary>Write via a temp file so a crash mid-write never leaves half a file.</summary>
    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, ToJson());
        File.Move(tmp, path, true);
    }

    public Settings Clone() => Parse(ToJson());
}
