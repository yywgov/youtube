package com.google.android.youtube.pro;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import org.junit.Test;

/** v1.35: the SHA-256 line CI adds to the release page stays out of the in-app notes. */
public class V135Test {
    @Test public void shaLineDropped() {
        String md = "一维视频 1.35.0\n\n- 修复 A\n\nSHA-256（YiWei-1.35.0.apk）：`b1f6715210050318288ac3a6936ef904e2f1398b099fc51c0854be165bd0bdf6`\n";
        String out = Logic.cleanNotes(md);
        assertFalse(out.contains("SHA-256"));
        assertFalse(out.contains("b1f67152"));
        assertEquals("一维视频 1.35.0\n• 修复 A", out);   // the bullet rule also folds the blank line above (since 399)
    }

    @Test public void notesWithoutShaUnchanged() {
        assertEquals("• 修复 A\n• 修复 B", Logic.cleanNotes("- 修复 A\n- 修复 B"));
        assertTrue(Logic.cleanNotes("讲到 SHA-256 校验的说明行").contains("SHA-256"));   // only a line that starts with it goes
    }
}
