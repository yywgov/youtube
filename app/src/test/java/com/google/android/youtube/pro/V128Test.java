package com.google.android.youtube.pro;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertTrue;

import org.junit.Test;

/** v1.28 fixes: plain-Java logic behind them. */
public class V128Test {

    /** A sheet follows the window width after turning the phone: 560 dp past 600 dp, full width below. */
    @Test public void sheetWidthFollowsWindow() {
        assertEquals(-1, Logic.sheetWidthPx(1080, 3f));          // 360 dp phone, portrait
        assertEquals(1680, Logic.sheetWidthPx(2400, 3f));        // 800 dp landscape: 560 dp
        assertEquals(-1, Logic.sheetWidthPx(1800, 3f));          // exactly 600 dp stays full width
        assertEquals(-1, Logic.sheetWidthPx(1000, 0f));
    }

    /** The playback wake lock is renewed long before its 4 h timeout, never more than once a minute. */
    @Test public void wakeRenewal() {
        long t = 4 * 60 * 60_000L;
        assertTrue(Logic.wakeRenewMs(t) < t);
        assertEquals(30 * 60_000L, Logic.wakeRenewMs(t));
        assertEquals(60_000L, Logic.wakeRenewMs(1000));
    }
}
