using System.Diagnostics;
using System.Reflection;
using System.Windows;
using YiWei.Core;

namespace YiWei.Windows;

public partial class App : Application
{
    public static string Version { get; } =
        (Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0").Split('+')[0];

    private Mutex? single;
    private EventWaitHandle? showSignal;

    protected override void OnStartup(StartupEventArgs e)
    {
        Boot.Mark("main");
        base.OnStartup(e);
        var args = e.Args.ToList();
        SmokeRun? smoke = null;
        string? url = null;
        for (int i = 0; i < args.Count; i++)
        {
            if (args[i] == "--data-dir" && i + 1 < args.Count) Paths.Override(args[++i]);
            else if (args[i] == "--smoke" && i + 1 < args.Count) smoke = new SmokeRun(args[++i]);
            else if (args[i].StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = YouTubeUrls.ToMobile(args[i]) ?? (Uri.TryCreate(args[i], UriKind.Absolute, out var u) && YouTubeUrls.IsYouTubeHost(u.Host) ? args[i] : null);
        }

        if (smoke == null)
        {
            // one window: a second start brings the first to the front (after an update the old one is still closing)
            single = new Mutex(true, @"Local\YiWei.Windows.Single", out bool first);
            if (!first && args.Contains("--updated"))
            {
                try { first = single.WaitOne(TimeSpan.FromSeconds(15)); } catch (AbandonedMutexException) { first = true; }
            }
            if (!first)
            {
                try { EventWaitHandle.OpenExisting(@"Local\YiWei.Windows.Show").Set(); } catch (WaitHandleCannotBeOpenedException) { }
                Shutdown();
                return;
            }
            showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\YiWei.Windows.Show");
            var t = new Thread(() =>
            {
                while (showSignal.WaitOne())
                    Dispatcher.BeginInvoke(() => (MainWindow as MainWindow)?.ShowFromOtherInstance());
            }) { IsBackground = true, Name = "show-signal" };
            t.Start();
            Updater.Cleanup();
        }

        // Edge's browser process starts now, while WPF builds and draws the window (it used to start after the window)
        WebEnv.Start();

        DispatcherUnhandledException += (_, ex) =>
        {
            Diag.Log("crash", ex.Exception.ToString());
            smoke?.Done(1, "unhandled: " + ex.Exception.Message);
            ex.Handled = smoke == null;   // keep running; the smoke run reports and exits
        };
        var settings = Settings.Load(Paths.SettingsFile);
        var w = new MainWindow(settings, url, smoke);
        MainWindow = w;
        w.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { single?.ReleaseMutex(); } catch (ApplicationException) { }
        Diag.Flush();
        base.OnExit(e);
    }

    public static void OpenExternal(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Diag.Log("open", e.Message); }
    }
}
