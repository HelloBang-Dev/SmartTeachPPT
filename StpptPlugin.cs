using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SmartTeachPen.Plugins;
using SmartTeachPPT.Overlay;
using SmartTeachPPT.Services;
using SmartTeachPPT.Toolbar;

namespace SmartTeachPPT;

/// <summary>
/// SmartTeachPPT（STPPT）：STP 原生插件。
/// 盯住 PowerPoint / WPS 演示 / 其他 Office 的放映窗口，在上面盖一块透明批注层，
/// 把 Office 自带的画笔换成 STP 批注，并给一条 Inkeys 式工具栏。
/// </summary>
public sealed class StpptPlugin : IStpPlugin, IStpUiPlugin, IStpSettingsPlugin
{
    private IStpHost? _host;
    private OfficeWatcher? _watcher;
    private EscHook? _hook;

    private OverlayWindow? _overlay;
    private ToolbarWindow? _toolbar;
    private OfficeWindow? _target;

    internal StpptSettings Settings { get; private set; } = new();
    internal bool HostIsDark => _host?.IsDark ?? false;
    internal string? ActiveApp => _target?.AppName;

    public string Name => "SmartTeachPPT";
    public string Title => "SmartTeachPPT";

    internal event Action? StateChanged;

    public void OnLoad(IStpHost host)
    {
        _host = host;
        try
        {
            Directory.CreateDirectory(host.DataDirectory);
            Settings = StpptSettings.Load(host.DataDirectory);
            File.WriteAllText(Path.Combine(host.DataDirectory, "loaded.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} 已加载 v1.0.0\n");   // 装好后自检用
        }
        catch (Exception ex)
        {
            host.Toast("SmartTeachPPT 读设置失败：" + ex.Message);
        }

        _watcher = new OfficeWatcher(Settings);
        if (Environment.GetEnvironmentVariable("STPPT_TRACE") == "1")
        {
            try
            {
                var logPath = Path.Combine(host.DataDirectory, "watch.log");
                _watcher.Trace = s => { try { File.AppendAllText(logPath, s + Environment.NewLine); } catch { } };
            }
            catch { }
        }
        _watcher.Entered += w => host.RunOnUi(() => AttachTo(w));
        _watcher.Left += () => host.RunOnUi(() => { if (Settings.DetachOnLeave) Detach(); });
        _watcher.Start();

        _hook = new EscHook(() => host.RunOnUi(() =>
        {
            if (_overlay is not null && Settings.EscToExit) Detach();
        }));
        _hook.Install();

        host.Toast("SmartTeachPPT 已就绪：放映 PPT / WPS 时自动接管批注");
    }

    public void OnUnload()
    {
        try { _hook?.Dispose(); } catch { }
        _hook = null;
        try { _watcher?.Dispose(); } catch { }
        _watcher = null;
        CloseUi();
        _host = null;
    }

    // ================= 插件界面 =================

    public FrameworkElement CreateView() => new SmartTeachPPT.Settings.SettingsView(this);

    public System.Collections.Generic.IReadOnlyList<IStpSettingsPage> SettingsPages
        => new IStpSettingsPage[] { new Page(this) };

    private sealed class Page : IStpSettingsPage
    {
        private readonly StpptPlugin _owner;
        public Page(StpptPlugin owner) => _owner = owner;
        public string Title => "SmartTeachPPT";
        public string Icon => "\uE7C4";
        public FrameworkElement CreateView() => new SmartTeachPPT.Settings.SettingsView(_owner);
    }

    // ================= 接管 =================

    private void AttachTo(OfficeWindow w)
    {
        if (!Settings.AutoAttach) return;
        _target = w;
        EnsureOverlay();
        _overlay!.Attach(w.Monitor, w.Hwnd, w.AppName);
        EnsureToolbar();
        _toolbar?.PlaceOnMonitor(w.Monitor);
        SyncToolbarState();
        StateChanged?.Invoke();
    }

    internal void AttachCurrentScreenNow()
    {
        try
        {
            var fg = Native.GetForegroundWindow();
            Native.RECT mon;
            if (!Native.TryGetRect(fg, out _) || !Native.IsFullScreen(fg, out mon))
            {
                var hMon = Native.MonitorFromWindow(fg, Native.MONITOR_DEFAULTTONEAREST);
                var info = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
                if (!Native.GetMonitorInfo(hMon, ref info)) return;
                mon = info.rcMonitor;
            }
            var app = Native.ProcessOf(fg);
            _target = new OfficeWindow
            {
                Hwnd = fg,
                Process = app,
                AppName = string.IsNullOrEmpty(app) ? "当前屏幕" : app,
                Monitor = mon
            };
            EnsureOverlay();
            _overlay!.Attach(mon, fg, _target.AppName);
            EnsureToolbar();
            _toolbar?.PlaceOnMonitor(mon);
            SyncToolbarState();
            StateChanged?.Invoke();
        }
        catch (Exception ex)
        {
            _host?.Toast("接管失败：" + ex.Message);
        }
    }

    internal void DetachNow() => Detach();

    private void Detach()
    {
        _target = null;
        try { _overlay?.Detach(); } catch { }
        try { _toolbar?.Hide(); } catch { }
        _host?.Toast("已退出 STP 批注接管");
        StateChanged?.Invoke();
    }

    private void EnsureOverlay()
    {
        if (_overlay is not null) return;
        _overlay = new OverlayWindow(Settings);
        _overlay.ExitRequested += () => Detach();
        _overlay.ToolChanged += _ => SyncToolbarState();
        _overlay.Show();
        _overlay.Hide();
    }

    private void EnsureToolbar()
    {
        if (!Settings.ShowToolbar) { try { _toolbar?.Hide(); } catch { } return; }
        if (_toolbar is null)
        {
            _toolbar = new ToolbarWindow(Settings);
            _toolbar.Command += cmd => _host?.RunOnUi(() => Command(cmd));
        }
        _toolbar.Show();
    }

    private void CloseUi()
    {
        try { _toolbar?.Close(); } catch { }
        _toolbar = null;
        try { _overlay?.Close(); } catch { }
        _overlay = null;
        _target = null;
    }

    // ================= 工具栏命令 =================

    private void Command(string cmd)
    {
        var ov = _overlay;
        if (ov is null) return;

        switch (cmd)
        {
            case "pointer": if (ov.IsPointer) ov.LeavePointer(); else ov.UsePointer(); break;
            case "pen": ov.LeavePointer(); ov.UsePen(); break;
            case "highlighter": ov.LeavePointer(); ov.UseHighlighter(); break;
            case "eraser": ov.LeavePointer(); ov.UseEraser(); break;
            case "undo": ov.Undo(); break;
            case "clear": ov.ClearInk(); break;
            case "board-white": ov.BoardMode = ov.BoardMode == 1 ? 0 : 1; break;
            case "board-black": ov.BoardMode = ov.BoardMode == 2 ? 0 : 2; break;
            case "laser": ov.LaserOn = !ov.LaserOn; break;
            case "spot": ov.SpotOn = !ov.SpotOn; break;
            case "curtain": ov.CurtainOn = !ov.CurtainOn; break;
            case "shot":
                var path = ov.Capture();
                _host?.Toast(path is null ? "截图失败" : "已截图：" + Path.GetFileName(path));
                break;
            case "prev": ov.PrevPage(); break;
            case "next": ov.NextPage(); break;
            case "exit": Detach(); return;
            case "colors": SyncToolbarState(); return;
            case "widths": SyncToolbarState(); return;
        }
        SyncToolbarState();
    }

    internal void RefreshInkStyle()
    {
        _overlay?.SetWidths(Settings.PenWidth, Settings.HighlighterWidth, Settings.EraserSize);
        _overlay?.SetColors(Settings.PenColor, Settings.HighlighterColor);
        _toolbar?.UpdateColorDot();
        SyncToolbarState();
    }

    internal void SaveChanges()
    {
        Settings.Save();
        if (_overlay is not null)
        {
            _overlay.SetWidths(Settings.PenWidth, Settings.HighlighterWidth, Settings.EraserSize);
            _overlay.SetColors(Settings.PenColor, Settings.HighlighterColor);
        }
        try
        {
            if (_toolbar is not null)
            {
                _toolbar.Opacity = Settings.ToolbarOpacity;
                _toolbar.LayoutTransform = new ScaleTransform(Settings.ToolbarScale, Settings.ToolbarScale);
                if (_target is not null) _toolbar.PlaceOnMonitor(_target.Monitor);
            }
            if (_overlay is not null) _overlay.RecheckBounds();
            if (!Settings.ShowToolbar) _toolbar?.Hide();
            else if (_overlay is { IsVisible: true }) EnsureToolbar();
        }
        catch { }
        StateChanged?.Invoke();
    }

    private void SyncToolbarState()
    {
        if (_toolbar is null || _overlay is null) return;
        _toolbar.SyncTool(_overlay.Tool);
        _toolbar.SyncToggles(_overlay.BoardMode == 1, _overlay.BoardMode == 2,
            _overlay.LaserOn, _overlay.SpotOn, _overlay.CurtainOn);
        _toolbar.UpdateColorDot();
    }
}
