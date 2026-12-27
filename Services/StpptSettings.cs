using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmartTeachPPT.Services;

/// <summary>STPPT 的设置，存 data\plugins\ink.kina.stp.stppt\data\settings.json。</summary>
public sealed class StpptSettings
{
    // ---------- 接管 ----------
    /// <summary>放映 / 全屏时自动接管（Office 自带画笔让位给 STP 批注层）。</summary>
    public bool AutoAttach { get; set; } = true;

    /// <summary>接管时把 Office 的画笔 / 墨迹功能压掉（能关就关，关不掉靠批注层盖住）。</summary>
    public bool HideCursor { get; set; } = true;

    /// <summary>只接管放映，不管普通编辑窗口。</summary>
    public bool ShowModeOnly { get; set; } = true;

    public bool WatchPowerPoint { get; set; } = true;
    public bool WatchWps { get; set; } = true;
    public bool WatchOtherOffice { get; set; } = true;   // Word / Excel / PDF 阅读器全屏

    // ---------- 工具栏 ----------
    public bool ShowToolbar { get; set; } = true;
    public string ToolbarDock { get; set; } = "bottom";   // bottom / top
    public double ToolbarOpacity { get; set; } = 0.96;
    public double ToolbarScale { get; set; } = 1.0;
    public bool ToolbarAutoHide { get; set; } = false;

    // ---------- 笔 ----------
    public string PenColor { get; set; } = "#E8112D";
    public double PenWidth { get; set; } = 4;
    public string HighlighterColor { get; set; } = "#FFD400";
    public double HighlighterWidth { get; set; } = 18;
    public bool Pressure { get; set; } = true;
    public double EraserSize { get; set; } = 26;

    // ---------- 其他 ----------
    /// <summary>切到别的程序时自动收掉批注层。</summary>
    public bool DetachOnLeave { get; set; } = true;
    /// <summary>Esc 退出批注（全局键盘钩子）。</summary>
    public bool EscToExit { get; set; } = true;
    /// <summary>截图存到哪个目录，空 = 图片\SmartTeachPPT。</summary>
    public string ShotFolder { get; set; } = "";

    [JsonIgnore] public string FilePath { get; private set; } = "";

    public static StpptSettings Load(string dataDir)
    {
        var path = Path.Combine(dataDir, "settings.json");
        StpptSettings s;
        try
        {
            s = File.Exists(path)
                ? JsonSerializer.Deserialize<StpptSettings>(File.ReadAllText(path)) ?? new StpptSettings()
                : new StpptSettings();
        }
        catch { s = new StpptSettings(); }
        s.FilePath = path;
        s.Clamp();
        return s;
    }

    public void Save()
    {
        try
        {
            Clamp();
            if (string.IsNullOrWhiteSpace(FilePath)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    private void Clamp()
    {
        PenWidth = Math.Clamp(PenWidth, 1, 40);
        HighlighterWidth = Math.Clamp(HighlighterWidth, 6, 80);
        EraserSize = Math.Clamp(EraserSize, 8, 120);
        ToolbarOpacity = Math.Clamp(ToolbarOpacity, 0.3, 1);
        ToolbarScale = Math.Clamp(ToolbarScale, 0.75, 1.5);
        if (ToolbarDock != "top" && ToolbarDock != "bottom") ToolbarDock = "bottom";
        if (string.IsNullOrWhiteSpace(PenColor)) PenColor = "#E8112D";
        if (string.IsNullOrWhiteSpace(HighlighterColor)) HighlighterColor = "#FFD400";
    }

    public string ShotDirectory()
    {
        var dir = string.IsNullOrWhiteSpace(ShotFolder)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "SmartTeachPPT")
            : ShotFolder;
        try { Directory.CreateDirectory(dir); } catch { }
        return dir;
    }
}
