package com.google.android.youtube.pro;

import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import org.junit.Test;

/** v1.29: a sign-out the user asked for is told apart from a login lost by itself. */
public class V129Test {

    @Test public void signOutPages() {
        assertTrue(Logic.isSignOutUrl("https://m.youtube.com/logout"));
        assertTrue(Logic.isSignOutUrl("https://www.youtube.com/logout?continue=x"));
        assertTrue(Logic.isSignOutUrl("https://accounts.google.com/Logout?service=youtube"));
        assertFalse(Logic.isSignOutUrl("https://m.youtube.com/watch?v=logout12345"));
        assertFalse(Logic.isSignOutUrl("https://m.youtube.com/results?search_query=logout"));
        assertFalse(Logic.isSignOutUrl("https://m.youtube.com/@logout"));
        assertFalse(Logic.isSignOutUrl("https://accounts.google.com/ServiceLogin?service=youtube"));
        assertFalse(Logic.isSignOutUrl("https://evil.example/logout"));
        assertFalse(Logic.isSignOutUrl(null));
    }
}
