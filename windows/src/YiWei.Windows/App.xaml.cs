using System.Diagnostics;
using System.Reflection;
using System.Windows;
using YiWei.Core;

namespace YiWei.Windows;

public partial class App : Application
{
    public static string Version { get; } =
        (Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0").Split('+')[0];

    private SingleInstance? single;

    /// <summary>Started by <see cref="Restart"/> (the app recovered from a crashed browser process) and when.</summary>
    public static bool StartedByRestart { get; private set; }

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
            else if (args[i] == "--tour") SmokeRun.TourWanted = true;
            else if (args[i] == "--restart") StartedByRestart = true;
            else url ??= InstanceMessage.FromArgument(args[i]);
        }

        // every exception that would otherwise vanish goes to the local log (win-v1.0.2)
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => { Diag.Log("crash", "fatal: " + ex.ExceptionObject); Diag.Flush(); };
        TaskScheduler.UnobservedTaskException += (_, ex) => { Diag.Log("task", ex.Exception.ToString()); ex.SetObserved(); };

        if (smoke == null)
        {
            // one window: a second start brings the first to the front and hands it its YouTube link
            single = new SingleInstance(args.Contains("--updated") || StartedByRestart);
            if (!single.IsFirst)
            {
                SingleInstance.HandOver(url);
                Shutdown();
                return;
            }
            single.Listen(link => Dispatcher.BeginInvoke(() =>
            {
                if (MainWindow is not MainWindow w) return;
                w.ShowFromOtherInstance();
                if (link != null) w.OpenLink(link);
            }));
            Updater.Cleanup();
        }

        // Edge's browser process starts now, while WPF builds and draws the window (it used to start after the window)
        WebEnv.Start();

        DispatcherUnhandledException += (_, ex) =>
        {
            Diag.Log("crash", ex.Exception.ToString());
            smoke?.Done(1, "unhandled: " + ex.Exception.GetType().Name + ": " + ex.Exception.Message);
            ex.Handled = smoke == null;   // keep running; the smoke run reports and exits
        };
        var settings = Settings.Load(Paths.SettingsFile);
        var w = new MainWindow(settings, url, smoke);
        MainWindow = w;
        w.Show();
    }

    /// <summary>The browser process died: start the app again on <paramref name="url"/> (it waits for this one to close) and quit.</summary>
    public static void Restart(string? url)
    {
        try
        {
            var psi = new ProcessStartInfo(Paths.Exe) { UseShellExecute = false };
            psi.ArgumentList.Add("--restart");
            if (url != null) psi.ArgumentList.Add(url);
            Process.Start(psi);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Diag.Log("restart", e.Message); return; }
        Current.Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        single?.Dispose();
        Diag.Flush();
        base.OnExit(e);
    }

    public static void OpenExternal(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Diag.Log("open", e.Message); }
    }
}
