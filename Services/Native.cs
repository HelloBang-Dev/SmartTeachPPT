using System;
using System.Runtime.InteropServices;
using System.Text;

namespace SmartTeachPPT.Services;

/// <summary>STPPT 用到的 Win32：找前台窗口、判断是不是放映、量显示器、改窗口样式、转发翻页键。</summary>
internal static class Native
{
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;

    public const int WM_KEYDOWN = 0x0100;
    public const int WM_KEYUP = 0x0101;
    public const int VK_LEFT = 0x25;
    public const int VK_RIGHT = 0x27;
    public const int VK_NEXT = 0x22;
    public const int VK_PRIOR = 0x21;
    public const int VK_ESCAPE = 0x1B;
    public const int VK_F5 = 0x74;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr hWnd, StringBuilder name, int count);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);
    [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO info);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hWnd, int index, int value);
    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr SetActiveWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    public const uint MONITOR_DEFAULTTONEAREST = 2;

    public static string ClassOf(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        try { GetClassName(hwnd, sb, sb.Capacity); } catch { }
        return sb.ToString();
    }

    public static string ProcessOf(IntPtr hwnd)
    {
        try
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0) return "";
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            return (p.ProcessName ?? "").ToLowerInvariant();
        }
        catch { return ""; }
    }

    public static bool TryGetRect(IntPtr hwnd, out RECT rect)
    {
        rect = default;
        try { return GetWindowRect(hwnd, out rect) && rect.Right > rect.Left && rect.Bottom > rect.Top; }
        catch { return false; }
    }

    /// <summary>这个窗口是不是占满了一块显示器（放映 / 全屏）。</summary>
    public static bool IsFullScreen(IntPtr hwnd, out RECT monitor)
    {
        monitor = default;
        if (!TryGetRect(hwnd, out var r)) return false;
        var hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(hMon, ref info)) return false;
        monitor = info.rcMonitor;
        const int tol = 4;
        return Math.Abs(r.Left - monitor.Left) <= tol && Math.Abs(r.Top - monitor.Top) <= tol
            && Math.Abs(r.Right - monitor.Right) <= tol && Math.Abs(r.Bottom - monitor.Bottom) <= tol;
    }

    public static void MakeClickThrough(IntPtr hwnd, bool through)
    {
        try
        {
            var ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            ex = through ? (ex | WS_EX_TRANSPARENT) : (ex & ~WS_EX_TRANSPARENT);
            ex |= WS_EX_NOACTIVATE;          // 批注层永远不抢焦点：键盘翻页还在 Office 那边
            ex |= WS_EX_TOOLWINDOW;
            SetWindowLong(hwnd, GWL_EXSTYLE, ex);
        }
        catch { }
    }

    /// <summary>把翻页键发给放映窗口（我们盖在上面，点击不再落到 Office）。</summary>
    public static void SendKeyTo(IntPtr hwnd, int vk)
    {
        try
        {
            PostMessage(hwnd, WM_KEYDOWN, (IntPtr)vk, IntPtr.Zero);
            PostMessage(hwnd, WM_KEYUP, (IntPtr)vk, IntPtr.Zero);
        }
        catch { }
    }
}
