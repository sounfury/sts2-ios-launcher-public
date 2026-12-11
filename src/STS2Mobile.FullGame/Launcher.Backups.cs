using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using STS2Mobile.Launcher;
using STS2Mobile.Platform;

namespace STS2Mobile.FullGame;

/// <summary>
/// In-app Save Backups viewer, manual backups, validated zip save export/import, safe restore
/// (always creates a safety backup first), and backup deletion. Reachable from both Cloud saves and Tools.
/// </summary>
public partial class Launcher
{
    private bool _savePicking;
    private bool _saveImporting;
    private BackupsOrigin _backupsOrigin = BackupsOrigin.CloudSaves;
    private IReadOnlyList<SaveBackupEntry> _backupsList = [];
    private SaveBackupEntry? _selectedBackup;

    private void WireBackups()
    {
        _view.BackupsRequested += origin =>
        {
            _backupsOrigin = origin;
            _view.SetNotice(null);
            OpenBackupsAsync().FireAndForget("Save backups");
        };
        _view.BackupNowRequested += () => RunAsync(null, "", _ => Task.CompletedTask, CreateManualBackupAsync).FireAndForget("Manual backup");
        _view.SaveExportRequested += () => RunAsync(null, "", _ => Task.CompletedTask, ExportSavesAsync).FireAndForget("Export saves");
        _view.SaveImportRequested += PickSavesArchive;
        _view.BackupSelected += SelectBackup;
        _view.BackupRestoreRequested += () => RunAsync(null, "", _ => Task.CompletedTask, RestoreSelectedBackupAsync).FireAndForget("Restore backup");
        _view.BackupDeleteRequested += () => RunAsync(null, "", _ => Task.CompletedTask, DeleteSelectedBackupAsync).FireAndForget("Delete backup");
    }

    private bool BackupsBack()
    {
        if (_subScreen != SubScreen.Backups) return false;
        _view.SetNotice(null);
        if (_selectedBackup != null)
        {
            _selectedBackup = null;
            _view.ShowBackups(_backupsList, ShareSheet.Available, FilesPicker.Available);
            return true;
        }
        _subScreen = SubScreen.None;
        if (_backupsOrigin == BackupsOrigin.CloudSaves) OpenCloudSavesAsync().FireAndForget("Cloud saves");
        else OpenToolsAsync().FireAndForget("Tools");
        return true;
    }

    private async Task OpenBackupsAsync(bool preserveNotice = false)
    {
        int generation = ++_screenGeneration;
        string userRoot = ProjectSettings.GlobalizePath("user://");
        string? account = TryAccountId();
        if (account == null)
        {
            EnterSubScreen(SubScreen.Backups);
            _selectedBackup = null;
            if (!preserveNotice) _view.SetNotice(null);
            _backupsList = [];
            _view.ShowBackups(_backupsList, ShareSheet.Available, FilesPicker.Available);
            return;
        }
        IReadOnlyList<SaveBackupEntry> backups;
        Notice? failure = null;
        try
        {
            backups = await Task.Run(() => new SaveBackupStore(userRoot).List(account));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            GD.PushError("Could not read save backups: " + error.Message);
            backups = [];
            failure = Notice.Failure(
                LauncherText.Pick("Backups unavailable", "无法读取备份"),
                LauncherText.Pick("Local save backups could not be listed (" + error.GetType().Name + ").", $"无法列出本地存档备份（{error.GetType().Name}）。"));
        }
        if (generation != _screenGeneration || _gameStarted) return;
        EnterSubScreen(SubScreen.Backups);
        _selectedBackup = null;
        _backupsList = backups;
        if (failure != null) _view.SetNotice(failure);
        else if (!preserveNotice) _view.SetNotice(null);
        _view.ShowBackups(_backupsList, ShareSheet.Available, FilesPicker.Available);
    }

    private async Task CreateManualBackupAsync(CancellationToken attempt)
    {
        string? account = TryAccountId();
        if (account == null)
        {
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Cannot back up saves", "无法备份存档"),
                LauncherText.Pick("Sign in to Steam first so the app knows which account's saves to back up.", "请先登录 Steam，以便确定要备份哪个账号的存档。")));
            await OpenBackupsAsync(preserveNotice: true);
            return;
        }
        _view.ShowWorking(LauncherText.Pick("Backing up your saves...", "正在备份你的存档..."));
        string userRoot = ProjectSettings.GlobalizePath("user://");
        try
        {
            var entry = await Task.Run(() => new SaveBackupStore(userRoot).CreateManualBackup(account, DateTime.UtcNow), attempt);
            if (entry == null)
            {
                _view.SetNotice(Notice.Failure(
                    LauncherText.Pick("No saves to back up", "没有可备份的存档"),
                    LauncherText.Pick($"There are no saves for this account on this {LauncherTheme.DeviceNoun()} yet.", $"此 {LauncherTheme.DeviceNoun()} 上尚无该账号的存档。")));
            }
            else
            {
                GD.Print($"Manual save backup created: {entry.Id} ({entry.Files} files, {entry.TotalBytes} bytes).");
                _view.SetNotice(Notice.Success(
                    LauncherText.Pick("Backup created", "备份已创建"),
                    LauncherText.Pick(
                        $"Saved {entry.Files} {(entry.Files == 1 ? "file" : "files")} ({entry.Profiles} {(entry.Profiles == 1 ? "profile" : "profiles")}).",
                        $"已备份 {entry.Files} 个文件（{entry.Profiles} 个存档槽）。")));
            }
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            GD.PushError("Manual save backup failed: " + error);
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Backup failed", "备份失败"),
                LauncherText.Pick($"Could not create a backup ({error.GetType().Name}).", $"无法创建备份（{error.GetType().Name}）。")));
        }
        await OpenBackupsAsync(preserveNotice: true);
    }

    private async Task ExportSavesAsync(CancellationToken attempt)
    {
        string? account = TryAccountId();
        if (account == null)
        {
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Cannot export saves", "无法导出存档"),
                LauncherText.Pick("Sign in to Steam first so the app knows which account's saves to export.", "请先登录 Steam，以便确定要导出哪个账号的存档。")));
            await OpenBackupsAsync(preserveNotice: true);
            return;
        }
        _view.ShowWorking(LauncherText.Pick("Preparing saves archive...", "正在打包存档文件..."));
        string userRoot = ProjectSettings.GlobalizePath("user://");
        string outputFolder = Path.Combine(Path.GetTempPath(), "shared-saves");
        try
        {
            var result = await Task.Run(() => SaveArchive.Export(userRoot, account, outputFolder, DateTime.UtcNow), attempt);
            if (result == null)
            {
                _view.SetNotice(Notice.Failure(
                    LauncherText.Pick("No saves to export", "没有可导出的存档"),
                    LauncherText.Pick($"There are no saves for this account on this {LauncherTheme.DeviceNoun()} yet.", $"此 {LauncherTheme.DeviceNoun()} 上尚无该账号的存档。")));
            }
            else
            {
                bool shown = ShareSheet.Open(result.ArchivePath);
                GD.Print($"Save archive exported: {Path.GetFileName(result.ArchivePath)} ({result.Files} files, {result.ArchiveBytes} bytes); share sheet opened: {shown}.");
                _view.SetNotice(shown
                    ? Notice.Success(
                        LauncherText.Pick("Export ready", "已准备好导出"),
                        LauncherText.Pick(
                            $"Opened the share sheet for {Path.GetFileName(result.ArchivePath)} ({result.Files} {(result.Files == 1 ? "file" : "files")}).",
                            $"已打开系统分享面板，可保存或发送 {Path.GetFileName(result.ArchivePath)}（共 {result.Files} 个文件）。"))
                    : Notice.Failure(
                        LauncherText.Pick("Saves not shared", "未能分享存档"),
                        LauncherText.Pick("The share sheet could not be shown. Try again.", "无法打开系统分享面板，请重试。")));
            }
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            GD.PushError("Save export failed: " + error);
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Export failed", "导出失败"),
                LauncherText.Pick($"Could not export saves ({error.GetType().Name}).", $"无法导出存档（{error.GetType().Name}）。")));
        }
        await OpenBackupsAsync(preserveNotice: true);
    }

    private void PickSavesArchive()
    {
        if (_savePicking || _saveImporting || _modPicking || _modInstalling || _attempt != null) return;
        _view.SetNotice(null);
        if (TryAccountId() == null)
        {
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Cannot import saves", "无法导入存档"),
                LauncherText.Pick("Sign in to Steam first so the app knows which account to import saves into.", "请先登录 Steam，以便确定要导入到哪个账号。")));
            return;
        }
        if (!FilesPicker.Open())
        {
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Import not started", "未能开始导入"),
                LauncherText.Pick("The Files picker could not be opened. Try again.", "无法打开文件选择器，请重试。")));
            return;
        }
        _savePicking = true;
    }

    private async Task ImportSavesAsync(string archivePath, CancellationToken attempt)
    {
        _saveImporting = true;
        try
        {
            string? account = TryAccountId();
            if (account == null)
            {
                _view.SetNotice(Notice.Failure(
                    LauncherText.Pick("Cannot import saves", "无法导入存档"),
                    LauncherText.Pick("Sign in to Steam first so the app knows which account to import saves into.", "请先登录 Steam，以便确定要导入到哪个账号。")));
                await OpenBackupsAsync(preserveNotice: true);
                return;
            }

            _view.ShowWorking(LauncherText.Pick("Checking the saves archive...", "正在校验存档压缩包..."));
            SaveArchiveInspection inspection;
            try
            {
                inspection = await Task.Run(() => SaveArchive.Inspect(archivePath), attempt);
            }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                GD.Print("Save archive refused: ", error.Message);
                _view.SetNotice(Notice.Failure(
                    LauncherText.Pick("Saves not imported", "未导入存档"),
                    error.Message + LauncherText.Pick(" Your current saves were left unchanged.", " 当前存档未做更改。")));
                await OpenBackupsAsync(preserveNotice: true);
                return;
            }

            string accountNote = inspection.ArchiveAccount != null && inspection.ArchiveAccount != account
                ? LauncherText.Pick(
                    "\nThis zip came from a different Steam account folder and will be imported into your current account.",
                    "\n此压缩包来自另一个 Steam 账号目录，将导入到你当前登录的账号中。")
                : "";
            string question = LauncherText.Pick(
                $"Import saves from this zip?\n"
                + $"{inspection.Files} {(inspection.Files == 1 ? "file" : "files")}, {inspection.Profiles} {(inspection.Profiles == 1 ? "profile" : "profiles")}, "
                + $"{inspection.FinishedRuns} finished runs ({AppStorage.FormatBytes(inspection.UncompressedBytes)})"
                + (inspection.HasModded ? ", including modded saves" : "") + "."
                + accountNote
                + "\nYour current saves are automatically backed up first so you can undo this at any time. Your device settings stay unchanged.",
                $"要从此压缩包导入存档吗？\n"
                + $"包含 {inspection.Files} 个文件、{inspection.Profiles} 个存档槽、{inspection.FinishedRuns} 局已完成对局（{AppStorage.FormatBytes(inspection.UncompressedBytes)}）"
                + (inspection.HasModded ? "，含模组存档" : "") + "。"
                + accountNote
                + "\n导入前会自动备份当前存档，随时可以恢复。本机设置保持不变。");

            if (!await AskBackupConfirmAsync(question, LauncherText.Pick("Import saves", "导入存档"), attempt))
            {
                await OpenBackupsAsync();
                return;
            }

            _view.ShowWorking(LauncherText.Pick("Backing up current saves and importing...", "正在备份当前存档并导入..."));
            string userRoot = ProjectSettings.GlobalizePath("user://");
            try
            {
                var result = await Task.Run(() => SaveArchive.Import(userRoot, account, archivePath, DateTime.UtcNow), attempt);
                GD.Print($"Save archive imported: {result.FilesImported} files; safety backup {result.SafetyBackupId ?? "none"}.");
                string safety = result.SafetyBackupId != null
                    ? LauncherText.Pick(" Your previous saves were saved as a new backup.", " 原有存档已保存为新的备份。")
                    : "";
                _view.SetNotice(Notice.Success(
                    LauncherText.Pick("Saves imported", "存档已导入"),
                    LauncherText.Pick($"Imported {result.FilesImported} {(result.FilesImported == 1 ? "file" : "files")}.{safety}", $"已导入 {result.FilesImported} 个文件。{safety}")));
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                GD.PushError("Save archive import failed: " + error);
                _view.SetNotice(Notice.Failure(
                    LauncherText.Pick("Import failed", "导入失败"),
                    LauncherText.Pick(
                        $"The saves archive could not be imported ({error.GetType().Name}). Your current saves were left unchanged.",
                        $"无法导入存档压缩包（{error.GetType().Name}），当前存档未受影响。")));
            }
            await OpenBackupsAsync(preserveNotice: true);
        }
        finally
        {
            _saveImporting = false;
            if (PickedModImport.Discard(archivePath) is { } why) GD.PushWarning("Picked save archive copy not removed: " + why);
        }
    }

    private void SelectBackup(string id)
    {
        _view.SetNotice(null);
        _selectedBackup = _backupsList.FirstOrDefault(entry => entry.Id == id);
        if (_selectedBackup != null) _view.ShowBackupDetail(_selectedBackup);
        else _view.ShowBackups(_backupsList, ShareSheet.Available, FilesPicker.Available);
    }

    private async Task RestoreSelectedBackupAsync(CancellationToken attempt)
    {
        if (_selectedBackup is not { } entry) return;
        string? account = TryAccountId();
        if (account == null)
        {
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Cannot restore", "无法恢复"),
                LauncherText.Pick("Sign in to Steam first so the app knows which account's saves to restore.", "请先登录 Steam，以便确定要恢复哪个账号的存档。")));
            _view.ShowBackupDetail(entry);
            return;
        }

        string question = LauncherText.Pick(
            $"Restore \"{SaveBackupStore.DescribeKind(entry.Kind)}\" from {entry.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm}?\n"
            + "Your current saves are automatically backed up first so you can undo this at any time. Your device settings stay unchanged.",
            $"要恢复“{SaveBackupStore.DescribeKind(entry.Kind)}”（{entry.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm}）吗？\n"
            + "恢复前会自动备份你当前的存档，随时可以撤回。本机设置不受影响。");
        if (!await AskBackupConfirmAsync(question, LauncherText.Pick("Restore backup", "恢复备份"), attempt))
        {
            _view.ShowBackupDetail(entry);
            return;
        }

        _view.ShowWorking(LauncherText.Pick("Backing up current saves and restoring...", "正在备份当前存档并恢复..."));
        string userRoot = ProjectSettings.GlobalizePath("user://");
        try
        {
            var result = await Task.Run(() => new SaveBackupStore(userRoot).Restore(account, entry.Id, DateTime.UtcNow), attempt);
            GD.Print($"Backup restored: {result.RestoredId} ({result.FilesRestored} files); safety backup {result.SafetyBackupId ?? "none"}.");
            string safety = result.SafetyBackupId != null
                ? LauncherText.Pick(" Your previous saves were saved as a new backup.", " 之前的存档已保存为新备份。")
                : "";
            _view.SetNotice(Notice.Success(
                LauncherText.Pick("Backup restored", "备份已恢复"),
                LauncherText.Pick(
                    $"Restored {result.FilesRestored} {(result.FilesRestored == 1 ? "file" : "files")} from {SaveBackupStore.DescribeKind(entry.Kind)}.{safety}",
                    $"已从“{SaveBackupStore.DescribeKind(entry.Kind)}”恢复 {result.FilesRestored} 个文件。{safety}")));
            await OpenBackupsAsync(preserveNotice: true);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            GD.PushError("Backup restore failed: " + error);
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Restore failed", "恢复失败"),
                LauncherText.Pick(
                    $"The backup could not be restored ({error.GetType().Name}). Your current saves were left unchanged.",
                    $"无法恢复此备份（{error.GetType().Name}），当前存档未受影响。")));
            _view.ShowBackupDetail(entry);
        }
    }

    private async Task DeleteSelectedBackupAsync(CancellationToken attempt)
    {
        if (_selectedBackup is not { } entry) return;
        string question = LauncherText.Pick(
            $"Delete backup \"{SaveBackupStore.DescribeKind(entry.Kind)}\" from {entry.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm}?\n"
            + "This frees disk space and cannot be undone. Your live saves are not affected.",
            $"要删除“{SaveBackupStore.DescribeKind(entry.Kind)}”（{entry.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm}）吗？\n"
            + "删除后可释放空间且无法撤销，但不会影响你当前的正常存档。");
        if (!await AskBackupConfirmAsync(question, LauncherText.Pick("Delete backup", "删除备份"), attempt))
        {
            _view.ShowBackupDetail(entry);
            return;
        }

        string userRoot = ProjectSettings.GlobalizePath("user://");
        try
        {
            await Task.Run(() => new SaveBackupStore(userRoot).Delete(entry.Id), attempt);
            GD.Print("Backup deleted: ", entry.Id);
            _view.SetNotice(Notice.Success(
                LauncherText.Pick("Backup deleted", "备份已删除"),
                LauncherText.Pick(
                    $"Removed backup from {entry.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm}.",
                    $"已删除 {entry.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm} 的备份。")));
            await OpenBackupsAsync(preserveNotice: true);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            GD.PushError("Backup delete failed: " + error);
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Could not delete backup", "未能删除备份"),
                LauncherText.Pick($"The backup could not be deleted ({error.GetType().Name}).", $"删除备份失败（{error.GetType().Name}）。")));
            _view.ShowBackupDetail(entry);
        }
    }

    private Task<bool> AskBackupConfirmAsync(string question, string confirmLabel, CancellationToken attempt) =>
        _view.AskAsync(question, confirmLabel, LauncherText.Pick("Cancel", "取消"), canGoBack: true, heading: LauncherText.Pick("Save backups", "存档备份"), cancel: attempt);
}
