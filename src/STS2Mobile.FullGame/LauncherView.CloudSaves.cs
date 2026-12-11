using System;
using System.Collections.Generic;
using Godot;
using STS2Mobile.Platform;

namespace STS2Mobile.FullGame;

/// <summary>
/// Cloud saves screen: local save summary, standard/modded save selector, Get and Send actions,
/// Save backups link, and side-by-side comparison card.
/// </summary>
public sealed partial class LauncherView
{
    public const string CloudSendLabel = "Send to Steam Cloud";
    private VBoxContainer _cloudSection = null!;
    private PanelContainer _cloudTable = null!;
    private VBoxContainer _cloudTableRows = null!;
    private Label _cloudSame = null!;

    public event Action? CloudSendRequested;
    public event Action<SaveSetKind>? CloudSaveSetChanged;

    private Control[] CreateCloudControls(VBoxContainer page, VBoxContainer actions)
    {
        _cloudSection = new VBoxContainer { Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _cloudSection.AddThemeConstantOverride("separation", 28);
        page.AddChild(_cloudSection);

        _cloudTable = new PanelContainer { Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Pass };
        _cloudTable.AddThemeStyleboxOverride("panel", LauncherTheme.CardBox(padX: 32, padY: 28));
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 18);
        _cloudTableRows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _cloudTableRows.AddThemeConstantOverride("separation", 0);
        box.AddChild(_cloudTableRows);
        _cloudSame = LauncherTheme.Text("", LauncherTheme.Body, LauncherTheme.SmallSize, LauncherTheme.InkSecondary);
        _cloudSame.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_cloudSame);
        _cloudTable.AddChild(box);
        page.AddChild(_cloudTable);
        return [_cloudSection, _cloudTable];
    }

    public void ShowCloudSaves() => ShowCloudSaves(
        new LocalSaveSummary(new SaveSetSummary(0, 0, 0, null), new SaveSetSummary(0, 0, 0, null), true, false),
        modsEnabled: false,
        selectedSet: SaveSetKind.Standard,
        backupCount: 0);

    public void ShowCloudSaves(LocalSaveSummary summary, bool modsEnabled, SaveSetKind selectedSet, int backupCount)
    {
        _dynamicButtons.Clear();
        ClearChildren(_cloudSection);

        string device = LauncherTheme.DeviceNoun();
        bool showModdedPicker = modsEnabled || summary.Modded.Files > 0;
        var active = selectedSet == SaveSetKind.Modded ? summary.Modded : summary.Standard;

        var localCard = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Pass };
        localCard.AddThemeStyleboxOverride("panel", LauncherTheme.CardBox(padX: 32, padY: 28));
        var localBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        localBox.AddThemeConstantOverride("separation", 20);

        var headerRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        headerRow.AddThemeConstantOverride("separation", 14);
        var onDevice = LauncherTheme.Text(LauncherText.Pick($"On this {device}", $"在此 {device} 上"), LauncherTheme.BodyStrong, LauncherTheme.RowTitleSize, LauncherTheme.Ink);
        onDevice.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        headerRow.AddChild(onDevice);
        if (!showModdedPicker)
        {
            headerRow.AddChild(LauncherControls.Pill(LauncherText.Pick("Standard saves", "原版存档"), LauncherTheme.SurfaceElevated, LauncherTheme.InkSecondary));
        }
        localBox.AddChild(headerRow);

        if (showModdedPicker)
        {
            var picker = LauncherControls.MakeSegmented(
                LauncherText.Pick("Standard saves", "原版存档"),
                LauncherText.Pick("Modded saves", "模组存档"),
                selectedSet == SaveSetKind.Modded,
                isModded => CloudSaveSetChanged?.Invoke(isModded ? SaveSetKind.Modded : SaveSetKind.Standard),
                out var stdBtn, out var modBtn);
            localBox.AddChild(picker);
            _dynamicButtons.Add(stdBtn);
            _dynamicButtons.Add(modBtn);
        }

        if (active.Files == 0)
        {
            var empty = LauncherTheme.Text(
                selectedSet == SaveSetKind.Modded
                    ? LauncherText.Pick($"No modded saves on this {device} yet.", $"此 {device} 上尚无模组存档。")
                    : LauncherText.Pick($"No saves on this {device} yet. Use Get from Steam Cloud to download your PC progress.", $"此 {device} 上尚无本地存档，可使用“从 Steam 云存档获取”下载电脑端进度。"),
                LauncherTheme.Body, LauncherTheme.SmallSize, LauncherTheme.InkSecondary);
            empty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            localBox.AddChild(empty);
        }
        else
        {
            var stats = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            stats.AddThemeConstantOverride("separation", 20);
            stats.AddChild(StatCell(LauncherText.Pick("Profiles", "存档槽"), active.Profiles.ToString()));
            stats.AddChild(StatCell(LauncherText.Pick("Finished runs", "已完成对局"), active.FinishedRuns.ToString()));
            stats.AddChild(StatCell(LauncherText.Pick("Files", "文件数"), active.Files.ToString()));
            localBox.AddChild(stats);

            var changed = LauncherTheme.Text(LauncherText.Pick("Last played: ", "最近游玩：") + When(active.LastChanged), LauncherTheme.Figures, LauncherTheme.SmallSize, LauncherTheme.InkSecondary);
            localBox.AddChild(changed);
        }
        localCard.AddChild(localBox);
        _cloudSection.AddChild(localCard);

        if (summary.ModdedIsNewer && selectedSet == SaveSetKind.Standard)
        {
            _cloudSection.AddChild(LauncherControls.FooterNote(LauncherText.Pick(
                $"Your latest play is in Modded saves ({When(summary.Modded.LastChanged)}). Standard saves were last changed {When(summary.Standard.LastChanged)}. Switch to Modded saves above if you want to upload modded progress.",
                $"你最近的进度在模组存档中（{When(summary.Modded.LastChanged)}），原版存档最后更新于 {When(summary.Standard.LastChanged)}。如需上传模组进度，请在上方切换到“模组存档”。")));
        }
        else if (selectedSet == SaveSetKind.Modded)
        {
            _cloudSection.AddChild(LauncherControls.FooterNote(LauncherText.Pick(
                "Send will compare and upload your Modded profile saves (mod config files are excluded). Get always updates both Standard and Modded profiles.",
                "发送时会比对并上传你的模组存档（不含模组配置文件）。获取云存档时会同时更新原版和模组存档。")));
        }

        string footer = LauncherText.Pick(
            "Nothing syncs on its own. Every Get or Send compares files first and backs up anything replaced.",
            "不会在后台自动同步。每次获取或发送前都会先比对文件，并自动备份将被替换的存档。")
            + (CloudSaveSendFlow.DryRun ? "\n" + CloudSaveSendFlow.DryRunLineText : "");
        var syncGroup = LauncherControls.Section(LauncherText.Pick("Steam Cloud sync", "Steam 云存档同步"), out var syncRows, footer);
        var getRow = LauncherControls.MakeGroupedRow(
            "Get from Steam Cloud",
            LauncherText.Pick("Get from Steam Cloud", "从 Steam 云存档获取"),
            LauncherText.Pick("Download newer saves from PC or Steam Cloud", "从电脑端或 Steam 云端下载最新存档"),
            null, null,
            LauncherIconKind.CloudDownload, LauncherTheme.Accent, LauncherTheme.OnAccent,
            disclosure: true, destructive: false,
            () => CloudGetRequested?.Invoke(), out var getBtn);
        var sendRow = LauncherControls.MakeGroupedRow(
            CloudSendLabel,
            LauncherText.Pick(CloudSendLabel, "发送到 Steam 云存档"),
            selectedSet == SaveSetKind.Modded
                ? LauncherText.Pick("Upload Modded profile saves to Steam Cloud", "将模组存档上传至 Steam 云存档")
                : LauncherText.Pick($"Upload saves on this {device} to Steam Cloud", $"将此 {device} 上的存档上传至 Steam 云存档"),
            null, null,
            LauncherIconKind.CloudUpload, LauncherTheme.Success, LauncherTheme.OnAccent,
            disclosure: true, destructive: false,
            () => CloudSendRequested?.Invoke(), out var sendBtn);
        syncRows.AddChild(getRow);
        syncRows.AddChild(LauncherControls.InsetDivider(134));
        syncRows.AddChild(sendRow);
        _dynamicButtons.Add(getBtn);
        _dynamicButtons.Add(sendBtn);
        _cloudSection.AddChild(syncGroup);

        var recoveryGroup = LauncherControls.Section(LauncherText.Pick("Recovery", "备份与恢复"), out var recRows);
        var backupsRow = LauncherControls.MakeGroupedRow(
            BackupsButtonLabel,
            LauncherText.Pick("Save backups", "存档备份"),
            LauncherText.Pick("Back up, export, import, and restore local saves", "备份、导出、导入与恢复本地存档"),
            backupCount == 0 ? LauncherText.Pick("None", "无") : LauncherText.Pick($"{backupCount} saved", $"已存 {backupCount} 份"),
            backupCount > 0 ? LauncherTheme.InkSecondary : LauncherTheme.InkTertiary,
            LauncherIconKind.Backup, LauncherTheme.NeutralWell, LauncherTheme.OnAccent,
            disclosure: true, destructive: false,
            () => BackupsRequested?.Invoke(BackupsOrigin.CloudSaves), out var backupsBtn);
        recRows.AddChild(backupsRow);
        _dynamicButtons.Add(backupsBtn);
        _cloudSection.AddChild(recoveryGroup);

        Show(null, "", form: false, navTitle: LauncherText.Pick("Cloud saves", "云存档"), visible: [_cloudSection, _back]);
        _lastDynamicRebuild = () => ShowCloudSaves(summary, modsEnabled, selectedSet, backupCount);
    }

    public void ShowCloudChoice(CloudSaveComparison comparison, string question, string first, string second)
    {
        _dynamicButtons.Clear();
        FillCloudTable(comparison);
        _choiceFirst.Text = first;
        _choiceFirst.ThemeTypeVariation = LauncherTheme.PrimaryButton;
        _choiceSecond.Text = second;
        Show(null, question, form: false, navTitle: LauncherText.Pick("Confirm sync", "确认同步"), visible: [_cloudTable, _choiceFirst, _choiceSecond, _back]);
        _lastDynamicRebuild = () => ShowCloudChoice(comparison, question, first, second);
    }

    private void FillCloudTable(CloudSaveComparison comparison)
    {
        ClearChildren(_cloudTableRows);
        string deviceTitle = LauncherText.Pick("This " + LauncherTheme.DeviceNoun(), "此 " + LauncherTheme.DeviceNoun());

        _cloudTableRows.AddChild(ComparisonRow("", deviceTitle, LauncherText.Pick("Steam Cloud", "Steam 云端"), isHeader: true, LauncherTheme.Ink, LauncherTheme.Ink));
        _cloudTableRows.AddChild(LauncherControls.InsetDivider(0));

        (string Label, string Here, string Cloud, Color HereColor, Color CloudColor)[] rows =
        [
            (LauncherText.Pick("Save files", "存档文件"), comparison.LocalFiles.ToString(), comparison.CloudFiles.ToString(), LauncherTheme.Ink, LauncherTheme.Ink),
            (LauncherText.Pick("Last change", "最近修改"), ShortWhen(comparison.LocalNewest), ShortWhen(comparison.CloudNewest), LauncherTheme.InkSecondary, LauncherTheme.InkSecondary),
            (LauncherText.Pick("Newer copy", "较新文件"), comparison.NewerHere.ToString(), comparison.NewerInCloud.ToString(),
                comparison.NewerHere > 0 ? LauncherTheme.SuccessText : LauncherTheme.InkTertiary,
                comparison.NewerInCloud > 0 ? LauncherTheme.Accent : LauncherTheme.InkTertiary),
            (LauncherText.Pick("Only on side", "仅此端拥有"), comparison.OnlyHere.ToString(), comparison.OnlyInCloud.ToString(),
                comparison.OnlyHere > 0 ? LauncherTheme.SuccessText : LauncherTheme.InkTertiary,
                comparison.OnlyInCloud > 0 ? LauncherTheme.Accent : LauncherTheme.InkTertiary),
        ];

        for (int i = 0; i < rows.Length; i++)
        {
            if (i > 0) _cloudTableRows.AddChild(LauncherControls.InsetDivider(0));
            var r = rows[i];
            _cloudTableRows.AddChild(ComparisonRow(r.Label, r.Here, r.Cloud, isHeader: false, r.HereColor, r.CloudColor));
        }

        _cloudSame.Text = comparison.InSync
            ? LauncherText.Pick("Both sides hold identical saves.", "两端存档完全一致。")
            : LauncherText.Pick(
                $"Identical on both sides: {comparison.Same} {(comparison.Same == 1 ? "file" : "files")}.",
                $"两端一致的文件：{comparison.Same} 个。");
        if (!_refreshingTheme)
        {
            GD.Print($"Cloud saves compared: here {comparison.LocalFiles} files, newest {When(comparison.LocalNewest)}; Steam Cloud {comparison.CloudFiles} files, newest {When(comparison.CloudNewest)}; "
                + $"same {comparison.Same}, newer here {comparison.NewerHere}, newer in the cloud {comparison.NewerInCloud}, only here {comparison.OnlyHere}, only in the cloud {comparison.OnlyInCloud}.");
        }
    }

    private static Control ComparisonRow(string label, string here, string cloud, bool isHeader, Color hereColor, Color cloudColor)
    {
        var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        pad.AddThemeConstantOverride("margin_top", isHeader ? 4 : 16);
        pad.AddThemeConstantOverride("margin_bottom", isHeader ? 16 : 16);

        var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 16);

        var lbl = LauncherTheme.Text(label, isHeader ? LauncherTheme.BodyStrong : LauncherTheme.Body, LauncherTheme.SmallSize, LauncherTheme.InkSecondary);
        lbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        lbl.SizeFlagsStretchRatio = 1.25f;
        lbl.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(lbl);

        var colA = LauncherTheme.Text(here, isHeader ? LauncherTheme.BodyStrong : LauncherTheme.Figures, isHeader ? LauncherTheme.SmallSize : LauncherTheme.CaptionSize, hereColor);
        colA.HorizontalAlignment = HorizontalAlignment.Right;
        colA.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        colA.SizeFlagsStretchRatio = 1.0f;
        colA.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(colA);

        var colB = LauncherTheme.Text(cloud, isHeader ? LauncherTheme.BodyStrong : LauncherTheme.Figures, isHeader ? LauncherTheme.SmallSize : LauncherTheme.CaptionSize, cloudColor);
        colB.HorizontalAlignment = HorizontalAlignment.Right;
        colB.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        colB.SizeFlagsStretchRatio = 1.0f;
        colB.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(colB);

        pad.AddChild(row);
        return pad;
    }

    private static Control StatCell(string label, string value)
    {
        var box = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeStyleboxOverride("panel", LauncherTheme.Box(LauncherTheme.SubSurface, Colors.Transparent, 0, 20, 20, 16));
        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 4);
        col.AddChild(LauncherTheme.Text(value, LauncherTheme.Figures, LauncherTheme.RowTitleSize, LauncherTheme.Ink));
        col.AddChild(LauncherTheme.Text(label, LauncherTheme.Body, LauncherTheme.CaptionSize, LauncherTheme.InkSecondary));
        box.AddChild(col);
        return box;
    }

    private static string When(DateTimeOffset? time) => time is { } at ? at.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "-";

    private static string ShortWhen(DateTimeOffset? time) => time is { } at ? at.ToLocalTime().ToString("MM-dd\nHH:mm") : "-";
}
