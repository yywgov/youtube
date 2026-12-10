using System.Windows;
using System.Windows.Media;
using System.Windows.Shell;
using Windows.Media;
using Windows.Storage.Streams;
using WMedia = System.Windows.Media;

namespace YiWei.Windows;

/// <summary>
/// Windows counterpart of Android's MediaSession + notification (PlaybackService):
///  - the Windows media flyout / keyboard media keys / Bluetooth headset keys through SMTC (works while minimized)
///  - play / previous / next buttons on the taskbar thumbnail
///  - the PC stays awake while a video plays (setting 「播放时不让电脑睡眠」); the screen may still turn off
/// Commands go back to the page as ytl.play() / pause() / next() / prev(), like Android's notification buttons.
/// </summary>
internal sealed class MediaControls
{
    private readonly Window win;
    private readonly Action<string> command;
    private readonly Func<bool> keepAwakeWanted;
    private SystemMediaTransportControls? smtc;
    private ThumbButtonInfo? playBtn;
    private bool playing, awake;
    private string lastArt = "";
    private bool initDone;
    private (string title, string artist, string art, long durMs)? pendingMeta;
    private (string state, long posMs)? pendingState;

    public string Status { get; private set; } = "未初始化";

    public MediaControls(Window win, Action<string> command, Func<bool> keepAwakeWanted)
    {
        this.win = win;
        this.command = command;
        this.keepAwakeWanted = keepAwakeWanted;
    }

    public void Init(IntPtr hwnd)
    {
        if (initDone) return;
        try
        {
            smtc = Native.SmtcForWindow(hwnd);
            smtc.IsEnabled = true;
            smtc.IsPlayEnabled = true;
            smtc.IsPauseEnabled = true;
            smtc.IsNextEnabled = true;
            smtc.IsPreviousEnabled = true;
            smtc.IsStopEnabled = false;
            smtc.PlaybackStatus = MediaPlaybackStatus.Closed;
            smtc.ButtonPressed += (_, e) =>
            {
                var c = e.Button switch
                {
                    SystemMediaTransportControlsButton.Play => "play",
                    SystemMediaTransportControlsButton.Pause => "pause",
                    SystemMediaTransportControlsButton.Next => "next",
                    SystemMediaTransportControlsButton.Previous => "prev",
                    _ => null
                };
                if (c != null) win.Dispatcher.BeginInvoke(() => command(c));
            };
            Status = "已接入系统媒体控制";
        }
        catch (Exception e)
        {
            smtc = null;
            Status = "系统媒体控制不可用（" + e.GetType().Name + "）";
            Diag.Log("smtc", e.ToString());
        }
        SetupThumbButtons();
        initDone = true;
        // what the page reported before the controls existed (they are set up after the first page, win-v1.0.1)
        if (pendingMeta is { } m) Meta(m.title, m.artist, m.art, m.durMs);
        if (pendingState is { } st) State(st.state, st.posMs);
        pendingMeta = null;
        pendingState = null;
    }

    private void SetupThumbButtons()
    {
        var info = new TaskbarItemInfo();
        var prev = Thumb("上一个", "M2,2 L4,2 L4,14 L2,14 Z M14,2 L14,14 L5,8 Z", "prev");
        playBtn = Thumb("播放", PlayIcon, "toggle");
        var next = Thumb("下一个", "M2,2 L11,8 L2,14 Z M12,2 L14,2 L14,14 L12,14 Z", "next");
        info.ThumbButtonInfos.Add(prev);
        info.ThumbButtonInfos.Add(playBtn);
        info.ThumbButtonInfos.Add(next);
        win.TaskbarItemInfo = info;
    }

    private const string PlayIcon = "M3,2 L14,8 L3,14 Z";
    private const string PauseIcon = "M3,2 L7,2 L7,14 L3,14 Z M9,2 L13,2 L13,14 L9,14 Z";

    private ThumbButtonInfo Thumb(string tip, string path, string cmd)
    {
        var b = new ThumbButtonInfo { Description = tip, ImageSource = Icon(path), DismissWhenClicked = false };
        b.Click += (_, _) => command(cmd == "toggle" ? (playing ? "pause" : "play") : cmd);
        return b;
    }

    private static DrawingImage Icon(string path)
    {
        var g = new GeometryDrawing(WMedia.Brushes.White, null, Geometry.Parse(path));
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(WMedia.Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
        group.Children.Add(g);
        var img = new DrawingImage(group);
        img.Freeze();
        return img;
    }

    /// <summary>mediaMeta from the page: title, channel, picture (https://i.ytimg.com/...), length.</summary>
    public void Meta(string title, string artist, string art, long durMs)
    {
        if (!initDone) { pendingMeta = (title, artist, art, durMs); return; }
        if (smtc == null) return;
        try
        {
            var du = smtc.DisplayUpdater;
            du.Type = MediaPlaybackType.Video;
            du.VideoProperties.Title = Clip(title, 200);
            du.VideoProperties.Subtitle = Clip(artist, 120);
            if (art != lastArt)
            {
                lastArt = art;
                du.Thumbnail = Uri.TryCreate(art, UriKind.Absolute, out var u) && u.Scheme == "https" && u.Host.EndsWith("ytimg.com", StringComparison.OrdinalIgnoreCase)
                    ? RandomAccessStreamReference.CreateFromUri(u) : null;
            }
            du.Update();
            if (durMs > 0)
            {
                var tl = new SystemMediaTransportControlsTimelineProperties
                {
                    StartTime = TimeSpan.Zero,
                    MinSeekTime = TimeSpan.Zero,
                    EndTime = TimeSpan.FromMilliseconds(durMs),
                    MaxSeekTime = TimeSpan.FromMilliseconds(durMs),
                    Position = TimeSpan.Zero
                };
                smtc.UpdateTimelineProperties(tl);
            }
        }
        catch (Exception e) { Diag.Log("smtc", "meta: " + e.Message); }
    }

    /// <summary>mediaState from the page: playing | paused | buffering.</summary>
    public void State(string state, long posMs)
    {
        playing = state is "playing" or "buffering";
        if (!initDone) pendingState = (state, posMs);
        if (playBtn != null)
        {
            playBtn.Description = playing ? "暂停" : "播放";
            playBtn.ImageSource = Icon(playing ? PauseIcon : PlayIcon);
        }
        Awake(playing && keepAwakeWanted());
        if (smtc == null) return;
        try
        {
            smtc.PlaybackStatus = state switch
            {
                "playing" => MediaPlaybackStatus.Playing,
                "buffering" => MediaPlaybackStatus.Changing,
                _ => MediaPlaybackStatus.Paused
            };
        }
        catch (Exception e) { Diag.Log("smtc", "state: " + e.Message); }
    }

    /// <summary>The setting changed: apply to the current playback at once.</summary>
    public void KeepAwakeChanged() => Awake(playing && keepAwakeWanted());

    private void Awake(bool on)
    {
        if (on == awake) return;
        awake = on;
        Native.KeepAwake(on);
    }

    public void Close()
    {
        Awake(false);
        try { if (smtc != null) smtc.PlaybackStatus = MediaPlaybackStatus.Closed; } catch (Exception) { }
    }

    private static string Clip(string? s, int n) => s == null ? "" : s.Length > n ? s[..n] : s;
}
