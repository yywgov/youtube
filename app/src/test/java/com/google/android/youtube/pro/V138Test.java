package com.google.android.youtube.pro;

import static org.junit.Assert.assertArrayEquals;
import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertSame;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.nio.charset.StandardCharsets;

import org.junit.Test;

/** v1.38: the watch page asked for with pp=eAFgAQ comes with muteOnStart, renamed natively with the ad keys. */
public class V138Test {
    private static final String[] AD = {"adPlacements", "playerAds", "adSlots", "adBreakHeartbeatParams"};

    @Test
    public void muteOnStartJoinsTheKeysOnlyWhenAskedWithPp() {
        assertSame(AD, Logic.watchRenameKeys(AD, false));
        String[] k = Logic.watchRenameKeys(AD, true);
        assertEquals(AD.length + 1, k.length);
        assertEquals("muteOnStart", k[AD.length]);
        assertArrayEquals(k, Logic.watchRenameKeys(k, true));   // never twice
        assertEquals("noAdParams", Logic.NOAD_RULE_KEY);
    }

    @Test
    public void streamRenamesMuteOnStartInEveryForm() throws Exception {
        String html = "<script>var ytInitialPlayerResponse = {\"playerConfig\":{\"audioConfig\":{\"muteOnStart\":true,\"loudnessDb\":1}},"
                + "\"adSlots\":[]};</script><script>x='{\\x22audioConfig\\x22:{\\x22muteOnStart\\x22:true}}';"
                + "y=\"{\\\"muteOnStart\\\":true}\";</script>";
        KeyRenameStream s = new KeyRenameStream(new ByteArrayInputStream(html.getBytes(StandardCharsets.UTF_8)),
                Logic.watchRenameKeys(AD, true));
        ByteArrayOutputStream o = new ByteArrayOutputStream();
        byte[] b = new byte[7];
        int n;
        while ((n = s.read(b)) > 0) o.write(b, 0, n);
        String out = o.toString("UTF-8");
        assertEquals(html.replace("muteOnStart", "muteOnStart_ytl").replace("adSlots", "adSlots_ytl"), out);
        assertEquals(4, s.renamed());
    }
}
