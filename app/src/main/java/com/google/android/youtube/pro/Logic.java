package com.google.android.youtube.pro;

/** Small pure functions shared by several classes; no Android classes so JVM tests can cover them (417). */
public final class Logic {
    private Logic() {}

    /**
     * Semantic-ish comparison: numeric dotted core, then a pre-release suffix
     * ("1.1.0-dev.12") sorts before the plain release ("1.1.0"). Leading v ignored.
     */
    public static int compareVersions(String a, String b) {
        a = a == null ? "" : a.trim();
        b = b == null ? "" : b.trim();
        if (a.startsWith("v") || a.startsWith("V")) a = a.substring(1);
        if (b.startsWith("v") || b.startsWith("V")) b = b.substring(1);
        String[] pa = splitPre(a), pb = splitPre(b);
        String[] na = pa[0].split("\\."), nb = pb[0].split("\\.");
        for (int i = 0; i < Math.max(na.length, nb.length); i++) {
            long x = i < na.length ? num(na[i]) : 0, y = i < nb.length ? num(nb[i]) : 0;
            if (x != y) return x < y ? -1 : 1;
        }
        boolean preA = !pa[1].isEmpty(), preB = !pb[1].isEmpty();
        if (preA != preB) return preA ? -1 : 1;
        return 0;
    }

    private static String[] splitPre(String v) {
        int i = v.indexOf('-');
        int j = v.indexOf('+');
        if (j >= 0 && (i < 0 || j < i)) i = j;
        return i < 0 ? new String[]{v, ""} : new String[]{v.substring(0, i), v.substring(i + 1)};
    }

    private static long num(String s) {
        StringBuilder d = new StringBuilder();
        for (char ch : s.toCharArray()) {
            if (ch >= '0' && ch <= '9') d.append(ch);
            else break;
        }
        try { return d.length() == 0 ? 0 : Long.parseLong(d.toString()); } catch (Exception e) { return 0; }
    }

    /**
     * Release notes are markdown; keep them readable as plain text. GitHub's generated English
     * "What's Changed / Full Changelog" tail is cut off (397).
     */
    public static String cleanNotes(String md) {
        if (md == null) return "";
        String s = md.replace("\r", "");
        java.util.regex.Matcher m = java.util.regex.Pattern
                .compile("(?m)^\\s*(?:#{1,6}\\s*What's Changed|\\*\\*Full Changelog\\*\\*|Full Changelog:|#{1,6}\\s*New Contributors)").matcher(s);
        if (m.find()) s = s.substring(0, m.start());
        // v1.35: CI appends the APK's SHA-256 to the release page; the update sheet keeps to the notes
        s = s.replaceAll("(?m)^\\s*(?:[-*]\\s*)?`?SHA-256\\b.*$", "");
        s = s.replaceAll("(?m)^#{1,6}\\s*", "")
                .replaceAll("\\*\\*(.+?)\\*\\*", "$1")
                .replaceAll("(?m)^\\s*[-*]\\s+", "• ")
                .replaceAll("\\[([^\\]]+)\\]\\((https?://[^)]+)\\)", "$1")
                .replaceAll("\n{3,}", "\n\n")
                .trim();
        if (s.length() > 2500) s = s.substring(0, 2500) + "…";
        return s;
    }

    /** Only YouTube pages get pull-to-refresh (349): never the Google sign-in pages. */
    public static boolean isYouTubeHost(String url) {
        if (url == null) return false;
        java.util.regex.Matcher m = java.util.regex.Pattern.compile("^https?://([^/?#:]+)").matcher(url);
        if (!m.find()) return false;
        String h = m.group(1).toLowerCase(java.util.Locale.ROOT);
        return h.equals("youtube.com") || h.endsWith(".youtube.com");
    }

    /** SponsorBlock privacy lookup (410): first 4 hex digits of sha256(videoId). */
    public static String sbPrefix(String videoId) {
        try {
            byte[] d = java.security.MessageDigest.getInstance("SHA-256").digest(videoId.getBytes("UTF-8"));
            return String.format(java.util.Locale.ROOT, "%02x%02x", d[0] & 0xff, d[1] & 0xff);
        } catch (Exception e) {
            return "";
        }
    }

    /**
     * Bridge methods that act on the app (409) are refused while the main frame is a known
     * non-YouTube page (Google sign-in and friends). Unknown / empty means "not known", which is
     * allowed, so a YouTube page is never refused because a navigation was not reported yet.
     */
    public static boolean bridgeAllowed(String host) {
        if (host == null || host.isEmpty()) return true;
        String h = host.toLowerCase(java.util.Locale.ROOT);
        return h.equals("youtube.com") || h.endsWith(".youtube.com");
    }

    /** Host of a URL, lower case, "" when there is none. */
    public static String hostOf(String url) {
        if (url == null) return "";
        java.util.regex.Matcher m = java.util.regex.Pattern.compile("^[a-zA-Z][a-zA-Z0-9+.-]*://([^/?#:]+)").matcher(url);
        return m.find() ? m.group(1).toLowerCase(java.util.Locale.ROOT) : "";
    }

    /** Microphone for voice search (411): only YouTube pages, by host, not by substring. */
    public static boolean micOriginOk(String origin) {
        String h = hostOf(origin);
        return h.equals("youtube.com") || h.endsWith(".youtube.com");
    }

    /** Release-note lines that were markdown headings (399), so they can be shown in bold. */
    public static java.util.List<String> noteHeadings(String md) {
        java.util.List<String> out = new java.util.ArrayList<>();
        if (md == null) return out;
        java.util.regex.Matcher m = java.util.regex.Pattern.compile("(?m)^#{1,6}\\s*(.+?)\\s*$").matcher(md.replace("\r", ""));
        while (m.find()) {
            String h = m.group(1).replaceAll("\\*\\*(.+?)\\*\\*", "$1").trim();
            if (!h.isEmpty() && !h.startsWith("What's Changed") && !h.startsWith("New Contributors")) out.add(h);
        }
        return out;
    }

    /**
     * Paths YouTube's own pages and player need (278): a remote block path may never be one of them,
     * a prefix of one, or under one.
     */
    static final String[] PROTECTED_PATHS = {"/youtubei/v1/player", "/youtubei/v1/next", "/youtubei/v1/browse",
            "/youtubei/v1/search", "/youtubei/v1/guide", "/youtubei/v1/reel", "/youtubei/v1/account", "/youtubei/v1/get_watch",
            "/youtubei/v1/updated_metadata", "/youtubei/v1/live_chat", "/youtubei/v1/notification", "/youtubei/v1/att",
            "/youtubei/v1/feedback", "/youtubei/v1/like", "/youtubei/v1/subscription", "/youtubei/v1/playlist",
            "/youtubei/v1/get_transcript", "/youtubei/v1/music", "/watch", "/results", "/feed", "/playlist", "/shorts",
            "/live", "/s/", "/sw.js", "/manifest", "/api/stats/watchtime", "/api/stats/playback", "/api/timedtext",
            "/signin", "/logout", "/embed", "/iframe_api", "/channel", "/c/", "/user/", "/@", "/videoplayback", "/generate_204"};

    /** A block path from rules.json is acceptable (278): narrow, plain, never touching playback / login / lists. */
    public static boolean validBlockPath(String p) {
        if (p == null || p.length() < 6 || p.length() > 80) return false;
        if (!p.matches("/[A-Za-z0-9_./-]+") || p.contains("//") || p.contains("..")) return false;
        for (String k : PROTECTED_PATHS) {
            if (k.startsWith(p) || p.startsWith(k)) return false;
        }
        return true;
    }

    /** Refresh-rate samples while scrolling (391): mostly below the panel's best = held back. */
    public static boolean refreshLimited(int samples, int low, float maxHz) {
        return maxHz > 90f && samples >= 10 && low * 10 >= samples * 8;
    }

    // ---- links (437) ----
    private static final java.util.regex.Pattern YT_LINK =
            java.util.regex.Pattern.compile("https?://(?:[\\w-]+\\.)?(?:youtube\\.com|youtu\\.be)/\\S+");

    /** First YouTube link in shared text, or null. */
    public static String findYouTubeLink(String text) {
        if (text == null) return null;
        java.util.regex.Matcher m = YT_LINK.matcher(text);
        return m.find() ? m.group() : null;
    }

    /** Query parameters that only track who shared a link (68): si, feature, pp, utm_*, fbclid, gclid. */
    public static boolean isTrackingParam(String k) {
        if (k == null) return false;
        String lk = k.toLowerCase(java.util.Locale.ROOT);
        return lk.equals("si") || lk.equals("feature") || lk.equals("pp") || lk.startsWith("utm_")
                || lk.equals("fbclid") || lk.equals("gclid");
    }

    /** Settings search (442): every word of the query is in the title, the explanation or the place (case-insensitive). */
    public static boolean searchMatches(String query, String... texts) {
        String q = query == null ? "" : query.trim().toLowerCase(java.util.Locale.ROOT);
        if (q.isEmpty()) return false;
        StringBuilder all = new StringBuilder();
        for (String t : texts) if (t != null) all.append(t.toLowerCase(java.util.Locale.ROOT)).append(' ');
        for (String w : q.split("\\s+")) if (!w.isEmpty() && all.indexOf(w) < 0) return false;
        return true;
    }

    /** The stored accent means "brand colour" (v1.23): nothing stored, or the old brand blue of 1.8–1.22. */
    public static boolean isDefaultAccent(String stored) {
        return stored == null || stored.trim().isEmpty() || "#2F6BFF".equalsIgnoreCase(stored.trim());
    }

    /** A dragged sheet closes when pulled past 35 % of its height or flung down faster than 1000 dp/s (v1.25). */
    public static boolean sheetShouldDismiss(float dragPx, float heightPx, float velocityPxS, float density) {
        if (heightPx <= 0) return false;
        return dragPx > heightPx * 0.35f || (velocityPxS > 1000f * density && dragPx > 0);
    }

    /** Sheet width for a window this wide (385, also after turning the phone): 560 dp past 600 dp, else full width (-1). */
    public static int sheetWidthPx(int windowPx, float density) {
        if (density <= 0) return -1;
        return windowPx / density > 600f ? Math.round(560 * density) : -1;
    }

    /** Wake lock renewal (v1.28): renew well before the timeout, so hours of one stream never outlast it. */
    public static long wakeRenewMs(long timeoutMs) {
        return Math.max(60_000L, timeoutMs / 8);
    }

    /** A sign-out the user asked for (v1.29): YouTube's /logout or Google's Logout page, never a login lost by itself. */
    public static boolean isSignOutUrl(String url) {
        if (url == null) return false;
        String host = hostOf(url);
        String u = url.toLowerCase(java.util.Locale.ROOT);
        if (host.endsWith("youtube.com")) return u.matches("https?://[^/]+/logout(?:[/?#].*)?");
        return host.startsWith("accounts.google.") && u.contains("/logout");
    }

    /**
     * Main-frame load errors that mean "the network let us down" and get the retry screen (v1.31):
     * host lookup -2, unknown -1 (connection reset / network switched), connect -6, io -7,
     * timeout -8, TLS handshake -11 (captive portal, wrong device clock),
     * redirect loop -9 and too many requests -15 (v1.33).
     */
    public static boolean isNetworkLoadError(int code) {
        return code == -1 || code == -2 || code == -6 || code == -7 || code == -8 || code == -9 || code == -11 || code == -15;
    }

    /** Main-frame server errors that get the retry screen too (v1.32): 429 and 500/502/503/504 from YouTube itself. */
    public static boolean isServerLoadError(int status) {
        return status == 429 || status == 500 || status == 502 || status == 503 || status == 504;
    }

    /**
     * Under-damped spring (v1.34 glass motion), normalised so it has settled (≤ 0.2 %) at t = 1:
     * x(t) = 1 − e^(−ζωt)(cos ωd·t + ζω/ωd · sin ωd·t), ω = ln 500 / ζ. Damping is clamped to 0.2–0.95.
     * The page script samples the same curve for its CSS linear() easing.
     */
    public static float spring(float damping, float t) {
        if (t <= 0f) return 0f;
        if (t >= 1f) return 1f;
        double z = Math.max(0.2, Math.min(0.95, damping));
        double w = Math.log(500) / z, wd = w * Math.sqrt(1 - z * z);
        double e = Math.exp(-z * w * t);
        return (float) (1 - e * (Math.cos(wd * t) + (z * w / wd) * Math.sin(wd * t)));
    }

    /**
     * Ad-free player params (v1.37), the same value the page script puts into player requests
     * (src/js/07-ad-removal.js NOAD_PARAMS; a contract test keeps them equal). Remote rules can
     * replace it ("" = off).
     */
    public static final String NOAD_PARAMS = "eAFgAQ";

    /** Remote rules key for {@link #NOAD_PARAMS} from v1.38 on ("playerParams" stays "" for 1.37.0). */
    public static final String NOAD_RULE_KEY = "noAdParams";

    /**
     * YouTube answers the ad-free params with playerConfig.audioConfig.muteOnStart: true (it is the
     * context of its muted feed previews). The watch page fetched with pp= has that key renamed too
     * (v1.38), next to the ad keys; a page fetched without pp= keeps its keys as they are.
     */
    public static final String MUTE_START_KEY = "muteOnStart";

    /** Keys the native watch-page fetch renames: the ad keys, plus muteOnStart when it asked with pp=. */
    public static String[] watchRenameKeys(String[] adKeys, boolean askedNoAd) {
        if (!askedNoAd) return adKeys;
        for (String k : adKeys) if (MUTE_START_KEY.equals(k)) return adKeys;
        String[] r = java.util.Arrays.copyOf(adKeys, adKeys.length + 1);
        r[adKeys.length] = MUTE_START_KEY;
        return r;
    }

    /** A remote playerParams value is acceptable: short, URL- and JSON-safe ("" allowed = off). */
    public static boolean validPlayerParams(String p) {
        return p != null && p.matches("[A-Za-z0-9_-]{0,40}");
    }

    /**
     * The URL the native watch-page fetch asks for (v1.37): a youtube.com /watch link with its
     * pp= set to the ad-free player params, so the player response inside the page comes without
     * ad slots. Anything else, or params "" / invalid, comes back unchanged.
     */
    public static String watchFetchUrl(String url, String params) {
        if (url == null || params == null || params.isEmpty() || !validPlayerParams(params)) return url;
        int q = url.indexOf('?');
        String head = q < 0 ? url : url.substring(0, q);
        if (!head.matches("https://(m\\.|www\\.)?youtube\\.com/watch")) return url;
        String query = q < 0 ? "" : url.substring(q + 1);
        String frag = "";
        int h = query.indexOf('#');
        if (h >= 0) { frag = query.substring(h); query = query.substring(0, h); }
        StringBuilder b = new StringBuilder();
        for (String part : query.split("&")) {
            if (part.isEmpty() || part.startsWith("pp=") || part.equals("pp")) continue;
            if (b.length() > 0) b.append('&');
            b.append(part);
        }
        if (b.length() > 0) b.append('&');
        b.append("pp=").append(params);
        return head + "?" + b + frag;
    }
}
