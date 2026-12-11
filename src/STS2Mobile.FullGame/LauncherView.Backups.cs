using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using STS2Mobile.Platform;

namespace STS2Mobile.FullGame;

public enum BackupsOrigin
{
    CloudSaves,
    Tools,
}

/// <summary>
/// In-app Save Backups list and detail/restore screen, reachable from both Cloud saves and Tools.
/// </summary>
public sealed partial class LauncherView
{
    public const string BackupsButtonLabel = "Save backups";
    public const string BackupNowLabel = "Back up saves now";
    public const string ExportSavesLabel = "Export saves";
    public const string ImportSavesLabel = "Import saves";
    public const string RestoreBackupLabel = "Restore this backup";
    public const string DeleteBackupLabel = "Delete backup";

    private VBoxContainer _backupsSection = null!;
    private Button _backupRestore = null!;
    private Button _backupDelete = null!;

    public event Action<BackupsOrigin>? BackupsRequested;
    public event Action? BackupNowRequested;
    public event Action? SaveExportRequested;
    public event Action? SaveImportRequested;
    public event Action<string>? BackupSelected;
    public event Action? BackupRestoreRequested;
    public event Action? BackupDeleteRequested;

    private Control[] CreateBackupControls(VBoxContainer page, VBoxContainer actions)
    {
        _backupsSection = new VBoxContainer { Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _backupsSection.AddThemeConstantOverride("separation", 28);
        page.AddChild(_backupsSection);

        _backupRestore = MakePrimaryAction(LauncherText.Pick(RestoreBackupLabel, "恢复此备份"), () => BackupRestoreRequested?.Invoke());
        _backupDelete = MakeDangerAction(LauncherText.Pick(DeleteBackupLabel, "删除备份"), () => BackupDeleteRequested?.Invoke());
        foreach (Button button in new[] { _backupRestore, _backupDelete })
        {
            button.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            actions.AddChild(button);
        }
        return [_backupsSection, _backupRestore, _backupDelete];
    }

    public void ShowBackups(IReadOnlyList<SaveBackupEntry> backups, bool canShare = true, bool canImport = true)
    {
        _dynamicButtons.Clear();
        ClearChildren(_backupsSection);

        var actionsGroup = LauncherControls.Section(LauncherText.Pick("Actions", "操作"), out var actionRows);
        var manualRow = LauncherControls.MakeGroupedRow(
            BackupNowLabel,
            LauncherText.Pick(BackupNowLabel, "立即备份存档"),
            LauncherText.Pick("Save a local snapshot of your current saves", "为当前存档创建一个本地快照"),
            null, null,
            LauncherIconKind.Backup, LauncherTheme.Accent, LauncherTheme.OnAccent,
            disclosure: false, destructive: false,
            () => BackupNowRequested?.Invoke(), out var manualBtn);
        actionRows.AddChild(manualRow);
        _dynamicButtons.Add(manualBtn);

        if (canShare)
        {
            actionRows.AddChild(LauncherControls.InsetDivider(134));
            var exportRow = LauncherControls.MakeGroupedRow(
                ExportSavesLabel,
                LauncherText.Pick(ExportSavesLabel, "导出存档"),
                LauncherText.Pick("Zip your local saves and share or save to Files", "将本地存档打包为 ZIP 并分享或保存到“文件”"),
                null, null,
                LauncherIconKind.CloudUpload, LauncherTheme.Success, LauncherTheme.OnAccent,
                disclosure: false, destructive: false,
                () => SaveExportRequested?.Invoke(), out var exportBtn);
            actionRows.AddChild(exportRow);
            _dynamicButtons.Add(exportBtn);
        }

        if (canImport)
        {
            actionRows.AddChild(LauncherControls.InsetDivider(134));
            var importRow = LauncherControls.MakeGroupedRow(
                ImportSavesLabel,
                LauncherText.Pick(ImportSavesLabel, "导入存档"),
                LauncherText.Pick("Import a saves .zip from Files (backs up current saves first)", "从“文件”导入存档 .zip（会先备份当前存档）"),
                null, null,
                LauncherIconKind.CloudDownload, LauncherTheme.NeutralWell, LauncherTheme.OnAccent,
                disclosure: true, destructive: false,
                () => SaveImportRequested?.Invoke(), out var importBtn);
            actionRows.AddChild(importRow);
            _dynamicButtons.Add(importBtn);
        }
        _backupsSection.AddChild(actionsGroup);

        if (backups.Count == 0)
        {
            var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Pass };
            card.AddThemeStyleboxOverride("panel", LauncherTheme.CardBox(padX: 36, padY: 36));
            var col = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            col.AddThemeConstantOverride("separation", 14);
            col.AddChild(LauncherIcons.Badge(LauncherIconKind.Backup, LauncherTheme.NeutralWell, LauncherTheme.OnAccent, 88, 46));
            col.AddChild(LauncherTheme.Text(LauncherText.Pick("No backups yet", "暂无备份"), LauncherTheme.BodyStrong, LauncherTheme.RowTitleSize, LauncherTheme.Ink));
            var desc = LauncherTheme.Text(
                LauncherText.Pick(
                    "Use Back up saves now above, or let automatic backups run before Cloud Get, Cloud Send, branch switches, Unlock all, Restore, and Import.",
                    "可点击上方“立即备份存档”，或在云存档获取/发送、切换版本、全部解锁、恢复与导入前自动生成备份。"),
                LauncherTheme.Body, LauncherTheme.SmallSize, LauncherTheme.InkSecondary);
            desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(desc);
            card.AddChild(col);
            _backupsSection.AddChild(card);
        }
        else
        {
            var section = LauncherControls.Section(
                LauncherText.Pick($"Available backups ({backups.Count})", $"可用备份（{backups.Count}）"), out var rows,
                LauncherText.Pick(
                    "Restoring any backup automatically saves a copy of your current saves first, so you can always go back.",
                    "恢复任意备份前都会自动保存当前存档的副本，随时可以回退。"));
            for (int i = 0; i < backups.Count; i++)
            {
                var entry = backups[i];
                if (i > 0) rows.AddChild(LauncherControls.InsetDivider(134));
                string id = entry.Id;
                string title = SaveBackupStore.DescribeKind(entry.Kind);
                string subtitle = LauncherText.Pick(
                    $"{entry.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm} - {entry.Profiles} {(entry.Profiles == 1 ? "profile" : "profiles")}, {entry.FinishedRuns} runs",
                    $"{entry.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm} · {entry.Profiles} 个存档槽，{entry.FinishedRuns} 局对局");
                string size = AppStorage.FormatBytes(entry.TotalBytes);
                var (well, glyph) = BackupIconStyle(entry.Kind);
                var row = LauncherControls.MakeGroupedRow(
                    id, title, subtitle, size, LauncherTheme.InkSecondary,
                    LauncherIconKind.Backup, well, glyph, disclosure: true, destructive: false,
                    () => BackupSelected?.Invoke(id), out var rowBtn);
                rows.AddChild(row);
                _dynamicButtons.Add(rowBtn);
            }
            _backupsSection.AddChild(section);
        }

        Show(null, "", form: false, navTitle: LauncherText.Pick("Save backups", "存档备份"), visible: [_backupsSection, _back]);
        _lastDynamicRebuild = () => ShowBackups(backups, canShare, canImport);
    }

    public void ShowBackupDetail(SaveBackupEntry entry)
    {
        _dynamicButtons.Clear();
        ClearChildren(_backupsSection);

        var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Pass };
        card.AddThemeStyleboxOverride("panel", LauncherTheme.CardBox(padX: 34, padY: 30));
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 18);

        var title = LauncherTheme.Text(SaveBackupStore.DescribeKind(entry.Kind), LauncherTheme.BodyStrong, LauncherTheme.CardTitleSize, LauncherTheme.Ink);
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(title);
        box.AddChild(LauncherTheme.Text(entry.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            LauncherTheme.Figures, LauncherTheme.SmallSize, LauncherTheme.InkSecondary));

        var stats = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        stats.AddThemeConstantOverride("separation", 16);
        stats.AddChild(StatCell(LauncherText.Pick("Files", "文件数"), entry.Files.ToString()));
        stats.AddChild(StatCell(LauncherText.Pick("Profiles", "存档槽"), entry.Profiles.ToString()));
        stats.AddChild(StatCell(LauncherText.Pick("Size", "大小"), AppStorage.FormatBytes(entry.TotalBytes)));
        box.AddChild(stats);

        string device = LauncherTheme.DeviceNoun();
        string note = entry.Kind switch
        {
            SaveBackupKind.BeforeCloudSend => LauncherText.Pick(
                $"This backup holds the Steam Cloud files that were replaced during a Send. Restoring puts them back on this {device}; use Send afterward if you also want to push them to Steam Cloud.",
                $"此备份保存了发送时被替换的 Steam 云端文件。恢复后会写回此 {device}；若也想同步回云端，请在恢复后再点一次“发送”。"),
            SaveBackupKind.BeforeModdedSync => LauncherText.Pick(
                $"Restoring replaces only your modded saves folder. Your standard saves and settings on this {device} stay untouched.",
                $"恢复后仅会替换模组存档目录，此 {device} 上的原版存档与设置保持不变。"),
            _ => LauncherText.Pick(
                $"Restoring replaces the saves on this {device} while keeping your settings. Your current saves are backed up first.",
                $"恢复后将替换此 {device} 上的存档并保留设置。恢复前会先自动备份当前存档。"),
        };
        var body = LauncherTheme.Text(note, LauncherTheme.Body, LauncherTheme.SmallSize, LauncherTheme.InkSecondary);
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddThemeConstantOverride("line_spacing", 8);
        box.AddChild(body);

        card.AddChild(box);
        _backupsSection.AddChild(card);

        _backupRestore.Text = LauncherText.Pick(RestoreBackupLabel, "恢复此备份");
        _backupDelete.Text = LauncherText.Pick(DeleteBackupLabel, "删除备份");
        Show(null, "", form: false, navTitle: LauncherText.Pick("Backup details", "备份详情"), visible: [_backupsSection, _backupRestore, _backupDelete, _back]);
        _lastDynamicRebuild = () => ShowBackupDetail(entry);
    }

    private static (Color Well, Color Glyph) BackupIconStyle(SaveBackupKind kind) => kind switch
    {
        SaveBackupKind.Manual or SaveBackupKind.BeforeCloudGet or SaveBackupKind.BeforeCloudSend => (LauncherTheme.Accent, LauncherTheme.OnAccent),
        SaveBackupKind.BeforeUnlockAll => (LauncherTheme.Destructive, LauncherTheme.OnAccent),
        SaveBackupKind.BeforeRestore or SaveBackupKind.BeforeImport => (LauncherTheme.Success, LauncherTheme.OnAccent),
        _ => (LauncherTheme.NeutralWell, LauncherTheme.OnAccent),
    };
}
