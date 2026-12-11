package com.google.android.youtube.pro;

import android.app.Activity;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageInfo;
import android.content.pm.PackageManager;
import android.net.Uri;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.provider.Settings;
import android.util.TypedValue;
import android.view.View;
import android.widget.LinearLayout;
import android.widget.ProgressBar;
import android.widget.TextView;
import android.widget.Toast;

import androidx.core.content.FileProvider;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.lang.ref.WeakReference;
import java.net.HttpURLConnection;
import java.net.URL;
import java.util.Locale;
import java.util.concurrent.atomic.AtomicBoolean;

/**
 * In-app updates from GitHub Releases.
 * Compares the release tag (v1.2.3) with the installed versionName (CI sets it from
 * the tag; main builds are "x.y.z-dev.N", which count as older than x.y.z), downloads
 * the .apk asset into the app cache with progress, then hands it to the system
 * installer through a FileProvider. The "install unknown apps" permission (Android 8+)
 * is requested on the way and the install resumes when the user comes back.
 */
public final class Updater {
    private static final String API = "https://api.github.com/repos/yywgov/youtube/releases/latest";
    private static final String API_TAG = "https://api.github.com/repos/yywgov/youtube/releases/tags/";
    public static final String RELEASES = "https://github.com/yywgov/youtube/releases";
    private static final String LATEST_PAGE = "https://github.com/yywgov/youtube/releases/latest";
    private static final String UPDATE_CHANNEL = "updates";
    private static final int UPDATE_NOTIF_ID = 2;
    private static final String APK_MIME = "application/vnd.android.package-archive";
    private static final long AUTO_INTERVAL = 24L * 3600L * 1000L;

    private static final java.util.concurrent.ExecutorService IO = Bg.NET;   // shared pool (262)
    private static final Handler MAIN = new Handler(Looper.getMainLooper());
    private static final AtomicBoolean busy = new AtomicBoolean(false);
    /**
     * One download at a time (v1.28): a background download that is still running and a second
     * "立即更新" (from a new check) used to write the same .part file together and fail the checksum.
     */
    private static final AtomicBoolean downloading = new AtomicBoolean(false);

    private Updater() {}

    static final class Release {
        String tag = "", version = "", name = "", notes = "", page = RELEASES, apkUrl = null, apkName = null;
        String sha256 = null, shaUrl = null, altApkUrl = null;
        long apkSize = 0;
    }

    // ===================== entry points =====================

    /** Tag of a newer release found by the daily check, or null (137). */
    public static String readyTag(Activity a) {
        String t = Prefs.str(a, Prefs.UPDATE_READY, "");
        if (t.isEmpty()) return null;
        if (compareVersions(t, installedVersion(a)) <= 0) { Prefs.put(a, Prefs.UPDATE_READY, ""); return null; }
        return t;
    }

    /** On launch: at most once a day, silent unless there is something new. */
    public static void autoCheck(MainActivity a) {
        SharedPreferences p = Prefs.get(a);
        long now = System.currentTimeMillis();
        long last = p.getLong(Prefs.LAST_UPDATE_CHECK, 0L);
        if (last > 0 && now - last < AUTO_INTERVAL && now >= last) return;
        Prefs.put(a, Prefs.LAST_UPDATE_CHECK, now);
        check(a, false);
    }

    /** Settings → 检查更新. */
    public static void checkNow(MainActivity a) {
        Toast.makeText(a, "正在检查更新…", Toast.LENGTH_SHORT).show();
        Prefs.put(a, Prefs.LAST_UPDATE_CHECK, System.currentTimeMillis());
        check(a, true);
    }

    /** onResume: finish an install that waited for the "install unknown apps" permission. */
    public static void onResume(Activity a) {
        String path = Prefs.get(a).getString(Prefs.PENDING_APK, null);
        if (path == null) return;
        File f = new File(path);
        if (!f.exists()) {
            Prefs.get(a).edit().remove(Prefs.PENDING_APK).apply();
            return;
        }
        if (!a.getPackageManager().canRequestPackageInstalls()) return;
        Prefs.get(a).edit().remove(Prefs.PENDING_APK).apply();
        cancelProgress(a);   // the "downloaded, tap to install" notification has done its job (396)
        if (Build.VERSION.SDK_INT >= 28 && "no".equals(sameSigner(a, f))) {   // (395)
            Diag.log("update", "certificate mismatch: pending install refused");
            //noinspection ResultOfMethodCallIgnored
            f.delete();
            Toast.makeText(a, "安装包签名不一致，已删除", Toast.LENGTH_LONG).show();
            return;
        }
        launchInstaller(a, f);
    }

    /** Delete downloaded packages once they are installed (or stale). */
    public static void cleanup(Activity a) {
        if (Prefs.get(a).getString(Prefs.PENDING_APK, null) != null) return;
        IO.execute(() -> {
            File dir = downloadDir(a);
            File[] fs = dir.listFiles();
            if (fs != null) for (File f : fs) //noinspection ResultOfMethodCallIgnored
                f.delete();
        });
    }

    // ===================== check =====================

    private static void check(MainActivity a, final boolean manual) {
        if (!busy.compareAndSet(false, true)) return;
        appCtxHolder = a.getApplicationContext();
        final WeakReference<MainActivity> ref = new WeakReference<>(a);
        final String installed = installedVersion(a);
        IO.execute(() -> {
            Release r = null;
            String err = null;
            try {
                r = fetchLatest();
            } catch (Exception e) {
                err = e.getMessage() == null ? e.getClass().getSimpleName() : e.getMessage();
            }
            final Release fr = r;
            final String ferr = err;
            // last check visible in settings (398), also when the activity is gone
            String res = fr == null ? "失败：" + ferr : compareVersions(fr.version, installed) <= 0 ? "已是最新" : "有新版本 " + fr.tag;
            String stamp = new java.text.SimpleDateFormat("MM-dd HH:mm", Locale.US).format(new java.util.Date());
            Prefs.put(appCtx(ref), Prefs.UPDATE_LAST_RESULT, stamp + " " + res);
            if (fr == null) Diag.log("update", "check failed: " + ferr);
            MAIN.post(() -> {
                busy.set(false);
                MainActivity act = ref.get();
                if (!alive(act)) return;
                if (fr == null) {
                    if (manual) {
                        Ui.confirmSheet(act, "检查更新失败", ferr + "\n\n也可以到 GitHub Releases 手动下载。",
                                "打开 Releases", () -> act.openExternal(RELEASES), "关闭", null);
                    }
                    return;
                }
                if (compareVersions(fr.version, installed) <= 0) {
                    Prefs.put(act, Prefs.UPDATE_READY, "");
                    if (manual) Toast.makeText(act, "已是最新版本（" + installed + "）", Toast.LENGTH_LONG).show();
                    return;
                }
                if (!fr.notes.isEmpty()) {
                    Prefs.put(act, Prefs.NOTES_FOR, fr.version);
                    Prefs.put(act, Prefs.NOTES, fr.notes.length() > 6000 ? fr.notes.substring(0, 6000) : fr.notes);
                }
                if (!manual) {
                    // no popup (137): a dot on the settings gear and a banner at the top of settings
                    Prefs.put(act, Prefs.UPDATE_READY, fr.tag);
                    MainActivity.js("ytl.cfg({updateDot:true})");
                    return;
                }
                showUpdateDialog(act, fr, installed, manual);
            });
        });
    }

    private static android.content.Context appCtxHolder;

    private static android.content.Context appCtx(WeakReference<MainActivity> ref) {
        MainActivity a = ref.get();
        if (a != null) appCtxHolder = a.getApplicationContext();
        return appCtxHolder;
    }

    /** The activity can still show a dialog (255). */
    private static boolean alive(Activity a) {
        return a != null && !a.isFinishing() && !a.isDestroyed();
    }

    private static Release fetchLatest() throws Exception {
        try {
            return fetchApi(API);
        } catch (Exception e) {
            // API rate limit / blocked (86): read the version from the releases/latest redirect instead
            Release r = fromLatestRedirect();
            if (r != null) return r;
            throw e;
        }
    }

    private static Release fromLatestRedirect() {
        HttpURLConnection c = null;
        try {
            c = (HttpURLConnection) new URL(LATEST_PAGE).openConnection();
            c.setInstanceFollowRedirects(false);
            c.setConnectTimeout(10000);
            c.setReadTimeout(10000);
            c.setRequestProperty("User-Agent", "YiWei-updater");
            int code = c.getResponseCode();
            String loc = c.getHeaderField("Location");
            if (code < 300 || code >= 400 || loc == null) return null;
            java.util.regex.Matcher m = java.util.regex.Pattern.compile("/releases/tag/(v?[0-9][0-9A-Za-z.\\-]*)$").matcher(loc);
            if (!m.find()) return null;
            Release r = new Release();
            r.tag = m.group(1);
            r.version = r.tag.startsWith("v") ? r.tag.substring(1) : r.tag;
            r.name = r.tag;
            r.page = RELEASES + "/tag/" + r.tag;
            r.apkName = "YiWei-" + r.version + ".apk";
            r.apkUrl = RELEASES + "/download/" + r.tag + "/" + r.apkName;
            r.altApkUrl = RELEASES + "/download/" + r.tag + "/YTLite-" + r.version + ".apk";
            r.shaUrl = r.apkUrl + ".sha256";
            return r;
        } catch (Exception e) {
            return null;
        } finally {
            if (c != null) c.disconnect();
        }
    }

    private static Release fetchApi(String api) throws Exception {
        HttpURLConnection c = (HttpURLConnection) new URL(api).openConnection();
        try {
            c.setConnectTimeout(10000);
            c.setReadTimeout(15000);
            c.setRequestProperty("Accept", "application/vnd.github+json");
            c.setRequestProperty("User-Agent", "YiWei-updater");
            int code = c.getResponseCode();
            if (code == 404) throw new Exception("还没有发布任何版本");
            if (code == 403 || code == 429) throw new Exception("GitHub 接口访问太频繁，请稍后再试");
            if (code != 200) throw new Exception("GitHub 返回 HTTP " + code);
            JSONObject o = new JSONObject(readAll(c.getInputStream()));
            Release r = new Release();
            r.tag = o.optString("tag_name", "");
            r.version = r.tag.startsWith("v") || r.tag.startsWith("V") ? r.tag.substring(1) : r.tag;
            r.name = o.optString("name", r.tag);
            r.notes = o.optString("body", "").trim();
            r.page = o.optString("html_url", RELEASES);
            JSONArray assets = o.optJSONArray("assets");
            if (assets != null) {
                // any .apk asset (YiWei-x.y.z.apk now, YTLite-x.y.z.apk before 1.4.0)
                for (int i = 0; i < assets.length(); i++) {
                    JSONObject as = assets.getJSONObject(i);
                    String n = as.optString("name", "");
                    if (n.toLowerCase(Locale.ROOT).endsWith(".apk") && r.apkUrl == null) {
                        r.apkName = n;
                        r.apkUrl = as.optString("browser_download_url", null);
                        r.apkSize = as.optLong("size", 0L);
                        String dg = as.optString("digest", "");   // "sha256:<hex>" on newer GitHub releases (83)
                        if (dg.startsWith("sha256:") && dg.substring(7).matches("[0-9a-fA-F]{64}")) r.sha256 = dg.substring(7).toLowerCase(Locale.ROOT);
                    }
                }
                for (int i = 0; i < assets.length() && r.apkName != null; i++) {
                    JSONObject as = assets.getJSONObject(i);
                    if ((r.apkName + ".sha256").equals(as.optString("name", ""))) r.shaUrl = as.optString("browser_download_url", null);
                }
            }
            if (r.version.isEmpty()) throw new Exception("发布信息不完整");
            return r;
        } finally {
            c.disconnect();
        }
    }

    // ===================== dialogs =====================

    // ---- the update sheet (v1.26): one sheet, info -> downloading in place ----
    /** The open update sheet and the column inside it that each state fills. */
    static final class UpdateSheet {
        android.app.Dialog dialog;
        LinearLayout body;
        boolean live() { return dialog != null && dialog.isShowing(); }
    }

    private static int dp(android.content.Context c, float v) { return Ui.dp(c, v); }

    /** 56 dp app icon, the big line and the small line under it. */
    private static View sheetHead(MainActivity a, String big, String small) {
        LinearLayout row = new LinearLayout(a);
        row.setOrientation(LinearLayout.HORIZONTAL);
        row.setGravity(android.view.Gravity.CENTER_VERTICAL);
        row.setPadding(dp(a, 24), dp(a, 4), dp(a, 24), dp(a, 16));
        try {
            android.widget.ImageView ic = new android.widget.ImageView(a);
            ic.setImageDrawable(Ui.appIcon(a));   // bare icon B, no black plate (v1.36)
            ic.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
            LinearLayout.LayoutParams ip = new LinearLayout.LayoutParams(dp(a, 56), dp(a, 56));
            ip.rightMargin = dp(a, 16);
            row.addView(ic, ip);
        } catch (Throwable ignored) {}
        LinearLayout t = new LinearLayout(a);
        t.setOrientation(LinearLayout.VERTICAL);
        TextView b = Ui.text(a, big, Ui.TITLE_M, Ui.TEXT);
        b.setTextSize(TypedValue.COMPLEX_UNIT_SP, 20);
        Ui.tnum(b);
        Ui.heading(b);
        t.addView(b);
        if (small != null) {
            TextView s2 = Ui.text(a, small, Ui.BODY_M, Ui.TEXT_2);
            Ui.tnum(s2);
            t.addView(s2);
        }
        row.addView(t, new LinearLayout.LayoutParams(0, -2, 1f));
        return row;
    }

    /** Small surface-3 block: a caption over a value. */
    private static View infoBlock(MainActivity a, String caption, String value) {
        LinearLayout b = new LinearLayout(a);
        b.setOrientation(LinearLayout.VERTICAL);
        b.setPadding(dp(a, 12), dp(a, 8), dp(a, 12), dp(a, 8));
        b.setBackground(Glass.control(a, Ui.chipBg(a), dp(a, 12), false));   // v1.36 (U4): 12 dp like chips
        b.addView(Ui.text(a, caption, Ui.CAPTION, Ui.TEXT_2));
        TextView v = Ui.text(a, value, Ui.LABEL_M, Ui.TEXT);
        Ui.tnum(v);
        v.setMaxLines(2);
        b.addView(v);
        b.setContentDescription(caption + "：" + value);
        return b;
    }

    /** "本次更新" box: dark, 16 dp corners, at most 40 % of the screen, scrolls. */
    private static View notesBox(MainActivity a, String body, String md) {
        final int max = Math.round(a.getResources().getDisplayMetrics().heightPixels * 0.4f);
        android.widget.ScrollView sv = new android.widget.ScrollView(a) {
            @Override protected void onMeasure(int w, int h) {
                super.onMeasure(w, android.view.View.MeasureSpec.makeMeasureSpec(max, android.view.View.MeasureSpec.AT_MOST));
            }
        };
        sv.setBackground(Ui.round(Ui.bg(a), dp(a, 16)));
        sv.setClipToOutline(true);
        sv.setNestedScrollingEnabled(true);
        TextView t = Ui.text(a, styled(body, md), Ui.BODY_M, Ui.TEXT);
        t.setPadding(dp(a, 16), dp(a, 12), dp(a, 16), dp(a, 12));
        t.setTextIsSelectable(false);
        sv.addView(t);
        LinearLayout wrap = new LinearLayout(a);
        wrap.setOrientation(LinearLayout.VERTICAL);
        wrap.setPadding(dp(a, 24), dp(a, 16), dp(a, 24), 0);
        TextView cap = Ui.text(a, "本次更新", Ui.LABEL_M, Ui.TEXT_2);
        cap.setPadding(0, 0, 0, dp(a, 8));
        Ui.heading(cap);
        wrap.addView(cap);
        wrap.addView(sv, new LinearLayout.LayoutParams(-1, -2));
        return wrap;
    }

    /** Full-width filled main button with 24 dp sides. */
    private static View mainButton(MainActivity a, String label, View.OnClickListener click) {
        android.widget.Button b = Ui.filledButton(a, label);
        b.setOnClickListener(click);
        LinearLayout wrap = new LinearLayout(a);
        wrap.setPadding(dp(a, 24), dp(a, 20), dp(a, 24), 0);
        wrap.addView(b, new LinearLayout.LayoutParams(-1, dp(a, 48)));
        return wrap;
    }

    /** Text buttons under the main one: left (secondary grey, may be null) and right (bright red). */
    private static View textRow(MainActivity a, String left, View.OnClickListener leftClick, String right, View.OnClickListener rightClick) {
        LinearLayout row = new LinearLayout(a);
        row.setOrientation(LinearLayout.HORIZONTAL);
        row.setGravity(android.view.Gravity.CENTER_VERTICAL);
        row.setPadding(dp(a, 12), dp(a, 4), dp(a, 12), 0);
        if (left != null) {
            android.widget.Button l = Ui.textButton(a, left);
            l.setTextColor(Ui.TEXT_2);
            l.setOnClickListener(leftClick);
            row.addView(l);
        }
        View gap = new View(a);
        row.addView(gap, new LinearLayout.LayoutParams(0, 1, 1f));
        if (right != null) {
            android.widget.Button r = Ui.textButton(a, right);
            r.setOnClickListener(rightClick);
            row.addView(r);
        }
        return row;
    }

    private static UpdateSheet newSheet(MainActivity a) {
        UpdateSheet us = new UpdateSheet();
        us.body = new LinearLayout(a);
        us.body.setOrientation(LinearLayout.VERTICAL);
        us.dialog = Ui.sheet(a, us.body);
        return us;
    }

    private static void showUpdateDialog(MainActivity a, Release r, String installed, boolean manual) {
        final UpdateSheet us = newSheet(a);
        final LinearLayout body = us.body;
        body.addView(sheetHead(a, a.getString(R.string.app_name) + " " + r.version, "你现在用的是 " + installed));
        LinearLayout blocks = new LinearLayout(a);
        blocks.setOrientation(LinearLayout.HORIZONTAL);
        blocks.setPadding(dp(a, 20), 0, dp(a, 20), 0);
        String size = r.apkSize > 0 ? String.format(Locale.ROOT, "%.1f MB", r.apkSize / 1048576.0) : "未知";
        boolean sha = r.sha256 != null || r.shaUrl != null;
        // on mobile data say how much it costs (401)
        String net = metered(a) ? (r.apkSize > 0 ? String.format(Locale.ROOT, "移动数据 约 %.1f MB", r.apkSize / 1048576.0) : "移动数据") : "不计流量";
        String[][] info = {{"大小", size}, {"校验", sha ? "SHA-256" : "无"}, {"网络", net}};
        for (String[] kv : info) {
            LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(0, -1, 1f);
            lp.setMargins(dp(a, 4), 0, dp(a, 4), 0);
            blocks.addView(infoBlock(a, kv[0], kv[1]), lp);
        }
        body.addView(blocks);
        String notes = cleanNotes(r.notes);
        if (!notes.isEmpty()) body.addView(notesBox(a, notes, r.notes));
        if (r.apkUrl != null) body.addView(mainButton(a, "立即更新", v -> download(a, r, us)));
        else body.addView(mainButton(a, "打开发布页", v -> { us.dialog.dismiss(); a.openExternal(r.page); }));
        body.addView(textRow(a, manual ? null : "跳过此版本", v -> { Prefs.put(a, Prefs.SKIP_VERSION, r.tag); us.dialog.dismiss(); },
                "以后再说", v -> us.dialog.dismiss()));
        us.dialog.show();
    }

    /** Notes with their list bullets kept and heading lines in bold (399). */
    static CharSequence styled(String text, String md) {
        android.text.SpannableStringBuilder sb = new android.text.SpannableStringBuilder(text);
        try {
            for (String h : Logic.noteHeadings(md)) {
                int i = text.indexOf(h);
                while (i >= 0) {
                    boolean lineStart = i == 0 || text.charAt(i - 1) == '\n';
                    int end = i + h.length();
                    if (lineStart && (end == text.length() || text.charAt(end) == '\n')) {
                        sb.setSpan(new android.text.style.StyleSpan(android.graphics.Typeface.BOLD), i, end, android.text.Spanned.SPAN_EXCLUSIVE_EXCLUSIVE);
                    }
                    i = text.indexOf(h, end);
                }
            }
        } catch (Throwable ignored) {}
        return sb;
    }

    /** Release notes are markdown; keep them readable as plain text (shared with tests, 397). */
    static String cleanNotes(String md) {
        return Logic.cleanNotes(md);
    }

    private static boolean metered(android.content.Context c) {
        try {
            android.net.ConnectivityManager cm = (android.net.ConnectivityManager) c.getSystemService(android.content.Context.CONNECTIVITY_SERVICE);
            return cm != null && cm.isActiveNetworkMetered();
        } catch (Exception e) {
            return false;
        }
    }

    // ---- background download (396): progress in a notification, the install offered when done ----
    private static void notifyProgress(android.content.Context c, String tag, long done, long total, String text, boolean finished, boolean ok) {
        try {
            android.app.NotificationManager nm = (android.app.NotificationManager) c.getSystemService(android.content.Context.NOTIFICATION_SERVICE);
            if (nm == null) return;
            if (nm.getNotificationChannel(UPDATE_CHANNEL) == null) {
                android.app.NotificationChannel ch = new android.app.NotificationChannel(UPDATE_CHANNEL, "应用更新", android.app.NotificationManager.IMPORTANCE_LOW);
                ch.setShowBadge(false);
                nm.createNotificationChannel(ch);
            }
            Intent open = new Intent(c, MainActivity.class).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP);
            android.app.PendingIntent pi = android.app.PendingIntent.getActivity(c, 20, open,
                    android.app.PendingIntent.FLAG_UPDATE_CURRENT | android.app.PendingIntent.FLAG_IMMUTABLE);
            android.app.Notification.Builder b = new android.app.Notification.Builder(c, UPDATE_CHANNEL)
                    .setSmallIcon(R.drawable.ic_stat_yiwei)
                    .setContentTitle(finished ? (ok ? "新版本 " + tag + " 已下载" : "更新下载失败") : "正在下载 " + tag)
                    .setContentText(text)
                    .setContentIntent(pi)
                    .setOnlyAlertOnce(true)
                    .setShowWhen(false)
                    .setOngoing(!finished)
                    .setAutoCancel(finished);
            if (!finished) b.setProgress(1000, total > 0 ? (int) Math.min(1000, done * 1000 / total) : 0, total <= 0);
            nm.notify(UPDATE_NOTIF_ID, b.build());
        } catch (Throwable ignored) {}
    }

    private static void cancelProgress(android.content.Context c) {
        try {
            android.app.NotificationManager nm = (android.app.NotificationManager) c.getSystemService(android.content.Context.NOTIFICATION_SERVICE);
            if (nm != null) nm.cancel(UPDATE_NOTIF_ID);
        } catch (Throwable ignored) {}
    }

    // ===================== download =====================

    private static File downloadDir(Activity a) {
        // Android 7+: private cache, shared through FileProvider. Older: app-specific
        // external storage, which the system installer can read through a file:// URI.
        File base = a.getCacheDir();
        if (base == null) base = a.getCacheDir();
        File dir = new File(base, "updates");
        //noinspection ResultOfMethodCallIgnored
        dir.mkdirs();
        return dir;
    }

    private static void download(MainActivity a, Release r) { download(a, r, null); }

    /**
     * Download (v1.26 look): the update sheet turns into its downloading state in place (a new sheet
     * when started from elsewhere). Download, resume, checksum and install logic are unchanged.
     */
    private static void download(MainActivity a, Release r, UpdateSheet from) {
        if (!downloading.compareAndSet(false, true)) {
            if (from != null && from.live()) from.dialog.dismiss();
            MainActivity.notifyText(a, "更新正在后台下载，完成后会提示安装");
            return;
        }
        try {
            startDownload(a, r, from);
        } catch (RuntimeException e) {
            downloading.set(false);   // never stuck "downloading" when the sheet could not be built
            throw e;
        }
    }

    private static void startDownload(MainActivity a, Release r, UpdateSheet from) {
        final AtomicBoolean cancelled = new AtomicBoolean(false);
        final AtomicBoolean background = new AtomicBoolean(false);
        final android.content.Context appCtx = a.getApplicationContext();
        final UpdateSheet us = from != null && from.live() ? from : newSheet(a);
        LinearLayout box = us.body;
        box.removeAllViews();
        box.addView(sheetHead(a, "正在下载 " + r.version, r.apkSize > 0 ? String.format(Locale.ROOT, "共 %.1f MB，完成后校验并安装", r.apkSize / 1048576.0) : "完成后校验并安装"));
        final ProgressBar bar = new ProgressBar(a, null, android.R.attr.progressBarStyleHorizontal);
        bar.setMax(1000);
        bar.setIndeterminate(r.apkSize <= 0);
        // 6 dp round-ended bar: surface-3 track, brand-red fill
        android.graphics.drawable.ClipDrawable fill = new android.graphics.drawable.ClipDrawable(
                Ui.accentFillH(a, dp(a, 3)), android.view.Gravity.START, android.graphics.drawable.ClipDrawable.HORIZONTAL);
        android.graphics.drawable.LayerDrawable ld = new android.graphics.drawable.LayerDrawable(
                new android.graphics.drawable.Drawable[]{Ui.round(Ui.chipBg(a), dp(a, 3)), fill});
        ld.setId(0, android.R.id.background);
        ld.setId(1, android.R.id.progress);
        bar.setProgressDrawable(ld);
        bar.setIndeterminateTintList(Ui.accentList(a));
        LinearLayout.LayoutParams bp = new LinearLayout.LayoutParams(-1, dp(a, 6));
        bp.setMargins(dp(a, 24), dp(a, 8), dp(a, 24), dp(a, 8));
        box.addView(bar, bp);
        final TextView label = Ui.text(a, "准备下载…", Ui.BODY_M, Ui.TEXT_2);
        Ui.tnum(label);   // "6.3 / 9.8 MB" keeps its width while it counts
        label.setPadding(dp(a, 24), 0, dp(a, 24), 0);
        box.addView(label);
        final android.app.Dialog dlg = us.dialog;
        dlg.setCancelable(false);
        dlg.setCanceledOnTouchOutside(false);
        // keep using the app (396): progress moves to a notification, the install is offered when done
        box.addView(textRow(a, "后台下载", v -> {
            background.set(true);
            notifyProgress(appCtx, r.tag, 0, r.apkSize, "下载完成后点此安装", false, false);
            dlg.dismiss();
        }, "取消下载", v -> { cancelled.set(true); dlg.dismiss(); }));
        if (!dlg.isShowing()) dlg.show();
        final WeakReference<MainActivity> ref = new WeakReference<>(a);
        final String safe = r.apkName.replaceAll("[^A-Za-z0-9._-]", "_");
        final File dir = downloadDir(a);

        IO.execute(() -> {
            File out = new File(dir, safe);
            File part = new File(dir, safe + ".part");
            String error = null;
            try {
                // keep a matching partial download (resume, 84); drop everything else
                File[] old = dir.listFiles();
                if (old != null) for (File f : old) if (!f.equals(part)) //noinspection ResultOfMethodCallIgnored
                    f.delete();
                String expect = r.sha256;
                if (expect == null && r.shaUrl != null) expect = fetchSha(r.shaUrl);
                // GitHub only (v1.15: the mainland mirrors are gone); each source is retried 3 times
                java.util.List<String> urls = new java.util.ArrayList<>();
                urls.add(r.apkUrl);
                if (r.altApkUrl != null) urls.add(r.altApkUrl);
                Exception last = null;
                boolean ok = false;
                for (int u = 0; u < urls.size() && !ok; u++) {
                    int tries = 3;
                    for (int attempt = 0; attempt < tries && !ok; attempt++) {
                        if (cancelled.get()) throw new InterruptedException();
                        try {
                            fetchTo(urls.get(u), part, r.apkSize, cancelled, bar, label, background, appCtx, r.tag);
                            String bad = null;
                            if (r.apkSize > 0 && part.length() != r.apkSize) bad = "下载不完整";
                            else if (expect != null && !expect.equalsIgnoreCase(fileSha(part))) bad = "安装包校验失败（SHA-256 不一致）";
                            if (bad != null) {
                                //noinspection ResultOfMethodCallIgnored
                                part.delete();
                                last = new Exception(bad + "，已删除，请重试");
                                Diag.log("update", bad + " from " + (u == 0 && urls.size() > 1 ? "first source" : "source " + u));
                                break;                   // this source gave a bad file: next source
                            }
                            ok = true;
                        } catch (InterruptedException ie) {
                            throw ie;
                        } catch (java.io.FileNotFoundException nf) {
                            last = nf;
                            break;                       // 404 on this URL: try the next one
                        } catch (Exception e) {
                            last = e;
                            Diag.log("update", "download try " + (attempt + 1) + ": " + e.getMessage());
                            try { Thread.sleep(1500L * (attempt + 1)); } catch (InterruptedException ie) { throw ie; }
                        }
                    }
                    if (!ok && u < urls.size() - 1) { //noinspection ResultOfMethodCallIgnored
                        part.delete();                   // different source: start that one clean
                    }
                }
                if (!ok) throw last != null ? last : new Exception("下载失败");
                if (!part.renameTo(out)) throw new Exception("无法保存安装包");
            } catch (InterruptedException e) {
                error = "";
                //noinspection ResultOfMethodCallIgnored
                part.delete();
            } catch (Exception e) {
                error = e.getMessage() == null ? e.getClass().getSimpleName() : e.getMessage();
                if (e instanceof java.io.FileNotFoundException) error = "下载地址不存在（HTTP 404）";
            }
            final String ferr = error;
            downloading.set(false);
            MAIN.post(() -> {
                MainActivity act = ref.get();
                // the window may belong to an activity that is gone (255): dismiss only an attached dialog
                try { if (dlg.isShowing() && dlg.getWindow() != null && dlg.getWindow().getDecorView().isAttachedToWindow()) dlg.dismiss(); } catch (Exception ignored) {}
                if (background.get()) {
                    // (396) on screen: install now as before; otherwise the notification offers it
                    if (ferr == null && out.exists() && (!alive(act) || !MainActivity.isVisible())) {
                        Prefs.put(appCtx, Prefs.PENDING_APK, out.getAbsolutePath());
                        notifyProgress(appCtx, r.tag, 1, 1, "点此安装", true, true);
                        return;
                    }
                    if (ferr != null && !ferr.isEmpty()) notifyProgress(appCtx, r.tag, 0, 0, ferr, true, false);
                    else cancelProgress(appCtx);
                }
                if (!alive(act)) {
                    // finished while the screen was gone: offered at the next start / resume
                    if (ferr == null && out.exists()) Prefs.put(appCtx(ref), Prefs.PENDING_APK, out.getAbsolutePath());
                    return;
                }
                if (ferr != null) {
                    if (!ferr.isEmpty()) {
                        Ui.confirmSheet(act, "更新失败", ferr, "重试", () -> download(act, r),
                                "浏览器下载", () -> act.openExternal(r.apkUrl));
                    }
                    return;
                }
                install(act, out);
            });
        });
    }

    /** One download attempt into part (resuming it with a Range request when possible). */
    private static void fetchTo(String src, File part, long size, AtomicBoolean cancelled, ProgressBar bar, TextView label,
                                AtomicBoolean background, android.content.Context appCtx, String tag) throws Exception {
        HttpURLConnection c = null;
        try {
            URL url = new URL(src);
            long have = part.exists() ? part.length() : 0;
            if (size > 0 && have >= size) have = 0;
            int code = 0;
            // GitHub redirects to its asset CDN; follow by hand so https->https hops always work
            for (int hop = 0; hop < 6; hop++) {
                c = (HttpURLConnection) url.openConnection();
                c.setInstanceFollowRedirects(false);
                c.setConnectTimeout(15000);
                c.setReadTimeout(30000);
                c.setRequestProperty("User-Agent", "YiWei-updater");
                c.setRequestProperty("Accept", "application/octet-stream");
                if (have > 0) c.setRequestProperty("Range", "bytes=" + have + "-");
                code = c.getResponseCode();
                if (code >= 300 && code < 400) {
                    String loc = c.getHeaderField("Location");
                    c.disconnect();
                    c = null;
                    if (loc == null) throw new Exception("下载地址跳转失败");
                    if (!loc.startsWith("https://") && !loc.startsWith("/")) throw new Exception("下载地址不安全");
                    url = new URL(url, loc);
                    continue;
                }
                break;
            }
            if (c == null) throw new Exception("下载地址跳转次数过多");
            if (code == 404) throw new java.io.FileNotFoundException(src);
            boolean append = code == 206 && have > 0;
            if (code != 200 && !append) throw new Exception("下载失败：HTTP " + code);
            if (!append) have = 0;
            long len = c.getContentLength();
            long total = len > 0 ? len + have : size;
            long done = have, lastUi = 0, lastNotif = 0;
            try (InputStream in = c.getInputStream(); OutputStream os = new FileOutputStream(part, append)) {
                byte[] buf = new byte[65536];
                int n;
                while ((n = in.read(buf)) > 0) {
                    if (cancelled.get()) throw new InterruptedException();
                    os.write(buf, 0, n);
                    done += n;
                    long now = System.currentTimeMillis();
                    if (now - lastUi > 150) {
                        lastUi = now;
                        final long d0 = done, t0 = total;
                        MAIN.post(() -> { if (bar.isAttachedToWindow()) progress(bar, label, d0, t0); });   // (255)
                    }
                    if (background.get() && now - lastNotif > 1000) {   // (396) at most once a second
                        lastNotif = now;
                        notifyProgress(appCtx, tag, done, total, String.format(Locale.ROOT, "%.1f / %.1f MB", done / 1048576.0, total / 1048576.0), false, false);
                    }
                }
            }
            if (total > 0 && done < total) throw new java.io.IOException("连接中断");
        } finally {
            if (c != null) c.disconnect();
        }
    }

    private static String fetchSha(String url) {
        HttpURLConnection c = null;
        try {
            for (int hop = 0; hop < 6; hop++) {
                c = (HttpURLConnection) new URL(url).openConnection();
                c.setInstanceFollowRedirects(false);
                c.setConnectTimeout(10000);
                c.setReadTimeout(10000);
                c.setRequestProperty("User-Agent", "YiWei-updater");
                int code = c.getResponseCode();
                if (code >= 300 && code < 400 && c.getHeaderField("Location") != null) {
                    url = new URL(new URL(url), c.getHeaderField("Location")).toString();
                    c.disconnect();
                    c = null;
                    continue;
                }
                if (code != 200) return null;
                String t = readAll(c.getInputStream()).trim().split("\\s+")[0].toLowerCase(Locale.ROOT);
                return t.matches("[0-9a-f]{64}") ? t : null;
            }
            return null;
        } catch (Exception e) {
            return null;
        } finally {
            if (c != null) c.disconnect();
        }
    }

    static String fileSha(File f) throws Exception {
        java.security.MessageDigest md = java.security.MessageDigest.getInstance("SHA-256");
        try (InputStream in = new java.io.FileInputStream(f)) {
            byte[] buf = new byte[65536];
            int n;
            while ((n = in.read(buf)) > 0) md.update(buf, 0, n);
        }
        StringBuilder b = new StringBuilder();
        for (byte x : md.digest()) b.append(String.format(Locale.ROOT, "%02x", x & 0xff));
        return b.toString();
    }

    // ===================== what's new after an upgrade (138) =====================

    public static void showWhatsNew(final MainActivity a, final String version) {
        String saved = Prefs.str(a, Prefs.NOTES_FOR, "").equals(version) ? Prefs.str(a, Prefs.NOTES, "") : "";
        if (!saved.isEmpty()) { whatsNewDialog(a, version, saved); return; }
        final WeakReference<MainActivity> ref = new WeakReference<>(a);
        IO.execute(() -> {
            String notes = "";
            try { notes = fetchApi(API_TAG + "v" + version).notes; } catch (Exception ignored) {}
            final String n = notes;
            MAIN.post(() -> {
                MainActivity act = ref.get();
                if (act != null && !act.isFinishing() && !n.isEmpty()) whatsNewDialog(act, version, n);
            });
        });
    }

    private static void whatsNewDialog(MainActivity a, String version, String notes) {
        String body = cleanNotes(notes);
        if (body.isEmpty()) return;
        final UpdateSheet us = newSheet(a);
        us.body.addView(sheetHead(a, "已更新到 " + version, a.getString(R.string.app_name)));
        us.body.addView(notesBox(a, body, notes));
        us.body.addView(mainButton(a, "知道了", v -> us.dialog.dismiss()));
        us.dialog.show();
    }

    private static void progress(ProgressBar bar, TextView label, long done, long total) {
        if (total > 0) {
            bar.setIndeterminate(false);
            bar.setProgress((int) Math.min(1000, done * 1000 / total));
            label.setText(String.format(Locale.ROOT, "%.1f / %.1f MB", done / 1048576.0, total / 1048576.0));
        } else {
            label.setText(String.format(Locale.ROOT, "%.1f MB", done / 1048576.0));
        }
    }

    // ===================== install =====================

    private static void install(MainActivity a, File apk) {
        // sanity check: same package, newer build
        try {
            PackageManager pm = a.getPackageManager();
            PackageInfo arch = pm.getPackageArchiveInfo(apk.getAbsolutePath(), 0);
            if (arch != null && !a.getPackageName().equals(arch.packageName)) {
                Toast.makeText(a, "安装包不是 " + a.getString(R.string.app_name) + "，已取消", Toast.LENGTH_LONG).show();
                return;
            }
        } catch (Exception ignored) {}
        // same signing certificate as the installed app (395): a package signed by anyone else is refused
        if (Build.VERSION.SDK_INT >= 28) {
            String same = sameSigner(a, apk);
            if ("no".equals(same)) {
                Diag.log("update", "certificate mismatch: install refused");
                //noinspection ResultOfMethodCallIgnored
                apk.delete();
                Ui.confirmSheet(a, "安装包签名不一致", "下载的安装包不是用本 App 的证书签名的，已删除，没有安装。可以到 GitHub Releases 手动核对。",
                        "打开 Releases", () -> a.openExternal(RELEASES), "关闭", null);
                return;
            }
            if (!"yes".equals(same)) Diag.log("update", "certificate not checked: " + same);
        }

        if (!a.getPackageManager().canRequestPackageInstalls()) {
            Prefs.put(a, Prefs.PENDING_APK, apk.getAbsolutePath());
            Ui.confirmSheet(a, "需要允许安装应用",
                    "请在下一页为 " + a.getString(R.string.app_name) + " 打开「允许安装未知应用 / 允许来自此来源的应用」，返回后会自动继续安装。",
                    "去开启", () -> {
                        try {
                            a.startActivity(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                                    Uri.parse("package:" + a.getPackageName())));
                        } catch (Exception e) {
                            a.openAppDetails();
                        }
                    },
                    "取消", () -> Prefs.get(a).edit().remove(Prefs.PENDING_APK).apply());
            return;
        }
        launchInstaller(a, apk);
    }

    /** "yes" / "no", or why it could not be told (then the system installer still checks it). */
    @android.annotation.TargetApi(28)
    static String sameSigner(Activity a, File apk) {
        try {
            PackageManager pm = a.getPackageManager();
            PackageInfo arch = pm.getPackageArchiveInfo(apk.getAbsolutePath(), PackageManager.GET_SIGNING_CERTIFICATES);
            PackageInfo mine = pm.getPackageInfo(a.getPackageName(), PackageManager.GET_SIGNING_CERTIFICATES);
            if (arch == null || arch.signingInfo == null || mine.signingInfo == null) return "no signing info";
            android.content.pm.Signature[] theirs = arch.signingInfo.hasMultipleSigners()
                    ? arch.signingInfo.getApkContentsSigners() : arch.signingInfo.getSigningCertificateHistory();
            android.content.pm.Signature[] ours = mine.signingInfo.hasMultipleSigners()
                    ? mine.signingInfo.getApkContentsSigners() : mine.signingInfo.getSigningCertificateHistory();
            if (theirs == null || ours == null || theirs.length == 0 || ours.length == 0) return "empty";
            java.util.Set<String> mineSet = new java.util.HashSet<>();
            for (android.content.pm.Signature s : ours) mineSet.add(sha256(s.toByteArray()));
            for (android.content.pm.Signature s : theirs) if (mineSet.contains(sha256(s.toByteArray()))) return "yes";
            return "no";
        } catch (Throwable t) {
            return String.valueOf(t);
        }
    }

    private static String sha256(byte[] b) throws Exception {
        java.security.MessageDigest md = java.security.MessageDigest.getInstance("SHA-256");
        StringBuilder sb = new StringBuilder();
        for (byte x : md.digest(b)) sb.append(String.format(Locale.ROOT, "%02x", x & 0xff));
        return sb.toString();
    }

    @SuppressWarnings("deprecation")
    private static void launchInstaller(Activity a, File apk) {
        try {
            Intent i = new Intent(Intent.ACTION_VIEW);
            Uri uri = FileProvider.getUriForFile(a, a.getPackageName() + ".updates", apk);
            i.setDataAndType(uri, APK_MIME);
            i.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
            i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            i.putExtra(Intent.EXTRA_NOT_UNKNOWN_SOURCE, true);
            a.startActivity(i);
        } catch (Exception e) {
            Toast.makeText(a, "无法打开系统安装器：" + e.getMessage(), Toast.LENGTH_LONG).show();
        }
    }

    // ===================== versions =====================

    public static String installedVersion(Activity a) {
        try {
            PackageInfo i = a.getPackageManager().getPackageInfo(a.getPackageName(), 0);
            return i.versionName == null ? "0" : i.versionName;
        } catch (Exception e) {
            return "0";
        }
    }

    /** See {@link Logic#compareVersions}. */
    public static int compareVersions(String a, String b) {
        return Logic.compareVersions(a, b);
    }

    private static String readAll(InputStream in) throws java.io.IOException {
        try (InputStream is = in) {
            ByteArrayOutputStream bos = new ByteArrayOutputStream();
            byte[] buf = new byte[8192];
            int n;
            while ((n = is.read(buf)) > 0) bos.write(buf, 0, n);
            return bos.toString("UTF-8");
        }
    }
}
