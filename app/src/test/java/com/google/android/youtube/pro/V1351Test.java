package com.google.android.youtube.pro;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;

import org.junit.Test;

/**
 * v1.35.1 performance hotfix: liquid glass made scrolling and playback stutter on the user's 120 Hz phone.
 * 界面效果 now defaults to simple, and schema 4 moves everyone who upgrades back to simple once.
 */
public class V1351Test {
    @Test public void simpleIsTheDefault() {
        assertFalse(PrefsModel.defBool(Prefs.GLASS_UI));
        assertEquals(4, PrefsModel.SCHEMA);
    }

    @Test public void upgradeFromV135ResetsGlassOnceAndKeepsTheRest() {
        for (Object stored : new Object[]{true, false}) {
            PrefsModel.MapStore s = new PrefsModel.MapStore();
            s.put(PrefsModel.PREFS_SCHEMA, 3);
            s.put(Prefs.GLASS_UI, stored);
            s.put(Prefs.AMOLED, false);
            s.put(Prefs.QUALITY, "720");
            assertTrue(PrefsModel.migrate(s));
            assertEquals(4, s.get(PrefsModel.PREFS_SCHEMA));
            assertNull("choice dropped: the default (simple) applies", s.get(Prefs.GLASS_UI));
            assertEquals(false, s.get(Prefs.AMOLED));
            assertEquals("720", s.get(Prefs.QUALITY));
        }
    }

    @Test public void glassPickedAgainAfterTheResetSticks() {
        PrefsModel.MapStore s = new PrefsModel.MapStore();
        s.put(PrefsModel.PREFS_SCHEMA, 3);
        s.put(Prefs.GLASS_UI, true);
        assertTrue(PrefsModel.migrate(s));
        s.put(Prefs.GLASS_UI, true);   // the user chooses 液态玻璃 in settings
        assertFalse("schema 4 runs once", PrefsModel.migrate(s));
        assertEquals(true, s.get(Prefs.GLASS_UI));
    }

    @Test public void freshInstallOnlyWritesTheSchema() {
        PrefsModel.MapStore s = new PrefsModel.MapStore();
        assertTrue(PrefsModel.migrate(s));
        assertEquals(1, s.map.size());
    }
}
