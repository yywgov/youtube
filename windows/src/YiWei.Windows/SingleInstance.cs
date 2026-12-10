using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using YiWei.Core;

namespace YiWei.Windows;

/// <summary>
/// One window (win-v1.0.2): a second start of the exe hands its YouTube link to the running app over a named pipe
/// (only this Windows user can connect: PipeOptions.CurrentUserOnly) and quits; the running app comes to the front
/// and opens the link. The 1.0.0 / 1.0.1 "show" event is still answered, so an older exe started by hand also just
/// brings this window to the front.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\YiWei.Windows.Single";
    private const string LegacyShowEvent = @"Local\YiWei.Windows.Show";
    private readonly Mutex mutex;
    private EventWaitHandle? legacy;
    private volatile bool disposed;

    /// <summary>Pipe name for this user and session (pipe names are machine-wide).</summary>
    private static readonly string PipeName = "YiWei.Windows." + Hash(Environment.UserDomainName + "\\" + Environment.UserName + "#" + System.Diagnostics.Process.GetCurrentProcess().SessionId);

    public bool IsFirst { get; }

    /// <param name="waitForOld">after an update / a recovery restart the old process may still be closing: wait up to 15 s</param>
    public SingleInstance(bool waitForOld)
    {
        mutex = new Mutex(true, MutexName, out bool first);
        if (!first && waitForOld)
        {
            try { first = mutex.WaitOne(TimeSpan.FromSeconds(15)); } catch (AbandonedMutexException) { first = true; }
        }
        IsFirst = first;
    }

    /// <summary>Second start: give the running app the link (or just "show"). Falls back to the 1.0.x event.</summary>
    public static void HandOver(string? url)
    {
        try
        {
            using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            c.Connect(2000);
            var bytes = Encoding.UTF8.GetBytes(InstanceMessage.Encode(url) + "\n");
            c.Write(bytes, 0, bytes.Length);
            c.Flush();
            return;
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { }
        try { EventWaitHandle.OpenExisting(LegacyShowEvent).Set(); } catch (Exception e) when (e is WaitHandleCannotBeOpenedException or UnauthorizedAccessException) { }
    }

    /// <summary>First instance: listen for later starts. <paramref name="onMessage"/> runs on a background thread with the address to open (or null).</summary>
    public void Listen(Action<string?> onMessage)
    {
        var t = new Thread(() =>
        {
            while (!disposed)
            {
                try
                {
                    using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly);
                    server.WaitForConnection();
                    var buf = new byte[4200];
                    int n = 0, r;
                    while (n < buf.Length && (r = server.Read(buf, n, buf.Length - n)) > 0)
                    {
                        n += r;
                        if (Array.IndexOf(buf, (byte)'\n', 0, n) >= 0) break;
                    }
                    var line = Encoding.UTF8.GetString(buf, 0, n).Split('\n')[0].TrimEnd('\r');
                    onMessage(InstanceMessage.Decode(line));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException)
                {
                    Diag.Log("instance", e.Message);
                    Thread.Sleep(500);
                }
            }
        }) { IsBackground = true, Name = "single-instance" };
        t.Start();

        try
        {
            legacy = new EventWaitHandle(false, EventResetMode.AutoReset, LegacyShowEvent);
            var l = new Thread(() =>
            {
                while (!disposed && legacy.WaitOne()) onMessage(null);
            }) { IsBackground = true, Name = "show-signal" };
            l.Start();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException) { Diag.Log("instance", e.Message); }
    }

    public void Dispose()
    {
        disposed = true;
        try { mutex.ReleaseMutex(); } catch (ApplicationException) { }
    }

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..16];
}
