package com.google.android.youtube.pro;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import org.junit.Test;

/** v1.37: the native watch-page fetch asks for the ad-free player (pp=) so the page's player response has no ad slots. */
public class V137Test {

    @Test
    public void watchUrlGetsThePlayerParams() {
        String p = Logic.NOAD_PARAMS;
        assertEquals("https://m.youtube.com/watch?v=dQw4w9WgXcQ&pp=" + p,
                Logic.watchFetchUrl("https://m.youtube.com/watch?v=dQw4w9WgXcQ", p));
        // an existing pp (search attribution) is replaced, everything else kept in order
        assertEquals("https://m.youtube.com/watch?v=abc&list=RDabc&t=42&pp=" + p,
                Logic.watchFetchUrl("https://m.youtube.com/watch?v=abc&pp=ygUFaGVsbG8%3D&list=RDabc&t=42", p));
        assertEquals("https://www.youtube.com/watch?v=abc&pp=" + p + "#c",
                Logic.watchFetchUrl("https://www.youtube.com/watch?v=abc#c", p));
        assertEquals("https://youtube.com/watch?pp=" + p, Logic.watchFetchUrl("https://youtube.com/watch", p));
    }

    @Test
    public void otherUrlsAndOffAreUntouched() {
        String p = Logic.NOAD_PARAMS;
        for (String u : new String[]{"https://m.youtube.com/", "https://m.youtube.com/results?search_query=x",
                "https://m.youtube.com/live/abc", "https://m.youtube.com/watchlater", "http://m.youtube.com/watch?v=a",
                "https://evil.com/watch?v=a", "https://m.youtube.com.evil.com/watch?v=a"}) {
            assertEquals(u, Logic.watchFetchUrl(u, p));
        }
        assertEquals("https://m.youtube.com/watch?v=a&pp=x", Logic.watchFetchUrl("https://m.youtube.com/watch?v=a&pp=x", ""));
        assertEquals("https://m.youtube.com/watch?v=a", Logic.watchFetchUrl("https://m.youtube.com/watch?v=a", "bad&value"));
        assertEquals(null, Logic.watchFetchUrl(null, p));
    }

    @Test
    public void remoteValueCheck() {
        assertTrue(Logic.validPlayerParams(""));
        assertTrue(Logic.validPlayerParams(Logic.NOAD_PARAMS));
        assertTrue(Logic.validPlayerParams("eAFgAQ"));
        assertFalse(Logic.validPlayerParams(null));
        assertFalse(Logic.validPlayerParams("a b"));
        assertFalse(Logic.validPlayerParams("a\"}"));
        assertFalse(Logic.validPlayerParams("x".repeat(41)));
    }
}
