using System.Text.Json;
using System.Text.RegularExpressions;

namespace YiWei.Core;

/// <summary>
/// Windows releases live in the same GitHub repository as the Android app, under their own tag prefix
/// <c>win-vX.Y.Z</c>, are never marked "latest" (the Android updater reads releases/latest) and carry
/// exactly two assets: <c>YiWei-Windows-X.Y.Z.exe</c> and <c>YiWei-Windows-X.Y.Z.exe.sha256</c>.
/// The Windows updater only ever looks at win-v* tags; Android tags (vX.Y.Z) are ignored here.
/// </summary>
public static partial class Releases
{
    public const string Repo = "yywgov/youtube";
    public const string ListApi = "https://api.github.com/repos/" + Repo + "/releases?per_page=40";
    public const string ReleasesPage = "https://github.com/" + Repo + "/releases";
    public const string TagPrefix = "win-v";

    [GeneratedRegex(@"^win-v(\d+\.\d+\.\d+)$")]
    private static partial Regex WinTag();

    [GeneratedRegex(@"^[0-9a-fA-F]{64}$")]
    private static partial Regex Hex64();

    /// <summary>Version of a Windows tag ("win-v1.2.3" → "1.2.3"), or null for anything else (Android tags included).</summary>
    public static string? WinVersion(string? tag)
    {
        var m = WinTag().Match(tag ?? "");
        return m.Success ? m.Groups[1].Value : null;
    }

    public static string ExeName(string version) => "YiWei-Windows-" + version + ".exe";

    /// <summary>Numeric dotted compare; a "-suffix" sorts before the plain version (same rule as Android's Logic.compareVersions).</summary>
    public static int CompareVersions(string? a, string? b)
    {
        static (long[] nums, bool pre) Split(string? v)
        {
            v = (v ?? "").Trim();
            if (v.StartsWith("win-v", StringComparison.OrdinalIgnoreCase)) v = v[5..];
            else if (v.StartsWith('v') || v.StartsWith('V')) v = v[1..];
            int cut = v.IndexOfAny(new[] { '-', '+' });
            bool pre = cut >= 0 && v[cut] == '-';
            if (cut >= 0) v = v[..cut];
            var nums = v.Split('.').Select(p =>
            {
                var d = new string(p.TakeWhile(char.IsAsciiDigit).ToArray());
                return long.TryParse(d, out var n) ? n : 0;
            }).ToArray();
            return (nums, pre);
        }
        var (na, pa) = Split(a);
        var (nb, pb) = Split(b);
        for (int i = 0; i < Math.Max(na.Length, nb.Length); i++)
        {
            long x = i < na.Length ? na[i] : 0, y = i < nb.Length ? nb[i] : 0;
            if (x != y) return x < y ? -1 : 1;
        }
        if (pa != pb) return pa ? -1 : 1;
        return 0;
    }

    public sealed record WinRelease(string Tag, string Version, string Notes, string Page,
        string ExeUrl, string ExeName, long ExeSize, string? DigestSha256, string? ShaUrl);

    /// <summary>
    /// The newest published Windows release in a GitHub "list releases" answer: tag win-vX.Y.Z, not a draft,
    /// not a pre-release, with its exe asset. Null when there is none.
    /// </summary>
    public static WinRelease? PickNewest(string listJson)
    {
        using var doc = JsonDocument.Parse(listJson);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new FormatException("not a release list");
        WinRelease? best = null;
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            if (Bool(r, "draft") || Bool(r, "prerelease")) continue;
            var tag = Str(r, "tag_name");
            var ver = WinVersion(tag);
            if (ver == null) continue;
            if (best != null && CompareVersions(ver, best.Version) <= 0) continue;
            var want = ExeName(ver);
            string? exeUrl = null, shaUrl = null, digest = null;
            long size = 0;
            if (r.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in assets.EnumerateArray())
                {
                    var n = Str(a, "name");
                    if (n == want)
                    {
                        exeUrl = Str(a, "browser_download_url");
                        size = a.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var l) ? l : 0;
                        var dg = Str(a, "digest");
                        if (dg.StartsWith("sha256:") && Hex64().IsMatch(dg[7..])) digest = dg[7..].ToLowerInvariant();
                    }
                    else if (n == want + ".sha256") shaUrl = Str(a, "browser_download_url");
                }
            }
            if (string.IsNullOrEmpty(exeUrl)) continue;
            best = new WinRelease(tag, ver, Str(r, "body"), Str(r, "html_url"), exeUrl, want, size, digest, shaUrl);
        }
        return best;
    }

    /// <summary>First 64-hex word of a .sha256 file ("hash" or "hash  name"), lower case; null if none.</summary>
    public static string? ParseShaFile(string? text)
    {
        foreach (var w in (text ?? "").Split(new[] { ' ', '\t', '\r', '\n', '*' }, StringSplitOptions.RemoveEmptyEntries))
            if (Hex64().IsMatch(w)) return w.ToLowerInvariant();
        return null;
    }

    /// <summary>Release notes for the update dialog: the checksum line CI appends is left out.</summary>
    public static string CleanNotes(string? body)
    {
        var lines = (body ?? "").Replace("\r", "").Split('\n')
            .Where(l => !l.TrimStart().StartsWith("SHA-256", StringComparison.OrdinalIgnoreCase));
        var s = string.Join("\n", lines).Trim();
        return s.Length > 2000 ? s[..2000] + "…" : s;
    }

    /// <summary>
    /// Name of the partial download of one exe (win-v1.0.2): tied to the expected SHA-256, so a part of another
    /// build is never resumed into this one.
    /// </summary>
    public static string PartFileName(string exeName, string sha256) => exeName + "." + sha256[..Math.Min(16, sha256.Length)] + ".part";

    /// <summary>
    /// How to continue a download that already has <paramref name="have"/> bytes, given the answer to a request with
    /// "Range: bytes=have-": Append (206 starting exactly there), Restart (200: the server sent the whole file), or
    /// Discard (416: the part is not a prefix of this file; delete it and start over).
    /// </summary>
    public static ResumeAction ResumeFrom(long have, int status, long? rangeStart)
    {
        if (status == 416) return ResumeAction.Discard;
        if (have > 0 && status == 206 && rangeStart == have) return ResumeAction.Append;
        return ResumeAction.Restart;
    }

    public enum ResumeAction { Append, Restart, Discard }

    /// <summary>A Windows exe starts with "MZ"; anything else (an HTML error page) is never installed.</summary>
    public static bool LooksLikeExe(ReadOnlySpan<byte> head) => head.Length >= 2 && head[0] == (byte)'M' && head[1] == (byte)'Z';

    public static string Sha256Hex(Stream s)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(s)).ToLowerInvariant();
    }

    private static bool Bool(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}
