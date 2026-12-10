using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;

namespace YiWei.Core.Tests;

/// <summary>The Windows app and the Android app share one page script; these keep the Windows side from drifting.</summary>
public class ContractTests
{
    private static HashSet<string> ScriptCfgKeys()
    {
        var src = Repo.Read("src", "js", "00-head-config.js");
        var start = src.IndexOf("var cfg = {", StringComparison.Ordinal);
        var end = src.IndexOf("};", start, StringComparison.Ordinal);
        Assert.True(start > 0 && end > start, "cfg block not found");
        var block = src[start..end];
        // drop comments, then take every "key:" at the start of an entry
        block = Regex.Replace(block, @"//[^\n]*", "");
        return Regex.Matches(block, @"(?:^|[{,\s])([A-Za-z][A-Za-z0-9]*)\s*:").Select(m => m.Groups[1].Value).ToHashSet();
    }

    [Fact]
    public void Config_keys_are_exactly_the_scripts_cfg_keys()
    {
        var cfg = ScriptCfgKeys();
        var win = JsConfig.Settings(new Settings(), false, false).Select(p => p.Key).ToHashSet();
        Assert.Empty(win.Except(cfg));    // nothing the script does not know
        Assert.Empty(cfg.Except(win));    // nothing the script expects left out
    }

    [Fact]
    public void Config_keys_match_android_jsConfig()
    {
        var java = Repo.Java("Prefs.java");
        var body = java[java.IndexOf("public static String jsConfig", StringComparison.Ordinal)..];
        body = body[..body.IndexOf("return o.toString()", StringComparison.Ordinal)];
        var android = Regex.Matches(body, @"o\.put\(""([A-Za-z]+)""").Select(m => m.Groups[1].Value).ToHashSet();
        var win = JsConfig.Settings(new Settings(), false, false).Select(p => p.Key).ToHashSet();
        Assert.Equal(android.OrderBy(x => x), win.OrderBy(x => x));
    }

    [Fact]
    public void Get_config_adds_bg_and_ad_keys_like_WebAppInterface()
    {
        var keys = JsConfig.AdKeys(Repo.Read("app", "src", "main", "assets", "adkeys.json"));
        Assert.Contains("adPlacements", keys);
        var o = JsonNode.Parse(JsConfig.GetConfig(new Settings(), true, false, true, keys))!.AsObject();
        Assert.True(o["bg"]!.GetValue<bool>());
        Assert.True(o["updateDot"]!.GetValue<bool>());
        Assert.Equal(keys.Count, o["adKeys"]!.AsArray().Count);
        Assert.Equal("一维视频", o["appName"]!.GetValue<string>());
        Assert.False(o["glass"]!.GetValue<bool>());   // the page never blurs (v1.35.1)
    }

    /// <summary>Every Windows setting that also exists on Android has the Android default (PrefsModel.defBool/defInt + Prefs string defaults).</summary>
    [Fact]
    public void Defaults_match_android()
    {
        var prefs = Repo.Java("Prefs.java");
        var model = Repo.Java("PrefsModel.java");
        var consts = Regex.Matches(prefs, @"public static final String ([A-Z_]+) = ""([A-Za-z]+)""").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        var boolKeysBlock = model[model.IndexOf("BOOL_KEYS = {", StringComparison.Ordinal)..];
        boolKeysBlock = boolKeysBlock[..boolKeysBlock.IndexOf("};", StringComparison.Ordinal)];
        var boolKeys = Regex.Matches(boolKeysBlock, @"Prefs\.([A-Z_]+)").Select(m => consts[m.Groups[1].Value]).ToHashSet();
        var defBool = model[model.IndexOf("public static boolean defBool", StringComparison.Ordinal)..];
        defBool = defBool[..defBool.IndexOf("return false;", StringComparison.Ordinal)];
        var falseKeys = Regex.Matches(defBool, @"case Prefs\.([A-Z_]+):").Select(m => consts[m.Groups[1].Value]).ToHashSet();

        var win = JsonNode.Parse(new Settings().ToJson())!.AsObject();
        int checkedBools = 0;
        foreach (var (k, v) in win)
        {
            if (v is JsonValue jv && jv.TryGetValue<bool>(out var b) && boolKeys.Contains(k))
            {
                Assert.True(b == !falseKeys.Contains(k), "default of " + k + " differs from Android");
                checkedBools++;
            }
        }
        Assert.True(checkedBools >= 25, "too few shared switches found: " + checkedBools);
        Assert.Equal(80, win["seenMin"]!.GetValue<int>());
        Assert.Equal(0, win["minDur"]!.GetValue<int>());
        Assert.Equal("auto", win["quality"]!.GetValue<string>());
        Assert.Equal("rec", win["nextSource"]!.GetValue<string>());
        Assert.Equal("yt", win["captions"]!.GetValue<string>());
        Assert.Equal("home", win["startPage"]!.GetValue<string>());
        // SponsorBlock categories: same list, same order, sponsor only by default
        var cats = Regex.Match(model, @"SB_CATS = \{([^}]*)\}").Groups[1].Value;
        Assert.Equal(Regex.Matches(cats, "\"([a-z_]+)\"").Select(m => m.Groups[1].Value), Settings.SponsorCategories);
        Assert.Contains(@"getString(SPONSOR_CATS, ""sponsor"")", prefs);
        Assert.Equal(new[] { "sponsor" }, new Settings().SponsorCategoryList());
    }

    [Fact]
    public void Net_block_lists_equal_android_AdBlocker()
    {
        var java = Repo.Java(Path.Combine("webview", "AdBlocker.java"));
        string[] Arr(string name)
        {
            var b = java[java.IndexOf(name + " = {", StringComparison.Ordinal)..];
            b = b[..b.IndexOf("};", StringComparison.Ordinal)];
            return Regex.Matches(b, "\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToArray();
        }
        Assert.Equal(Arr("BLOCKED_HOST_SUFFIXES"), NetBlock.BlockedHostSuffixes);
        Assert.Equal(Arr("BLOCKED_YT_PATHS"), NetBlock.BlockedYtPaths);
        Assert.Contains("google.com/ads", java);
        Assert.Contains("play.google.com/log", java);
    }

    /// <summary>Each bridge method the shared script calls is either forwarded by bridge.js or deliberately absent on Windows.</summary>
    [Fact]
    public void Bridge_covers_every_call_of_the_script()
    {
        var script = string.Join("\n", Directory.GetFiles(Path.Combine(Repo.Root, "src", "js"), "*.js").Select(File.ReadAllText));
        var called = Regex.Matches(script, @"call\('([A-Za-z]+)'").Select(m => m.Groups[1].Value)
            .Concat(Regex.Matches(script, @"\bB\.([A-Za-z]+)\(").Select(m => m.Groups[1].Value)).ToHashSet();
        var bridge = Repo.Read("windows", "src", "YiWei.Windows", "web", "bridge.js");
        var listed = Regex.Match(bridge, @"var calls = \[([^\]]*)\]").Groups[1].Value;
        var forwarded = Regex.Matches(listed, "'([A-Za-z]+)'").Select(m => m.Groups[1].Value).ToHashSet();
        var direct = new HashSet<string> { "getConfig", "getRemoteRules", "isOnline", "isMetered", "toast", "toastFail" };
        // phone-only: the moon-button sheet, rotation, pull-to-refresh at top, soft keyboard
        var notOnWindows = new HashSet<string> { "openTools", "setPortrait", "setAtTop", "showKeyboard" };
        // B.databases / B.deleteDatabase in the script are indexedDB (a local alias), not the bridge
        called.ExceptWith(new[] { "databases", "deleteDatabase" });
        var missing = called.Where(c => !forwarded.Contains(c) && !direct.Contains(c) && !notOnWindows.Contains(c)).ToList();
        Assert.Empty(missing);
        foreach (var d in direct) Assert.Contains(d + ": function", bridge);
        // the app handles every forwarded call (MainWindow.Handle)
        var main = Repo.Read("windows", "src", "YiWei.Windows", "MainWindow.cs");
        foreach (var f in forwarded) Assert.Contains("case \"" + f + "\"", main);
    }

    [Fact]
    public void Remote_rules_of_this_repository_verify()
    {
        var raw = File.ReadAllBytes(Path.Combine(Repo.Root, "rules", "rules.json"));
        var sha = Repo.Read("rules", "rules.json.sha256");
        Assert.NotNull(RemoteRulesCheck.Verify(raw, sha, out var v));
        Assert.True(v >= 1);
        var tampered = raw.Concat(new byte[] { (byte)' ' }).ToArray();
        Assert.Null(RemoteRulesCheck.Verify(tampered, sha, out _));
    }
}
