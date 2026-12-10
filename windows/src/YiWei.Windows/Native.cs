using System.Runtime.InteropServices;
using Windows.Media;

namespace YiWei.Windows;

internal static partial class Native
{
    // ---- keep the PC awake while playing (the counterpart of Android's partial wake lock) ----
    [Flags]
    private enum ExecState : uint { Continuous = 0x80000000, SystemRequired = 0x00000001 }

    [LibraryImport("kernel32.dll")]
    private static partial uint SetThreadExecutionState(ExecState flags);

    /// <summary>On: the system does not go to sleep (the display may still turn off). Call from the UI thread.</summary>
    public static void KeepAwake(bool on) =>
        SetThreadExecutionState(on ? ExecState.Continuous | ExecState.SystemRequired : ExecState.Continuous);

    // ---- dark / light title bar following the page ----
    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void DarkTitleBar(IntPtr hwnd, bool dark)
    {
        if (hwnd == IntPtr.Zero) return;
        int v = dark ? 1 : 0;
        // 20 = DWMWA_USE_IMMERSIVE_DARK_MODE (Windows 10 20H1+); 19 on older builds
        if (DwmSetWindowAttribute(hwnd, 20, ref v, sizeof(int)) != 0) DwmSetWindowAttribute(hwnd, 19, ref v, sizeof(int));
    }

    // ---- keep the window on a monitor that exists (win-v1.0.2) ----
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    /// <summary>Work areas (screen minus taskbar) of every monitor now, in physical pixels.</summary>
    public static List<YiWei.Core.PixelRect> WorkAreas()
    {
        var list = new List<YiWei.Core.PixelRect>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m, _, _, _) =>
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(m, ref mi)) list.Add(new YiWei.Core.PixelRect(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>Move / shrink the window onto a monitor when its title bar is off every screen. True when it moved.</summary>
    public static bool KeepOnScreen(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var r)) return false;
        var fit = YiWei.Core.MonitorFit.Fit(new YiWei.Core.PixelRect(r.Left, r.Top, r.Right, r.Bottom), WorkAreas());
        if (fit is not { } f) return false;
        const uint NoZOrder = 0x0004, NoActivate = 0x0010;
        SetWindowPos(hwnd, IntPtr.Zero, f.Left, f.Top, f.Width, f.Height, NoZOrder | NoActivate);
        return true;
    }

    // ---- Windows media controls (SMTC) for a desktop window ----
    [DllImport("combase.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string sourceString, int length, out IntPtr hstring);

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern int WindowsDeleteString(IntPtr hstring);

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern int RoGetActivationFactory(IntPtr activatableClassId, ref Guid iid, out IntPtr factory);

    private static readonly Guid IidSmtcInterop = new("ddb0472d-c911-4a1f-86d9-dc3d71a95f5a");
    private static readonly Guid IidSmtc = new("99fa3ff4-1742-42a6-902e-087d41f965ec");

    /// <summary>
    /// SystemMediaTransportControls for this window via ISystemMediaTransportControlsInterop::GetForWindow
    /// (vtable slot 6: IUnknown 3 + IInspectable 3). Desktop apps have no GetForCurrentView.
    /// </summary>
    public static unsafe SystemMediaTransportControls SmtcForWindow(IntPtr hwnd)
    {
        const string cls = "Windows.Media.SystemMediaTransportControls";
        Marshal.ThrowExceptionForHR(WindowsCreateString(cls, cls.Length, out var hs));
        IntPtr factory = IntPtr.Zero;
        try
        {
            var iidInterop = IidSmtcInterop;
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(hs, ref iidInterop, out factory));
            var vtbl = *(IntPtr**)factory;
            var getForWindow = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, Guid*, IntPtr*, int>)vtbl[6];
            var iid = IidSmtc;
            IntPtr p;
            Marshal.ThrowExceptionForHR(getForWindow(factory, hwnd, &iid, &p));
            try { return SystemMediaTransportControls.FromAbi(p); }
            finally { Marshal.Release(p); }
        }
        finally
        {
            if (factory != IntPtr.Zero) Marshal.Release(factory);
            WindowsDeleteString(hs);
        }
    }
}
