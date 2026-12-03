package com.google.android.youtube.pro;

import static org.junit.Assert.*;
import org.junit.Test;

public class V131Test {
    @Test public void networkLoadErrors() {
        for (int c : new int[]{-1, -2, -6, -7, -8, -9, -11, -15}) assertTrue(Logic.isNetworkLoadError(c));
        for (int c : new int[]{0, -3, -10, -12, -14, -13}) assertFalse(Logic.isNetworkLoadError(c));
    }
    @Test public void serverLoadErrors() {
        for (int c : new int[]{429, 500, 502, 503, 504}) assertTrue(Logic.isServerLoadError(c));
        for (int c : new int[]{200, 301, 400, 403, 404, 410, 501}) assertFalse(Logic.isServerLoadError(c));
    }
}
