using System.Diagnostics;
using YiWei.Core;

namespace YiWei.Windows;

/// <summary>The app's start-up stopwatch: milliseconds since Windows started the process.</summary>
internal static class Boot
{
    private static readonly DateTime ProcessStart = ReadStart();
    public static readonly StartupTiming Timing = new();
    public static DateTime StartedAt => ProcessStart;
    private static bool logged;

    private static DateTime ReadStart()
    {
        try { using var p = Process.GetCurrentProcess(); return p.StartTime; }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { return DateTime.Now; }
    }

    public static void Mark(string name) => Timing.Mark(name, (DateTime.Now - ProcessStart).TotalMilliseconds);

    /// <summary>Mark at a moment given as Unix milliseconds (the page's performance.timeOrigin + an entry's startTime).</summary>
    public static void MarkAtEpoch(string name, double unixMs) =>
        Timing.Mark(name, unixMs - new DateTimeOffset(ProcessStart).ToUnixTimeMilliseconds());

    /// <summary>Once, when the first page's main content has been painted (or could not be measured): one line in the local diagnostics log.</summary>
    public static void LogOnce()
    {
        if (logged) return;
        logged = true;
        Diag.Log("startup", "app " + App.Version + ": " + Timing.Summary());
    }
}
