using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SmartTeachPPT.Services;

namespace SmartTeachPPT.Settings;

/// <summary>设置页 / 插件主界面共用的参数面板。</summary>
public partial class SettingsView : UserControl
{
    private readonly StpptPlugin _owner;
    private bool _init;

    private static readonly (string Name, string Hex)[] Swatches =
    {
        ("红", "#E8112D"), ("橙", "#FF8A00"), ("黄", "#FFD400"), ("绿", "#2FBF71"),
        ("青", "#00C2D1"), ("蓝", "#2F6BFF"), ("紫", "#8B5CF6"), ("白", "#FFFFFF"), ("黑", "#111318")
    };

    private StpptSettings S => _owner.Settings;

    public SettingsView(StpptPlugin owner)
    {
        _owner = owner;
        InitializeComponent();
        ApplyTheme(owner.HostIsDark);
        BuildColors();
        LoadValues();
        _owner.StateChanged += RefreshState;
        Unloaded += (_, _) => _owner.StateChanged -= RefreshState;
        RefreshState();
    }

    private void ApplyTheme(bool dark)
    {
        var d = new ResourceDictionary();
        void Set(string key, string hex) => d[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

        if (dark)
        {
            Set("StpCard", "#FF1B1D22");
            Set("StpCardBorder", "#FF2C2F36");
            Set("StpText", "#FFE9EDF5");
            Set("StpSub", "#FF9AA1AD");
            Set("StpAccent", "#FF4C8DFF");
            Set("StpTrack", "#FF33373F");
            Set("StpHover", "#FF262A31");
            Set("StpHeader", "#FF2E323A");
        }
        else
        {
            Set("StpCard", "#FFFFFFFF");
            Set("StpCardBorder", "#FFE4E6EB");
            Set("StpText", "#FF1B1D22");
            Set("StpSub", "#FF6E7480");
            Set("StpAccent", "#FF2F6BFF");
            Set("StpTrack", "#FFE9EBF0");
            Set("StpHover", "#FFF2F4F8");
            Set("StpHeader", "#FFE9EBF0");
        }

        Resources.MergedDictionaries.Clear();
        Resources.MergedDictionaries.Add(d);
    }

    private void BuildColors()
    {
        ColorPanel.Children.Clear();
        foreach (var (name, hex) in Swatches)
        {
            var b = new Button
            {
                Width = 26,
                Height = 26,
                Margin = new Thickness(0, 0, 8, 8),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = name,
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex))
            };
            var h = hex;
            b.Template = BuildSwatchTemplate();
            b.Click += (_, _) =>
            {
                S.PenColor = h;
                _owner.SaveChanges();
                _owner.RefreshInkStyle();
            };
            ColorPanel.Children.Add(b);
        }
    }

    private static ControlTemplate BuildSwatchTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
        border.SetValue(Border.BackgroundProperty, new System.Windows.Data.Binding("Background")
        { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        border.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));

        var t = new ControlTemplate(typeof(Button)) { VisualTree = border };
        return t;
    }

    private void LoadValues()
    {
        _init = true;
        AutoAttachSwitch.IsChecked = S.AutoAttach;
        ReplaceInkSwitch.IsChecked = S.HideCursor;
        ShowOnlySwitch.IsChecked = S.ShowModeOnly;
        WatchPptSwitch.IsChecked = S.WatchPowerPoint;
        WatchWpsSwitch.IsChecked = S.WatchWps;
        WatchOtherSwitch.IsChecked = S.WatchOtherOffice;
        DetachLeaveSwitch.IsChecked = S.DetachOnLeave;
        EscExitSwitch.IsChecked = S.EscToExit;
        ToolbarSwitch.IsChecked = S.ShowToolbar;

        OpacitySlider.Value = S.ToolbarOpacity;
        ScaleSlider.Value = S.ToolbarScale;
        PenWidthSlider.Value = S.PenWidth;
        HiWidthSlider.Value = S.HighlighterWidth;
        EraserSlider.Value = S.EraserSize;
        PressureSwitch.IsChecked = S.Pressure;

        OpacityText.Text = $"{S.ToolbarOpacity:P0}";
        ScaleText.Text = $"{S.ToolbarScale:P0}";
        PenWidthText.Text = $"{(int)S.PenWidth} px";
        HiWidthText.Text = $"{(int)S.HighlighterWidth} px";
        EraserText.Text = $"{(int)S.EraserSize} px";

        ApplyDockChips();
        _init = false;

        foreach (var cb in new[] { AutoAttachSwitch, ReplaceInkSwitch, ShowOnlySwitch, WatchPptSwitch, WatchWpsSwitch,
                                   WatchOtherSwitch, DetachLeaveSwitch, EscExitSwitch, ToolbarSwitch, PressureSwitch })
            cb.Checked += Toggle_Changed;

        foreach (var cb in new[] { AutoAttachSwitch, ReplaceInkSwitch, ShowOnlySwitch, WatchPptSwitch, WatchWpsSwitch,
                                   WatchOtherSwitch, DetachLeaveSwitch, EscExitSwitch, ToolbarSwitch, PressureSwitch })
            cb.Unchecked += Toggle_Changed;
    }

    private void Toggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_init) return;
        S.AutoAttach = AutoAttachSwitch.IsChecked == true;
        S.HideCursor = ReplaceInkSwitch.IsChecked == true;
        S.ShowModeOnly = ShowOnlySwitch.IsChecked == true;
        S.WatchPowerPoint = WatchPptSwitch.IsChecked == true;
        S.WatchWps = WatchWpsSwitch.IsChecked == true;
        S.WatchOtherOffice = WatchOtherSwitch.IsChecked == true;
        S.DetachOnLeave = DetachLeaveSwitch.IsChecked == true;
        S.EscToExit = EscExitSwitch.IsChecked == true;
        S.ShowToolbar = ToolbarSwitch.IsChecked == true;
        S.Pressure = PressureSwitch.IsChecked == true;
        _owner.SaveChanges();
    }

    private void Dock_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string tag)
        {
            S.ToolbarDock = tag;
            _owner.SaveChanges();
            ApplyDockChips();
        }
    }

    private void ApplyDockChips()
    {
        DockBottom.Style = (Style)FindResource(S.ToolbarDock == "bottom" ? "ChipOn" : "Chip");
        DockTop.Style = (Style)FindResource(S.ToolbarDock == "top" ? "ChipOn" : "Chip");
    }

    private void Opacity_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_init) return;
        S.ToolbarOpacity = OpacitySlider.Value;
        OpacityText.Text = $"{S.ToolbarOpacity:P0}";
        _owner.SaveChanges();
    }

    private void Scale_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_init) return;
        S.ToolbarScale = ScaleSlider.Value;
        ScaleText.Text = $"{S.ToolbarScale:P0}";
        _owner.SaveChanges();
    }

    private void PenWidth_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_init) return;
        S.PenWidth = PenWidthSlider.Value;
        PenWidthText.Text = $"{(int)S.PenWidth} px";
        _owner.SaveChanges();
        _owner.RefreshInkStyle();
    }

    private void HiWidth_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_init) return;
        S.HighlighterWidth = HiWidthSlider.Value;
        HiWidthText.Text = $"{(int)S.HighlighterWidth} px";
        _owner.SaveChanges();
        _owner.RefreshInkStyle();
    }

    private void Eraser_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_init) return;
        S.EraserSize = EraserSlider.Value;
        EraserText.Text = $"{(int)S.EraserSize} px";
        _owner.SaveChanges();
        _owner.RefreshInkStyle();
    }

    private void AttachNow_Click(object sender, RoutedEventArgs e) => _owner.AttachCurrentScreenNow();
    private void DetachNow_Click(object sender, RoutedEventArgs e) => _owner.DetachNow();

    internal void RefreshState()
    {
        if (_owner.ActiveApp is string app && !string.IsNullOrEmpty(app))
        {
            StateTitle.Text = $"正在接管：{app}";
            StateHint.Text = "批注层已盖在放映画面上。用工具栏切换笔 / 擦 / 白板，Esc 或「退出」收起来。";
        }
        else
        {
            StateTitle.Text = "当前没有接管任何放映";
            StateHint.Text = S.AutoAttach
                ? "打开 PPT / WPS 演示，按 F5 放映就会自动接管。"
                : "已关闭自动接管，可以从左边「接管当前屏幕」手动盖上去。";
        }
    }
}
