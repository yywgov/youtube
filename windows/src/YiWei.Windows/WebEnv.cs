using Microsoft.Web.WebView2.Core;

namespace YiWei.Windows;

/// <summary>
/// The WebView2 environment (browser process) is started as the very first thing on start-up, before the window is
/// built, so Edge's processes come up while WPF creates and draws the window instead of after it (win-v1.0.1).
/// </summary>
internal static class WebEnv
{
    // keep playing when minimized or covered: no timer throttling / renderer backgrounding / occlusion
    // (the page also never sees itself hidden, shared script part 1); Chromium's own media-key handling is
    // off because this app drives the Windows media controls itself (the script replaces navigator.mediaSession)
    private const string Args = "--disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows " +
                                "--disable-features=CalculateNativeWinOcclusion,HardwareMediaKeyHandling,IntensiveWakeUpThrottling --autoplay-policy=no-user-gesture-required";

    /// <summary>The installed runtime's version, or null when there is no WebView2 runtime.</summary>
    public static string? Version { get; private set; }

    /// <summary>The environment being created; null when there is no runtime.</summary>
    public static Task<CoreWebView2Environment>? Pending { get; private set; }

    /// <summary>Start (or, after "重新检测", restart) creating the environment. Call on the UI thread.</summary>
    public static void Start()
    {
        try
        {
            Version = CoreWebView2Environment.GetAvailableBrowserVersionString();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Version = null;
            Pending = null;
            return;
        }
        if (string.IsNullOrEmpty(Version)) { Version = null; Pending = null; return; }
        Pending = Create();
    }

    /// <summary>Creating it failed: the next start (「重新检测」) tries again.</summary>
    public static void Reset() => Pending = null;

    private static async Task<CoreWebView2Environment> Create()
    {
        var env = await CoreWebView2Environment.CreateAsync(null, Paths.WebData, new CoreWebView2EnvironmentOptions(Args) { Language = "zh-CN" });
        Boot.Mark("env");
        return env;
    }
}
