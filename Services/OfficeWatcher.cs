using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Threading;

namespace SmartTeachPPT.Services;

/// <summary>一个被识别出来的 Office 放映窗口。</summary>
internal sealed class OfficeWindow
{
    public IntPtr Hwnd;
    public string Process = "";
    public string Class = "";
    public string AppName = "";
    public Native.RECT Monitor;      // 窗口所在显示器的物理矩形
    public bool FullScreen;
}

/// <summary>
/// 盯着前台窗口：是不是 PowerPoint / WPS 演示 / Word / Excel 的放映或全屏，
/// 进了就报 <see cref="Entered"/>，出去了报 <see cref="Left"/>。
/// </summary>
internal sealed class OfficeWatcher : IDisposable
{
    private static readonly HashSet<string> PowerPoint = new(StringComparer.OrdinalIgnoreCase) { "powerpnt" };
    private static readonly HashSet<string> Wps = new(StringComparer.OrdinalIgnoreCase) { "wpp", "wps", "et", "wpspdf", "kwpp" };
    private static readonly HashSet<string> Other = new(StringComparer.OrdinalIgnoreCase)
    {
        "winword", "excel", "acrord32", "acrobat", "foxitpdfreader", "foxitreader", "sumatrapdf", "pdfreader"
    };

    private readonly DispatcherTimer _timer;
    private readonly StpptSettings _settings;
    private OfficeWindow? _current;

    public event Action<OfficeWindow>? Entered;
    public event Action? Left;

    public OfficeWindow? Current => _current;

    /// <summary>排查用：每秒把前台窗口的情况写出去一行。</summary>
    public Action<string>? Trace;
    private DateTime _lastTrace = DateTime.MinValue;

    private string Dump(IntPtr hwnd)
    {
        try
        {
            var proc = Native.ProcessOf(hwnd);
            var cls = Native.ClassOf(hwnd);
            Native.TryGetRect(hwnd, out var r);
            var full = Native.IsFullScreen(hwnd, out var mon);
            _lastTrace = DateTime.Now;
            return $"{DateTime.Now:HH:mm:ss} fg={proc} cls={cls} rect={r.Left},{r.Top},{r.Right - r.Left}x{r.Bottom - r.Top} " +
                   $"mon={mon.Left},{mon.Top},{mon.Right - mon.Left}x{mon.Bottom - mon.Top} full={full} showOnly={_settings.ShowModeOnly}";
        }
        catch (Exception ex) { return "dump fail " + ex.Message; }
    }

    public OfficeWatcher(StpptSettings settings)
    {
        _settings = settings;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _timer.Tick += (_, _) => Poll();
    }

    public void Start() => _timer.Start();
    public void Stop() => _timer.Stop();

    public void Dispose()
    {
        Stop();
        _current = null;
    }

    private delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumProc cb, IntPtr lParam);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    private void Poll()
    {
        OfficeWindow? found = null;
        try
        {
            var hwnd = Native.GetForegroundWindow();
            if (hwnd != IntPtr.Zero)
            {
                Trace?.Invoke(Dump(hwnd));
                found = Classify(hwnd);
            }
            // 放映窗口不一定在前台（被工具栏/别的窗口盖住时也是），再按 Z 序扫一遍全屏窗口
            if (found is null) found = ScanFullScreen();
        }
        catch { }

        if (found is null)
        {
            if (_current is not null)
            {
                _current = null;
                Left?.Invoke();
            }
            return;
        }

        if (_current is not null && _current.Hwnd == found.Hwnd) return;   // 同一个窗口，别反复接管
        _current = found;
        Entered?.Invoke(found);
    }

    private OfficeWindow? ScanFullScreen()
    {
        OfficeWindow? hit = null;
        var seen = new System.Text.StringBuilder();
        try
        {
            EnumWindows((h, _) =>
            {
                if (!IsWindowVisible(h)) return true;
                var w = Classify(h);
                if (w is null)
                {
                    if (seen.Length < 600) seen.Append(Native.ProcessOf(h) + "/" + Native.ClassOf(h) + "; ");
                    return true;
                }
                hit = w;
                return false;   // 找到跟最上层那个
            }, IntPtr.Zero);
        }
        catch { }
        if (hit is null && seen.Length > 0)
            Trace?.Invoke($"{DateTime.Now:HH:mm:ss} scan miss -> {seen}");
        return hit;
    }

    private OfficeWindow? Classify(IntPtr hwnd)
    {
        var proc = Native.ProcessOf(hwnd);
        if (string.IsNullOrEmpty(proc)) return null;

        // 自己（STP）和 STPPT 自己的窗口一律跳过
        var self = Process.GetCurrentProcess().ProcessName.ToLowerInvariant();
        if (proc == self) return null;

        var cls = Native.ClassOf(hwnd);

        var known = PowerPoint.Contains(proc) || Wps.Contains(proc) || Other.Contains(proc);
        if (!known) return null;

        if (PowerPoint.Contains(proc) && !_settings.WatchPowerPoint) return null;
        if (Wps.Contains(proc) && !_settings.WatchWps) return null;
        if (Other.Contains(proc) && !_settings.WatchOtherOffice) return null;

        var full = Native.IsFullScreen(hwnd, out var monitor);
        // PowerPoint 放映窗口类名固定是 screenClass；WPS 各版本不一样，就用「铺满整块屏」判断
        var isShow = cls.Equals("screenClass", StringComparison.OrdinalIgnoreCase)
                  || cls.Contains("Show", StringComparison.OrdinalIgnoreCase)
                  || full;

        if (_settings.ShowModeOnly && !isShow) return null;
        if (!full) return null;   // 编辑窗口不盖，免得挡住功能区

        return new OfficeWindow
        {
            Hwnd = hwnd,
            Process = proc,
            Class = cls,
            AppName = DisplayName(proc),
            FullScreen = full,
            Monitor = monitor
        };
    }

    private static string DisplayName(string proc) => proc switch
    {
        "powerpnt" => "PowerPoint",
        "wpp" or "kwpp" => "WPS 演示",
        "wps" => "WPS 文字",
        "et" => "WPS 表格",
        "winword" => "Word",
        "excel" => "Excel",
        "wpspdf" => "WPS PDF",
        _ => "Office"
    };
}
