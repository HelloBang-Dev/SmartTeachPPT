using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using SmartTeachPPT.Services;

namespace SmartTeachPPT.Overlay;

public enum InkTool { Pointer, Pen, Highlighter, Eraser }

/// <summary>
/// 盖在放映画面上的一整块透明批注层。
/// 它永远不抢焦点（WS_EX_NOACTIVATE），所以键盘翻页还在 Office 那边；
/// 鼠标 / 触屏落到这层上，Office 自己的画笔就收不到笔迹——这就是「接管原生批注」。
/// </summary>
public partial class OverlayWindow : Window
{
    private readonly StpptSettings _settings;
    private readonly Stack<UndoEntry> _undo = new();
    private readonly List<Stroke> _cleared = new();

    private IntPtr _hwnd;
    private IntPtr _officeHwnd;
    private int _monX, _monY, _monW, _monH;
    private bool _pointer;
    private int _board;           // 0 无 / 1 白板 / 2 黑板
    private bool _laser, _spot, _curtain;
    private double _spotR = 170;

    private sealed class UndoEntry
    {
        public bool FullClear;
        public Stroke? Stroke;
        public List<Stroke> Strokes = new();
    }

    public event Action? ExitRequested;
    public event Action<InkTool>? ToolChanged;

    public InkTool Tool { get; private set; } = InkTool.Pen;
    public IntPtr OfficeHandle => _officeHwnd;
    public string AppName { get; private set; } = "";

    public OverlayWindow(StpptSettings settings)
    {
        _settings = settings;
        InitializeComponent();

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            Native.MakeClickThrough(_hwnd, _pointer);
        };

        Root.MouseMove += Root_MouseMove;
        Ink.StrokeCollected += (_, e) => _undo.Push(new UndoEntry { Stroke = e.Stroke });
        Ink.StrokeErased += (_, _) => { /* 擦掉的笔画不进退回栈，和 Inkeys 一致 */ };

        ApplyPen();
    }

    // ================= 接管 / 释放 =================

    /// <summary>给验收/调试用：直接按像素矩形盖上去。</summary>
    public void AttachPx(int left, int top, int width, int height, IntPtr officeHwnd, string appName)
        => Attach(new Native.RECT { Left = left, Top = top, Right = left + width, Bottom = top + height }, officeHwnd, appName);

    internal void Attach(Native.RECT monitorPx, IntPtr officeHwnd, string appName)
    {
        _officeHwnd = officeHwnd;
        AppName = appName;
        _monX = monitorPx.Left;
        _monY = monitorPx.Top;
        _monW = monitorPx.Right - monitorPx.Left;
        _monH = monitorPx.Bottom - monitorPx.Top;

        if (!IsVisible) Show();
        PlaceOnMonitor();

        Badge.Visibility = Visibility.Visible;
        BadgeText.Text = $"{appName} · STP 批注已接管　Esc 退出";
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        t.Tick += (_, _) => { t.Stop(); Badge.Visibility = Visibility.Collapsed; };
        t.Start();
    }

    private void PlaceOnMonitor()
    {
        try
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            Left = _monX / dpi.DpiScaleX;
            Top = _monY / dpi.DpiScaleY;
            Width = _monW / dpi.DpiScaleX;
            Height = _monH / dpi.DpiScaleY;

            if (_hwnd != IntPtr.Zero)
            {
                // 再按物理像素压一次，多屏不同缩放也不会歪
                Native.SetWindowPos(_hwnd, new IntPtr(-1), _monX, _monY, _monW, _monH,
                    Native.SWP_NOACTIVATE | Native.SWP_NOZORDER);
            }
        }
        catch { }
    }

    public void Detach()
    {
        try
        {
            Native.MakeClickThrough(_hwnd, false);
            Hide();
        }
        catch { }
    }

    internal void RecheckBounds() => PlaceOnMonitor();

    // ================= 工具 =================

    private void ApplyPen()
    {
        Ink.EditingMode = InkCanvasEditingMode.Ink;
        var color = (Color)ColorConverter.ConvertFromString(_settings.PenColor);
        Ink.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = color,
            Width = _settings.PenWidth,
            Height = _settings.PenWidth,
            FitToCurve = true,
            IgnorePressure = !_settings.Pressure,
            StylusTip = StylusTip.Ellipse
        };
        SetTool(InkTool.Pen);
    }

    internal void UsePen() => ApplyPen();

    internal void UseHighlighter()
    {
        Ink.EditingMode = InkCanvasEditingMode.Ink;
        var c = (Color)ColorConverter.ConvertFromString(_settings.HighlighterColor);
        var w = _settings.HighlighterWidth;
        Ink.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = Color.FromArgb(0x66, c.R, c.G, c.B),
            Width = w,
            Height = w,
            FitToCurve = true,
            IgnorePressure = true,
            StylusTip = StylusTip.Rectangle
        };
        SetTool(InkTool.Highlighter);
    }

    internal void UseEraser()
    {
        Ink.EditingMode = InkCanvasEditingMode.EraseByPoint;
        var size = _settings.EraserSize;
        Ink.EraserShape = new EllipseStylusShape(size, size);
        SetTool(InkTool.Eraser);
    }

    /// <summary>指针模式：这层整块穿透，点击直接落到 Office（点链接、点动画都正常）。</summary>
    internal void UsePointer()
    {
        _pointer = true;
        Native.MakeClickThrough(_hwnd, true);
        Ink.EditingMode = InkCanvasEditingMode.None;
        SetTool(InkTool.Pointer);
    }

    internal void LeavePointer()
    {
        _pointer = false;
        Native.MakeClickThrough(_hwnd, false);
        ApplyPen();
    }

    public bool IsPointer => _pointer;

    private void SetTool(InkTool tool)
    {
        Tool = tool;
        ToolChanged?.Invoke(tool);
    }

    internal void SetColors(string penColor, string hiColor)
    {
        _settings.PenColor = penColor;
        _settings.HighlighterColor = hiColor;
        if (Tool == InkTool.Highlighter) UseHighlighter();
        else if (Tool == InkTool.Pen) ApplyPen();
    }

    internal void SetWidths(double pen, double hi, double eraser)
    {
        _settings.PenWidth = pen;
        _settings.HighlighterWidth = hi;
        _settings.EraserSize = eraser;
        if (Tool == InkTool.Eraser) UseEraser();
        else if (Tool == InkTool.Highlighter) UseHighlighter();
        else if (Tool == InkTool.Pen) ApplyPen();
    }

    // ================= 撤销 / 清屏 =================

    internal bool CanUndo => _undo.Count > 0;

    internal void Undo()
    {
        if (_undo.Count == 0) return;
        var e = _undo.Pop();
        if (e.FullClear)
        {
            foreach (var s in e.Strokes) Ink.Strokes.Add(s);
        }
        else if (e.Stroke is not null)
        {
            Ink.Strokes.Remove(e.Stroke);
        }
    }

    internal void ClearInk()
    {
        if (Ink.Strokes.Count == 0) return;
        var snapshot = new List<Stroke>(Ink.Strokes);
        Ink.Strokes.Clear();
        _undo.Push(new UndoEntry { FullClear = true, Strokes = snapshot });
    }

    internal int StrokeCount => Ink.Strokes.Count;

    /// <summary>0 无 / 1 白板 / 2 黑板</summary>
    internal int BoardMode
    {
        get => _board;
        set
        {
            _board = value;
            Board.Visibility = value == 0 ? Visibility.Collapsed : Visibility.Visible;
            Board.Background = value == 2
                ? new SolidColorBrush(Color.FromRgb(0x16, 0x1A, 0x17))
                : Brushes.White;
        }
    }

    internal bool LaserOn { get => _laser; set { _laser = value; LaserDot.Visibility = value ? Visibility.Visible : Visibility.Collapsed; } }
    internal bool CurtainOn { get => _curtain; set { _curtain = value; Curtain.Visibility = value ? Visibility.Visible : Visibility.Collapsed; } }

    internal bool SpotOn
    {
        get => _spot;
        set
        {
            _spot = value;
            Spot.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            if (value) DrawSpot(Mouse.GetPosition(Root));
        }
    }

    // ================= 翻页 =================

    internal void NextPage() => Native.SendKeyTo(_officeHwnd, Native.VK_RIGHT);
    internal void PrevPage() => Native.SendKeyTo(_officeHwnd, Native.VK_LEFT);

    // ================= 截图 =================

    internal string? Capture()
    {
        var src = ScreenShot.Capture(_monX, _monY, _monW, _monH);
        return src is null ? null : ScreenShot.SavePng(src, _settings.ShotDirectory());
    }

    // ================= 鼠标跟随（激光笔 / 聚光灯） =================

    private void Root_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_laser && !_spot) return;
        var p = e.GetPosition(Root);
        if (_laser)
        {
            Canvas.SetLeft(LaserDot, p.X - LaserDot.Width / 2);
            Canvas.SetTop(LaserDot, p.Y - LaserDot.Height / 2);
        }
        if (_spot) DrawSpot(p);
    }

    private void DrawSpot(Point p)
    {
        var w = Math.Max(1, Root.ActualWidth);
        var h = Math.Max(1, Root.ActualHeight);
        var group = new GeometryGroup { FillRule = FillRule.EvenOdd };
        group.Children.Add(new RectangleGeometry(new Rect(0, 0, w, h)));
        group.Children.Add(new EllipseGeometry(p, _spotR, _spotR));
        Spot.Data = group;
    }

    internal void NudgeSpot(double delta)
    {
        _spotR = Math.Clamp(_spotR + delta, 60, 600);
        if (_spot) DrawSpot(Mouse.GetPosition(Root));
    }

    internal void RequestExit() => ExitRequested?.Invoke();
}
