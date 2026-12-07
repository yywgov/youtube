package com.google.android.youtube.pro;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertTrue;

import org.junit.Test;

/** v1.34 liquid glass: the spring every glass motion uses, and the new setting key. */
public class V134Test {
    @Test public void springStartsSettlesAndOvershootsByDamping() {
        assertEquals(0f, Logic.spring(0.6f, 0f), 0f);
        assertEquals(1f, Logic.spring(0.6f, 1f), 0f);
        assertEquals(1f, Logic.spring(0.6f, 0.98f), 0.01f);   // settled near the end
        float max55 = 0, max70 = 0;
        for (int i = 0; i <= 200; i++) {
            max55 = Math.max(max55, Logic.spring(0.55f, i / 200f));
            max70 = Math.max(max70, Logic.spring(0.7f, i / 200f));
        }
        assertTrue("ζ 0.55 overshoots ≈ 12 %", max55 > 1.08f && max55 < 1.16f);
        assertTrue("ζ 0.7 overshoots ≈ 5 %", max70 > 1.02f && max70 < 1.07f);
        assertTrue("less damping, more overshoot", max55 > max70);
    }

    @Test public void glassSettingIsAKnownBoolOnByDefault() {
        assertTrue(PrefsModel.isBool(Prefs.GLASS_UI));
        assertTrue(PrefsModel.defBool(Prefs.GLASS_UI));
    }
}
