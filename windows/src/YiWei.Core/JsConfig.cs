using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace YiWei.Core;

/// <summary>
/// The config object the shared page script (src/js → app/src/main/assets/ytlite.js) reads through
/// <c>YTL.getConfig()</c>. Same keys and meaning as Android's Prefs.jsConfig + WebAppInterface.getConfig,
/// so the one script behaves the same on both. A unit test keeps this key list equal to the script's own
/// cfg defaults in src/js/00-head-config.js.
/// </summary>
public static class JsConfig
{
    public const string AppName = "一维视频";

    /// <param name="s">settings</param>
    /// <param name="updateReady">a newer Windows release is waiting (red dot on the gear)</param>
    /// <param name="lowMotion">Windows "animation effects" are off</param>
    public static JsonObject Settings(Settings s, bool updateReady, bool lowMotion)
    {
        double rate = 1;
        double.TryParse(s.Rate, NumberStyles.Float, CultureInfo.InvariantCulture, out rate);
        if (rate <= 0) rate = 1;
        return new JsonObject
        {
            ["sponsorBlock"] = s.SponsorBlock,
            ["hideWatched"] = s.HideWatched,
            ["perfCss"] = s.PerfCss,
            ["nextSource"] = s.NextSource,
            ["resumeLocal"] = s.ResumeLocal,
            ["quality"] = s.Quality,
            ["rememberRate"] = s.RememberRate,
            ["rate"] = rate,
            ["captions"] = s.Captions,
            ["noEndWall"] = s.NoEndWall,
            ["subSize"] = s.SubSize,
            ["subBg"] = s.SubBg,
            ["seenMin"] = s.SeenMin,
            ["blockChannels"] = Arr(Core.Settings.Lines(s.BlockChannels)),
            ["blockWords"] = Arr(Core.Settings.Lines(s.BlockWords)),
            ["minDur"] = s.MinDur,
            ["maxAgeDays"] = s.MaxAgeDays,
            ["hideLive"] = s.HideLive,
            ["hideShelves"] = s.HideShelves,
            ["subsOnlyVideos"] = s.SubsOnlyVideos,
            ["refreshCount"] = s.RefreshCount,
            ["hideSearchExtras"] = s.HideSearchExtras,
            ["amoled"] = s.Amoled,
            // liquid glass is an Android native-UI look; the page never blurs since v1.35.1, so Windows is always simple
            ["glass"] = false,
            ["compact"] = s.Compact,
            ["cardStyle"] = s.CardStyle,
            ["dimThumbs"] = s.DimThumbs,
            ["accent"] = "",
            ["longPress"] = s.LongPress,
            ["searchFocus"] = s.SearchFocus,
            ["searchChips"] = s.SearchChips,
            ["keepScroll"] = s.KeepScroll,
            ["powerSave"] = false,      // Android battery saver caps quality; no Windows counterpart
            ["updateDot"] = updateReady,
            ["lowMotion"] = lowMotion,
            ["fontLarge"] = false,      // desktop zoom is Ctrl + wheel
            ["skipWatchedNext"] = s.SkipWatchedNext,
            ["appName"] = AppName,
            ["hideWatchedRelated"] = s.HideWatchedRelated,
            ["hideSearchMix"] = s.HideSearchMix,
            ["lightRefresh"] = s.LightRefresh,
            ["listEndNext"] = s.ListEndNext,
        };
    }

    /// <summary>getConfig(): the settings plus what a freshly loaded page must know (as WebAppInterface.getConfig).</summary>
    public static string GetConfig(Settings s, bool updateReady, bool lowMotion, bool background, IReadOnlyList<string> adKeys)
    {
        var o = Settings(s, updateReady, lowMotion);
        o["bg"] = background;
        o["adKeys"] = Arr(adKeys);
        return o.ToJsonString();
    }

    /// <summary>The keys of adkeys.json (shared with Android: app/src/main/assets/adkeys.json).</summary>
    public static List<string> AdKeys(string adKeysJson)
    {
        try
        {
            var n = JsonNode.Parse(adKeysJson)?["keys"] as JsonArray;
            if (n == null) return new List<string>();
            return n.Select(x => x?.GetValue<string>() ?? "").Where(x => x.Length > 0).ToList();
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return new List<string>();
        }
    }

    /// <summary>A JS string literal (for ExecuteScript calls).</summary>
    public static string Quote(string s) => JsonSerializer.Serialize(s);

    private static JsonArray Arr(IEnumerable<string> items)
    {
        var a = new JsonArray();
        foreach (var i in items) a.Add(i);
        return a;
    }
}
