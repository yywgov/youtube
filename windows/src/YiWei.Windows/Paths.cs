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

/// <summary>Local diagnostics log (no network): logs\diag.log, kept to about 1 MB, the older half dropped.</summary>
internal static class Diag
{
    private static readonly object Gate = new();

    public static string File => Path.Combine(Paths.Logs, "diag.log");

    public static void Log(string tag, string msg)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Paths.Logs);
                var f = new FileInfo(File);
                if (f.Exists && f.Length > 1_000_000)
                {
                    var lines = System.IO.File.ReadAllLines(File);
                    System.IO.File.WriteAllLines(File, lines.Skip(lines.Length / 2));
                }
                var line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [" + Clip(tag, 40) + "] " + Clip(msg, 600).Replace('\n', ' ') + Environment.NewLine;
                System.IO.File.AppendAllText(File, line);
            }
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
