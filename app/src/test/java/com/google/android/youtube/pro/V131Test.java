package com.google.android.youtube.pro;

import static org.junit.Assert.*;
import org.junit.Test;

public class V131Test {
    @Test public void networkLoadErrors() {
        for (int c : new int[]{-1, -2, -6, -7, -8, -11}) assertTrue(Logic.isNetworkLoadError(c));
        for (int c : new int[]{0, -3, -10, -12, -14}) assertFalse(Logic.isNetworkLoadError(c));
    }
}
