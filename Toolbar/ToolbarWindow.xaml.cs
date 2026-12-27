using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using SmartTeachPPT.Overlay;
using SmartTeachPPT.Services;

namespace SmartTeachPPT.Toolbar;

/// <summary>STPPT 的悬浮工具栏：一排按钮 + 颜色/粗细浮层，可拖、贴底或贴顶。</summary>
public partial class ToolbarWindow : Window
{
    private readonly StpptSettings _settings;
    private Popup? _popup;
    private Border? _popupRoot;

    private static readonly (string Name, string Hex)[] Swatches =
    {
        ("红", "#E8112D"), ("橙", "#FF8A00"), ("黄", "#FFD400"), ("绿", "#2FBF71"),
        ("青", "#00C2D1"), ("蓝", "#2F6BFF"), ("紫", "#8B5CF6"), ("白", "#FFFFFF"),
        ("黑", "#111318")
    };

    public event Action<string>? Command;

    public ToolbarWindow(StpptSettings settings)
    {
        _settings = settings;
        InitializeComponent();
        Opacity = settings.ToolbarOpacity;
        LayoutTransform = new ScaleTransform(settings.ToolbarScale, settings.ToolbarScale);
        UpdateColorDot();
        SourceInitialized += (_, _) =>
        {
            // 工具栏也不抢焦点：点按钮时前台还是 Office，翻页键继续有效
            Native.MakeClickThrough(new System.Windows.Interop.WindowInteropHelper(this).Handle, false);
        };
    }

    internal void UpdateColorDot()
    {
        try { ColorDot.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_settings.PenColor)); }
        catch { }
    }

    /// <summary>贴在指定显示器底部（或顶部）居中。</summary>
    public void PlaceOnMonitorPx(int left, int top, int width, int height)
        => PlaceOnMonitor(new Native.RECT { Left = left, Top = top, Right = left + width, Bottom = top + height });

    internal void PlaceOnMonitor(Native.RECT monitor)
    {
        try
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var w = ActualWidth > 1 ? ActualWidth : 720;
            var h = ActualHeight > 1 ? ActualHeight : 46;
            var cx = (monitor.Left + monitor.Right) / 2.0 / dpi.DpiScaleX;
            var top = _settings.ToolbarDock == "top"
                ? monitor.Top / dpi.DpiScaleY + 14
                : monitor.Bottom / dpi.DpiScaleY - h - 22;
            Left = cx - w / 2;
            Top = top;
        }
        catch { }
    }

    internal void SyncTool(InkTool tool)
    {
        void On(Button b, bool on)
        {
            b.Style = (Style)FindResource(on ? "TbOn" : "Tb");
        }
        On(PointerButton, tool == InkTool.Pointer);
        On(PenButton, tool == InkTool.Pen);
        On(HighButton, tool == InkTool.Highlighter);
        On(EraserButton, tool == InkTool.Eraser);
    }

    internal void SyncToggles(bool white, bool black, bool laser, bool spot, bool curtain)
    {
        void On(Button b, bool on) => b.Style = (Style)FindResource(on ? "TbOn" : "Tb");
        On(WhiteButton, white);
        On(BlackButton, black);
        On(LaserButton, laser);
        On(SpotButton, spot);
        On(CurtainButton, curtain);
    }

    private void Cmd_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string cmd) Command?.Invoke(cmd);
    }

    private void Shell_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is Button) return;   // 点按钮就别拖了
        try { DragMove(); } catch (InvalidOperationException) { }
    }

    // ================= 颜色 / 粗细浮层 =================

    private void Color_Click(object sender, RoutedEventArgs e) => TogglePopup();

    private void TogglePopup()
    {
        if (_popup is not null)
        {
            _popup.IsOpen = !_popup.IsOpen;
            return;
        }

        _popupRoot = new Border
        {
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x18, 0x1A, 0x20)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 10, 12, 10)
        };

        var root = new StackPanel { Width = 250 };

        root.Children.Add(Label("笔颜色"));
        var wrap = new WrapPanel { Margin = new Thickness(0, 4, 0, 8) };
        foreach (var (name, hex) in Swatches)
        {
            var b = new Button
            {
                Style = (Style)FindResource("Swatch"),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)),
                ToolTip = name
            };
            var h = hex;
            b.Click += (_, _) =>
            {
                _settings.PenColor = h;
                if (h == "#FFFFFF" || h == "#111318") _settings.HighlighterColor = h;
                _settings.Save();
                UpdateColorDot();
                Command?.Invoke("colors");
            };
            wrap.Children.Add(b);
        }
        root.Children.Add(wrap);

        root.Children.Add(Label("笔粗"));
        root.Children.Add(SliderRow(1, 40, _settings.PenWidth, v =>
        {
            _settings.PenWidth = v; _settings.Save(); Command?.Invoke("widths");
        }));

        root.Children.Add(Label("荧光笔宽"));
        root.Children.Add(SliderRow(6, 80, _settings.HighlighterWidth, v =>
        {
            _settings.HighlighterWidth = v; _settings.Save(); Command?.Invoke("widths");
        }));

        root.Children.Add(Label("橡皮大小"));
        root.Children.Add(SliderRow(8, 120, _settings.EraserSize, v =>
        {
            _settings.EraserSize = v; _settings.Save(); Command?.Invoke("widths");
        }));

        var tip = new TextBlock
        {
            Text = "工具栏可拖动；指针对应的点击会穿透到 Office。",
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.FromArgb(0xAA, 0xC9, 0xCF, 0xDA)),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        };
        root.Children.Add(tip);

        _popupRoot.Child = root;
        _popup = new Popup
        {
            PlacementTarget = ColorButton,
            Placement = PlacementMode.Top,
            StaysOpen = false,
            AllowsTransparency = true,
            Child = _popupRoot
        };
        _popup.IsOpen = true;
    }

    private static TextBlock Label(string text) => new()
    {
        Text = text,
        FontSize = 12,
        Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xE9, 0xED, 0xF5)),
        Margin = new Thickness(0, 6, 0, 2)
    };

    private FrameworkElement SliderRow(double min, double max, double value, Action<double> changed)
    {
        var s = new Slider
        {
            Style = (Style)FindResource("SlimSlider"),
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(value, min, max),
            Width = 226
        };
        var val = new TextBlock
        {
            Text = ((int)s.Value).ToString(),
            FontSize = 11.5,
            Width = 24,
            TextAlignment = TextAlignment.Right,
            Foreground = new SolidColorBrush(Color.FromArgb(0xBB, 0xE9, 0xED, 0xF5))
        };
        s.ValueChanged += (_, _) =>
        {
            val.Text = ((int)s.Value).ToString();
            changed(s.Value);
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
        row.Children.Add(s);
        row.Children.Add(val);
        return row;
    }
}
