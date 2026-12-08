package com.google.android.youtube.pro;

import android.animation.TimeInterpolator;
import android.animation.ValueAnimator;
import android.content.Context;
import android.graphics.Canvas;
import android.graphics.ColorFilter;
import android.graphics.LinearGradient;
import android.graphics.Matrix;
import android.graphics.Outline;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.PixelFormat;
import android.graphics.RadialGradient;
import android.graphics.Rect;
import android.graphics.RectF;
import android.graphics.Shader;
import android.graphics.drawable.Drawable;
import android.view.View;
import android.view.Window;
import android.view.WindowManager;
import android.widget.LinearLayout;

/**
 * Liquid glass (v1.34) for the native screens: one material, drawn cheaply.
 *
 * <ul>
 *   <li>{@link Surface}: translucent body with a light-to-dark fill, an inner top sheen, a rim that is
 *       bright at the top and faint at the bottom, and (on controls) a specular spot that follows the
 *       finger through the platform hotspot. Static once drawn: the view's display list caches it.</li>
 *   <li>Real blur behind sheets and dialogs on Android 12+ through the window manager's cross-window
 *       blur (it also blurs the video), when the device allows it; else a denser body (simulated).</li>
 *   <li>Real edge refraction on Android 13+ ({@link LensBar}: an AGSL runtime shader bends what lies
 *       under the moving lens), only while the lens travels; at rest the effect is removed.</li>
 *   <li>Spring motion ({@link Spring}, damping ratio 0.5–0.7) for press release, sheets, lens, knobs.</li>
 * </ul>
 * Everything checks {@link Prefs#glassOn}: the 界面效果 switch, "remove animations" and battery saver.
 * Colours come from {@link Ui} (contract 350).
 */
public final class Glass {
    private Glass() {}

    /** Glass in effect for views built now. */
    public static boolean on(Context c) { return Prefs.glassOn(c); }

    /** The window manager may blur what is behind a window (Android 12+, device and battery allowing). */
    public static boolean canBlur(Context c) {
        if (android.os.Build.VERSION.SDK_INT < 31) return false;
        try {
            WindowManager wm = c.getSystemService(WindowManager.class);
            return wm != null && wm.isCrossWindowBlurEnabled();
        } catch (Throwable t) {
            return false;
        }
    }

    /** Blur radius behind a window, in px (0 = none). Android 12+ only; a no-op before. */
    public static void blurBehind(Window w, int px) {
        if (w == null || android.os.Build.VERSION.SDK_INT < 31) return;
        try {
            WindowManager.LayoutParams lp = w.getAttributes();
            if (px > 0) w.addFlags(WindowManager.LayoutParams.FLAG_BLUR_BEHIND);
            lp.setBlurBehindRadius(Math.max(0, px));
            w.setAttributes(lp);
        } catch (Throwable ignored) {}
    }

    /**
     * Blur behind ramps in a few steps instead of every frame: each step is a window update, so a
     * handful keeps the sheet's own animation smooth at 120 Hz.
     */
    public static void rampBlur(final View host, final Window w, final int from, final int to, int ms) {
        if (w == null || host == null || android.os.Build.VERSION.SDK_INT < 31) return;
        // v1.35: a new ramp (or cancelBlur) voids the steps still queued from the last one, so a sheet
        // closed while it is still opening never gets its blur turned back up by a late opening step
        final int gen = cancelBlur(w);
        final int steps = 5;
        for (int i = 1; i <= steps; i++) {
            final int px = Math.round(from + (to - from) * (i / (float) steps));
            host.postDelayed(() -> { if (rampGen(w) == gen) blurBehind(w, px); }, (long) (ms * (i - 1) / (float) steps));
        }
    }

    private static final java.util.Map<Window, int[]> RAMPS = new java.util.WeakHashMap<>();

    private static int rampGen(Window w) {
        int[] g = RAMPS.get(w);
        return g == null ? 0 : g[0];
    }

    /** Drops the blur steps still queued for this window; returns the new generation. */
    public static int cancelBlur(Window w) {
        if (w == null) return 0;
        int[] g = RAMPS.get(w);
        if (g == null) { g = new int[1]; RAMPS.put(w, g); }
        return ++g[0];
    }

    /**
     * Android 12+: tells {@code l} (main thread, once at once with the current state) whenever the
     * device turns cross-window blur on or off while a glass window is up (battery saver, thermal,
     * developer option). Returns a handle for {@link #unwatchBlur}, or null when there is nothing to watch.
     */
    public static Object watchBlur(Context c, java.util.function.Consumer<Boolean> l) {
        if (c == null || l == null || android.os.Build.VERSION.SDK_INT < 31) return null;
        try {
            WindowManager wm = c.getSystemService(WindowManager.class);
            if (wm == null) return null;
            wm.addCrossWindowBlurEnabledListener(l);
            return l;
        } catch (Throwable t) {
            return null;
        }
    }

    @SuppressWarnings("unchecked")
    public static void unwatchBlur(Context c, Object handle) {
        if (c == null || handle == null || android.os.Build.VERSION.SDK_INT < 31) return;
        try {
            WindowManager wm = c.getSystemService(WindowManager.class);
            if (wm != null) wm.removeCrossWindowBlurEnabledListener((java.util.function.Consumer<Boolean>) handle);
        } catch (Throwable ignored) {}
    }

    /** Blur radius for sheets and dialogs: 24 dp. */
    public static int blurPx(Context c) { return Ui.dp(c, 24); }

    // ===================== motion =====================

    /**
     * Critically under-damped spring as an interpolator: x(t) = 1 − e^(−ζωt)(cos ωd·t + ζω/ωd · sin ωd·t),
     * ω chosen so the motion has settled (≤ 0.2 %) at t = 1. ζ 0.5 overshoots ≈ 16 %, 0.7 ≈ 4.6 %.
     */
    public static final class Spring implements TimeInterpolator {
        private final float z;
        public Spring(float damping) { z = damping; }
        @Override public float getInterpolation(float t) { return Logic.spring(z, t); }
    }

    /** Press release (v1.34): ζ 0.55, 520 ms. */
    public static final int RELEASE_MS = 520;
    public static TimeInterpolator release() { return new Spring(0.55f); }

    // ===================== backgrounds =====================

    /** Opaque card with the glass sheen and rim (settings cards); flat colour when glass is off. */
    public static Drawable card(Context c, int color, float radiusPx) {
        if (!on(c)) return Ui.round(color, radiusPx);
        return new Surface(c, color, 0xFF, radiusPx, false, false);
    }

    /** Translucent control on a glass sheet (chips, seek buttons, info blocks); finger highlight when clickable. */
    public static Drawable control(Context c, int fallback, float radiusPx, boolean interactive) {
        if (!on(c)) return Ui.round(fallback, radiusPx);
        return new Surface(c, Ui.WHITE, Ui.GLASS_CONTROL >>> 24, radiusPx, false, interactive);
    }

    /** A tinted glass body (accent buttons, the lens, an accent-tinted seek button). */
    public static Drawable tinted(Context c, int color, int alpha, float radiusPx, boolean interactive) {
        if (!on(c)) return Ui.round(color, radiusPx);
        return new Surface(c, color, alpha, radiusPx, false, interactive);
    }

    /**
     * The glass material. Paths and shaders are rebuilt only when the bounds change; a press animates
     * one alpha. Outline follows the shape so elevation shadows and clipping match.
     */
    public static final class Surface extends Drawable {
        private final Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG), sheen = new Paint(Paint.ANTI_ALIAS_FLAG),
                rim = new Paint(Paint.ANTI_ALIAS_FLAG), spec = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final Path path = new Path(), rimPath = new Path();
        private final RectF rf = new RectF();
        private final Matrix m = new Matrix();
        private final float radius, stroke, sheenH, specMin;
        private final boolean topOnly, interactive;
        private int base, fillAlpha, alpha = 255;
        private float hx = -1, hy = -1, specA = 0f, r;
        private boolean pressed;
        private RadialGradient specShader;
        private ValueAnimator specAnim;

        public Surface(Context c, int base, int fillAlpha, float radiusPx, boolean topOnly, boolean interactive) {
            this.base = base;
            this.fillAlpha = fillAlpha;
            this.radius = radiusPx;
            this.topOnly = topOnly;
            this.interactive = interactive;
            stroke = Math.max(1f, c.getResources().getDisplayMetrics().density);
            sheenH = Ui.dp(c, 28);
            specMin = Ui.dp(c, 56);
            rim.setStyle(Paint.Style.STROKE);
            rim.setStrokeWidth(stroke);
        }

        /** New body colour / opacity (a lens turning, the seek button adding up). */
        public void setBase(int base, int fillAlpha) {
            this.base = base;
            this.fillAlpha = fillAlpha;
            rebuild(getBounds());
            invalidateSelf();
        }

        @Override protected void onBoundsChange(Rect b) { rebuild(b); }

        private void rebuild(Rect b) {
            if (b == null || b.isEmpty()) return;
            r = Math.min(radius, Math.min(b.width(), b.height()) / 2f);
            rf.set(b);
            path.reset();
            path.addRoundRect(rf, radii(r), Path.Direction.CW);
            float h = stroke / 2f;
            rf.set(b.left + h, b.top + h, b.right - h, topOnly ? b.bottom + r : b.bottom - h);
            rimPath.reset();
            rimPath.addRoundRect(rf, radii(Math.max(0, r - h)), Path.Direction.CW);
            int top = Ui.withAlpha(Ui.mix(base, Ui.WHITE, 0.07f), fillAlpha);
            int bottom = Ui.withAlpha(base, fillAlpha);
            fill.setShader(new LinearGradient(0, b.top, 0, b.bottom, top, bottom, Shader.TileMode.CLAMP));
            sheen.setShader(new LinearGradient(0, b.top, 0, b.top + Math.min(b.height() * 0.6f, sheenH),
                    Ui.GLASS_SHEEN, 0, Shader.TileMode.CLAMP));
            rim.setShader(new LinearGradient(0, b.top, 0, b.bottom,
                    new int[]{Ui.GLASS_RIM_TOP, Ui.GLASS_RIM_MID, Ui.GLASS_RIM_BOTTOM}, new float[]{0f, 0.4f, 1f},
                    Shader.TileMode.CLAMP));
            if (interactive) {
                float sr = Math.max(specMin, Math.max(b.width(), b.height()) * 0.55f);
                specShader = new RadialGradient(0, 0, sr, Ui.GLASS_SPEC, 0, Shader.TileMode.CLAMP);
            }
            applyAlpha();
        }

        private float[] radii(float v) {
            return topOnly ? new float[]{v, v, v, v, 0, 0, 0, 0} : new float[]{v, v, v, v, v, v, v, v};
        }

        private void applyAlpha() {
            fill.setAlpha(alpha);
            sheen.setAlpha(alpha);
            rim.setAlpha(alpha);
        }

        @Override public void draw(Canvas c) {
            if (path.isEmpty()) return;
            c.drawPath(path, fill);
            c.drawPath(path, sheen);
            if (specA > 0.01f && specShader != null && hx >= 0) {
                m.setTranslate(hx, hy);
                specShader.setLocalMatrix(m);
                spec.setShader(specShader);
                spec.setAlpha(Math.round(255 * specA * (alpha / 255f)));
                c.drawPath(path, spec);
            }
            c.drawPath(rimPath, rim);
        }

        @Override public boolean isStateful() { return interactive; }

        @Override protected boolean onStateChange(int[] state) {
            if (!interactive) return false;
            boolean p = false;
            for (int s : state) if (s == android.R.attr.state_pressed) { p = true; break; }
            if (p != pressed) {
                pressed = p;
                animateSpec(p ? 1f : 0f, p ? 90 : 300);
            }
            return false;
        }

        private void animateSpec(float to, int ms) {
            if (specAnim != null) specAnim.cancel();
            specAnim = ValueAnimator.ofFloat(specA, to);
            specAnim.setDuration(ms);
            specAnim.setInterpolator(Ui.easeOut());
            specAnim.addUpdateListener(a -> { specA = (Float) a.getAnimatedValue(); invalidateSelf(); });
            specAnim.start();
        }

        /** The finger's position (View hands it to its background on every move while pressed). */
        @Override public void setHotspot(float x, float y) {
            hx = x;
            hy = y;
            if (specA > 0.01f) invalidateSelf();
        }

        @Override public void getOutline(Outline o) {
            Rect b = getBounds();
            if (b.isEmpty()) return;
            if (topOnly) o.setRoundRect(b.left, b.top, b.right, b.bottom + Math.round(r), r);
            else o.setRoundRect(b, r);
            o.setAlpha(Math.min(1f, fillAlpha / 255f) * (alpha / 255f));
        }

        @Override public void setAlpha(int a) { alpha = a; applyAlpha(); invalidateSelf(); }
        @Override public int getAlpha() { return alpha; }
        @Override public void setColorFilter(ColorFilter cf) { fill.setColorFilter(cf); }
        @Override public int getOpacity() { return PixelFormat.TRANSLUCENT; }
    }

    // ===================== switch and slider =====================

    /**
     * Switch knob / slider thumb. At rest a solid white pill with a contact shadow; while pressed or
     * crossing the track (a pulse on every check change) it swells into a clear lens with a bright rim,
     * so the track shows through it. The animation runs only while that happens.
     */
    public static final class Knob extends Drawable {
        private final Paint body = new Paint(Paint.ANTI_ALIAS_FLAG), ring = new Paint(Paint.ANTI_ALIAS_FLAG),
                shade = new Paint(Paint.ANTI_ALIAS_FLAG), hi = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final RectF box = new RectF();
        private final boolean slider;
        private final int w, h;
        private final float r0, sh, rimW;
        private float press = 0f, pulse = 0f;
        private boolean checked, pressed, known;
        private ValueAnimator pressAnim, pulseAnim;
        private int alpha = 255;
        private LinearGradient hiShader;
        private final Matrix hiM = new Matrix();

        public Knob(Context c, boolean slider) {
            this.slider = slider;
            w = Ui.dp(c, slider ? 44 : 32);
            h = Ui.dp(c, slider ? 32 : 32);
            r0 = Ui.dp(c, slider ? 10 : 12);
            sh = Ui.dp(c, 1);
            rimW = Math.max(1f, Ui.dp(c, 1.25f));
            ring.setStyle(Paint.Style.STROKE);
            ring.setStrokeWidth(rimW);
        }

        @Override public int getIntrinsicWidth() { return w; }
        @Override public int getIntrinsicHeight() { return h; }
        @Override public boolean isStateful() { return true; }

        @Override protected boolean onStateChange(int[] state) {
            boolean ck = false, pr = false;
            for (int s : state) {
                if (s == android.R.attr.state_checked) ck = true;
                else if (s == android.R.attr.state_pressed) pr = true;
            }
            boolean changed = false;
            if (known && ck != checked && !slider) { startPulse(); changed = true; }
            checked = ck;
            known = true;
            if (pr != pressed) {
                pressed = pr;
                if (pressAnim != null) pressAnim.cancel();
                pressAnim = ValueAnimator.ofFloat(press, pr ? 1f : 0f);
                pressAnim.setDuration(pr ? 180 : Glass.RELEASE_MS);
                pressAnim.setInterpolator(pr ? Ui.easeOut() : new Spring(0.6f));
                pressAnim.addUpdateListener(a -> { press = (Float) a.getAnimatedValue(); invalidateSelf(); });
                pressAnim.start();
                changed = true;
            }
            return changed;
        }

        /** 0 → 1 → 0 while the platform switch slides the knob across (≈ 250 ms). */
        private void startPulse() {
            if (pulseAnim != null) pulseAnim.cancel();
            pulseAnim = ValueAnimator.ofFloat(0f, 1f);
            pulseAnim.setDuration(380);
            pulseAnim.setInterpolator(new android.view.animation.LinearInterpolator());
            pulseAnim.addUpdateListener(a -> {
                float t = (Float) a.getAnimatedValue();
                pulse = (float) Math.sin(Math.PI * t);
                invalidateSelf();
            });
            pulseAnim.start();
        }

        @Override public void draw(Canvas c) {
            Rect b = getBounds();
            float s = Math.max(0f, Math.min(1.2f, Math.max(press, pulse)));
            float cx = b.exactCenterX(), cy = b.exactCenterY();
            float hw = r0 * (1f + (slider ? 0.75f : 0.28f) * s);
            float hh = r0 * (1f + (slider ? 0.3f : 0.1f) * s);
            hw = Math.min(hw, b.width() / 2f);
            hh = Math.min(hh, b.height() / 2f);
            float a = alpha / 255f;
            // contact shadow fades while it lifts into a lens
            shade.setColor(Ui.GLASS_SHADOW);
            shade.setAlpha(Math.round((Ui.GLASS_SHADOW >>> 24) * (1f - 0.7f * Math.min(1f, s)) * a));
            box.set(cx - hw, cy - hh + sh, cx + hw, cy + hh + sh);
            c.drawRoundRect(box, hh, hh, shade);
            box.set(cx - hw, cy - hh, cx + hw, cy + hh);
            int bodyCol = Ui.mix(Ui.SWITCH_THUMB, Ui.GLASS_CLEAR, Math.min(1f, s));
            body.setColor(bodyCol);
            body.setAlpha(Math.round((bodyCol >>> 24) * a));
            c.drawRoundRect(box, hh, hh, body);
            if (s > 0.02f) {
                // lens rim and the bright arc of light along its top edge
                ring.setColor(Ui.GLASS_KNOB_RIM);
                ring.setAlpha(Math.round((Ui.GLASS_KNOB_RIM >>> 24) * Math.min(1f, s) * a));
                float in = rimW / 2f;
                box.inset(in, in);
                c.drawRoundRect(box, hh - in, hh - in, ring);
                // v1.35: one unit gradient scaled into place (no new shader on every frame of the swell)
                if (hiShader == null) hiShader = new LinearGradient(0, 0, 0, 1, Ui.GLASS_RIM_TOP, 0, Shader.TileMode.CLAMP);
                hiM.setScale(1f, Math.max(1f, hh));
                hiM.postTranslate(0, cy - hh);
                hiShader.setLocalMatrix(hiM);
                hi.setShader(hiShader);
                hi.setAlpha(Math.round(255 * Math.min(1f, s) * a));
                box.set(cx - hw * 0.72f, cy - hh * 0.86f, cx + hw * 0.72f, cy - hh * 0.1f);
                c.drawRoundRect(box, hh * 0.5f, hh * 0.5f, hi);
            }
        }

        @Override public void setAlpha(int a) { alpha = a; invalidateSelf(); }
        @Override public void setColorFilter(ColorFilter cf) { body.setColorFilter(cf); }
        @Override public int getOpacity() { return PixelFormat.TRANSLUCENT; }
    }

    /** Switch track: brand-red glass when on, frosted white when off, crossfading on change. */
    public static final class Track extends Drawable {
        private final Paint on = new Paint(Paint.ANTI_ALIAS_FLAG), off = new Paint(Paint.ANTI_ALIAS_FLAG),
                sheen = new Paint(Paint.ANTI_ALIAS_FLAG), rim = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final RectF box = new RectF();
        private final int w, h, accent;
        private float t = 0f;
        private boolean checked, known;
        private ValueAnimator anim;
        private int alpha = 255;

        public Track(Context c) {
            w = Ui.dp(c, 52);
            h = Ui.dp(c, 32);
            accent = Ui.accent(c);
            on.setColor(accent);
            off.setColor(Ui.GLASS_TRACK_OFF);
            rim.setStyle(Paint.Style.STROKE);
            rim.setStrokeWidth(Math.max(1f, c.getResources().getDisplayMetrics().density));
            rim.setColor(Ui.HAIRLINE_STRONG);
        }

        @Override public int getIntrinsicWidth() { return w; }
        @Override public int getIntrinsicHeight() { return h; }
        @Override public boolean isStateful() { return true; }

        @Override protected boolean onStateChange(int[] state) {
            boolean ck = false;
            for (int s : state) if (s == android.R.attr.state_checked) { ck = true; break; }
            if (known && ck == checked) return false;
            checked = ck;
            if (!known) { known = true; t = ck ? 1f : 0f; return true; }
            if (anim != null) anim.cancel();
            anim = ValueAnimator.ofFloat(t, ck ? 1f : 0f);
            anim.setDuration(220);
            anim.setInterpolator(Ui.easeOut());
            anim.addUpdateListener(a -> { t = (Float) a.getAnimatedValue(); invalidateSelf(); });
            anim.start();
            return true;
        }

        @Override protected void onBoundsChange(Rect b) {
            sheen.setShader(new LinearGradient(0, b.top, 0, b.exactCenterY(), Ui.GLASS_RIM_TOP, 0, Shader.TileMode.CLAMP));
        }

        @Override public void draw(Canvas c) {
            Rect b = getBounds();
            float th = Math.min(b.height(), h);
            float top = b.exactCenterY() - th / 2f;
            box.set(b.left, top, b.right, top + th);
            float rr = th / 2f, a = alpha / 255f;
            off.setAlpha(Math.round((Ui.GLASS_TRACK_OFF >>> 24) * (1f - t) * a));
            c.drawRoundRect(box, rr, rr, off);
            on.setAlpha(Math.round(255 * t * a));
            c.drawRoundRect(box, rr, rr, on);
            sheen.setAlpha(Math.round(110 * a));
            c.drawRoundRect(box, rr, rr, sheen);
            float in = rim.getStrokeWidth() / 2f;
            box.inset(in, in);
            rim.setAlpha(Math.round((Ui.HAIRLINE_STRONG >>> 24) * a));
            c.drawRoundRect(box, rr - in, rr - in, rim);
        }

        @Override public void setAlpha(int a) { alpha = a; invalidateSelf(); }
        @Override public void setColorFilter(ColorFilter cf) { on.setColorFilter(cf); }
        @Override public int getOpacity() { return PixelFormat.TRANSLUCENT; }
    }

    // ===================== segmented control =====================

    /**
     * A row of segments whose selection is one glass lens that travels on a spring and swells a little
     * on the way. On Android 13+ an AGSL shader bends the labels under the lens edges while it moves
     * (real refraction of what is under it); at rest the effect is removed, so a still control costs
     * nothing extra. Older versions and a failed shader keep the lens without the bending.
     */
    public static final class LensBar extends LinearLayout {
        private final Surface lens;
        private final float radius;
        private final RectF cur = new RectF(), from = new RectF(), to = new RectF(), tmp = new RectF();
        private final Spring spring = new Spring(0.68f);
        private ValueAnimator anim;
        private int sel = -1;
        private boolean placed;
        private float stretch;
        private Object shader;   // android.graphics.RuntimeShader on API 33+, kept untyped for older verifiers
        private boolean shaderTried;

        public LensBar(Context c, float radiusPx) {
            super(c);
            setOrientation(HORIZONTAL);
            setWillNotDraw(false);
            radius = radiusPx;
            lens = new Surface(c, Ui.accent(c), 0xF2, radiusPx, false, false);
            lens.setCallback(this);
        }

        @Override protected boolean verifyDrawable(Drawable who) { return who == lens || super.verifyDrawable(who); }

        public int selected() { return sel; }

        /** Select segment i; the lens travels there (or jumps, before layout or with animations off). */
        public void select(int i, boolean animate) {
            if (i == sel && placed) return;
            sel = i;
            if (getWidth() == 0 || !placed || !animate || Prefs.animationsOff(getContext())) {
                if (anim != null) anim.cancel();
                placed = false;
                requestLayout();
                invalidate();
                if (getWidth() > 0) snap();
                return;
            }
            if (!target(i, to)) return;
            from.set(cur);
            if (anim != null) anim.cancel();
            anim = ValueAnimator.ofFloat(0f, 1f);
            anim.setDuration(560);
            anim.setInterpolator(new android.view.animation.LinearInterpolator());
            anim.addUpdateListener(a -> {
                float t = (Float) a.getAnimatedValue();
                float p = spring.getInterpolation(t);
                stretch = (float) Math.sin(Math.PI * Math.min(1f, t / 0.55f));
                cur.set(from.left + (to.left - from.left) * p, from.top + (to.top - from.top) * p,
                        from.right + (to.right - from.right) * p, from.bottom + (to.bottom - from.bottom) * p);
                refract(true);
                invalidate();
            });
            anim.addListener(new android.animation.AnimatorListenerAdapter() {
                @Override public void onAnimationEnd(android.animation.Animator a) {
                    stretch = 0f;
                    refract(false);
                    invalidate();
                }
            });
            anim.start();
        }

        private boolean target(int i, RectF out) {
            if (i < 0 || i >= getChildCount()) return false;
            View ch = getChildAt(i);
            out.set(ch.getLeft(), ch.getTop(), ch.getRight(), ch.getBottom());
            return out.width() > 0;
        }

        private void snap() {
            if (target(sel, cur)) placed = true;
            invalidate();
        }

        @Override protected void onLayout(boolean changed, int l, int t, int r, int b) {
            super.onLayout(changed, l, t, r, b);
            if (anim == null || !anim.isRunning()) snap();
        }

        @Override protected void dispatchDraw(Canvas c) {
            if (placed && sel >= 0 && cur.width() > 0) {
                float gx = getResources().getDisplayMetrics().density * 6f * stretch;
                float gy = getResources().getDisplayMetrics().density * 2f * stretch;
                tmp.set(cur.left - gx, cur.top - gy, cur.right + gx, cur.bottom + gy);
                lens.setBounds(Math.round(tmp.left), Math.round(tmp.top), Math.round(tmp.right), Math.round(tmp.bottom));
                lens.draw(c);
            }
            super.dispatchDraw(c);
        }

        /** Bend the content under the lens edges while it moves (Android 13+). */
        private void refract(boolean moving) {
            if (android.os.Build.VERSION.SDK_INT < 33) return;
            if (!moving) { Agsl.clear(this); return; }
            if (!shaderTried) { shaderTried = true; shader = Agsl.make(); }
            if (shader == null) return;
            float d = getResources().getDisplayMetrics().density;
            if (!Agsl.apply(this, shader, cur, radius, d * (2f + 5f * stretch), d * 14f)) shader = null;
        }
    }

    /**
     * AGSL edge refraction: inside the lens, within {@code rim} px of its edge, the content is sampled
     * nearer the centre (it looks magnified and bent at the rim, like thick glass), with a faint lit
     * edge. Outside the lens the content is untouched. Android 13+ only; any failure leaves it off.
     */
    static final class Agsl {
        static final String SRC =
                "uniform shader content;\n" +
                "uniform float4 lens;\n" +
                "uniform float rad;\n" +
                "uniform float bend;\n" +
                "uniform float rim;\n" +
                "half4 main(float2 p) {\n" +
                "  float2 c = (lens.xy + lens.zw) * 0.5;\n" +
                "  float2 h = (lens.zw - lens.xy) * 0.5;\n" +
                "  float2 q = abs(p - c) - h + float2(rad);\n" +
                "  float d = length(max(q, float2(0.0))) + min(max(q.x, q.y), 0.0) - rad;\n" +
                "  if (d > 0.0) { return content.eval(p); }\n" +
                "  float t = clamp(1.0 + d / rim, 0.0, 1.0);\n" +
                "  float2 v = p - c;\n" +
                "  float len = max(length(v), 0.001);\n" +
                "  float2 off = (v / len) * (t * t * bend);\n" +
                "  half4 col = content.eval(p - off);\n" +
                "  half lit = half(t * t * t * 0.12);\n" +
                "  col.rgb = col.rgb + half3(lit) * col.a;\n" +
                "  return col;\n" +
                "}\n";

        static Object make() {
            if (android.os.Build.VERSION.SDK_INT < 33) return null;
            try {
                return new android.graphics.RuntimeShader(SRC);
            } catch (Throwable t) {
                Diag.log("glass", "agsl off: " + t.getClass().getSimpleName());
                return null;
            }
        }

        static boolean apply(View v, Object sh, RectF r, float rad, float bend, float rim) {
            if (android.os.Build.VERSION.SDK_INT < 33) return false;
            try {
                android.graphics.RuntimeShader s = (android.graphics.RuntimeShader) sh;
                s.setFloatUniform("lens", r.left, r.top, r.right, r.bottom);
                s.setFloatUniform("rad", Math.min(rad, Math.min(r.width(), r.height()) / 2f));
                s.setFloatUniform("bend", bend);
                s.setFloatUniform("rim", Math.max(1f, rim));
                v.setRenderEffect(android.graphics.RenderEffect.createRuntimeShaderEffect(s, "content"));
                return true;
            } catch (Throwable t) {
                Diag.log("glass", "agsl failed: " + t.getClass().getSimpleName());
                clear(v);
                return false;
            }
        }

        static void clear(View v) {
            if (android.os.Build.VERSION.SDK_INT < 31) return;
            try { v.setRenderEffect(null); } catch (Throwable ignored) {}
        }
    }
}
