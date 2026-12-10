namespace YiWei.Windows;

/// <summary>Where the app keeps its files: %LocalAppData%\YiWei (or --data-dir for the CI smoke run).</summary>
internal static class Paths
{
    public static string Root { get; private set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YiWei");

    public static void Override(string dir) => Root = Path.GetFullPath(dir);

    public static string SettingsFile => Path.Combine(Root, "settings.json");
    public static string WebData => Path.Combine(Root, "WebView2");
    public static string Logs => Path.Combine(Root, "logs");
    public static string RulesCache => Path.Combine(Root, "rules.json");
    public static string Updates => Path.Combine(Root, "updates");

    /// <summary>The running exe (single-file publish: the exe itself, not a temp extraction folder).</summary>
    public static string Exe => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "YiWei.exe");
}

/// <summary>
/// Local diagnostics log (no network): logs\diag.log, kept to about 1 MB, the older half dropped. Callers only queue the
/// line; one background thread writes, so a page message or a start-up step never waits for the disk (win-v1.0.1).
/// </summary>
internal static class Diag
{
    private static readonly object Gate = new();
    private static readonly System.Collections.Concurrent.BlockingCollection<string> Queue = new(new System.Collections.Concurrent.ConcurrentQueue<string>(), 2000);
    private static Thread? writer;
    private static int pending;

    public static string File => Path.Combine(Paths.Logs, "diag.log");

    public static void Log(string tag, string msg)
    {
        var line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [" + Clip(tag, 40) + "] " + Clip(msg, 600).Replace('\n', ' ') + Environment.NewLine;
        EnsureWriter();
        if (Queue.TryAdd(line)) Interlocked.Increment(ref pending);   // full (2000 waiting lines): drop rather than block
    }

    /// <summary>Write what is queued now (on exit; at most about a second).</summary>
    public static void Flush()
    {
        var until = DateTime.UtcNow.AddSeconds(1);
        while (Volatile.Read(ref pending) > 0 && DateTime.UtcNow < until) Thread.Sleep(20);
    }

    private static void EnsureWriter()
    {
        if (writer != null) return;
        lock (Gate)
        {
            if (writer != null) return;
            writer = new Thread(Run) { IsBackground = true, Name = "diag-log", Priority = ThreadPriority.BelowNormal };
            writer.Start();
        }
    }

    private static void Run()
    {
        foreach (var first in Queue.GetConsumingEnumerable())
        {
            var batch = new System.Text.StringBuilder(first);
            int n = 1;
            while (batch.Length < 64_000 && Queue.TryTake(out var more)) { batch.Append(more); n++; }
            lock (Gate) Write(batch.ToString());
            Interlocked.Add(ref pending, -n);
        }
    }

    private static void Write(string text)
    {
        try
        {
            Directory.CreateDirectory(Paths.Logs);
            var f = new FileInfo(File);
            if (f.Exists && f.Length > 1_000_000)
            {
                var lines = System.IO.File.ReadAllLines(File);
                System.IO.File.WriteAllLines(File, lines.Skip(lines.Length / 2));
            }
            System.IO.File.AppendAllText(File, text);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static int Lines()
    {
        try { return System.IO.File.Exists(File) ? System.IO.File.ReadLines(File).Count() : 0; }
        catch (IOException) { return -1; }
        catch (UnauthorizedAccessException) { return -1; }
    }

    private static string Clip(string? s, int n) => s == null ? "" : s.Length > n ? s[..n] : s;
}
