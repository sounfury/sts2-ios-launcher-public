using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using STS2Mobile.Launcher;
using STS2Mobile.Platform;
using STS2Mobile.Steam.Cloud;

namespace STS2Mobile.FullGame;

/// <summary>
/// Sends local saves (Standard or explicitly chosen Modded profiles) to Steam Cloud when confirmed by the player.
/// Backs up every Steam Cloud file it replaces or removes before writing, never removes run history,
/// reports progress as a fraction and can be cancelled, and says what failed and what the player can do about it.
/// </summary>
public sealed class CloudSaveSendFlow
{
    public const string ConfirmLabel = "Send my saves to Steam Cloud";
    public const string DeclineLabel = "Keep Steam Cloud as it is";
    public const string DryRunLine = "Test mode: Send shows and logs what it would send, and sends nothing.";
    public static string ConfirmLabelText => LauncherText.Pick(ConfirmLabel, "发送我的存档到 Steam 云端");
    public static string DeclineLabelText => LauncherText.Pick(DeclineLabel, "保持 Steam 云存档不变");
    public static string DryRunLineText => LauncherText.Pick(DryRunLine, "演练模式：仅展示并记录将发送的内容，不会真正上传。");
    private static string Sent => LauncherText.Pick("Saves sent", "存档已发送");
    private static string NotSent => LauncherText.Pick("Saves not sent", "未能发送存档");
    private static string Unchanged => LauncherText.Pick("Nothing changed: Steam Cloud is as it was.", "未做任何更改，Steam 云存档保持原样。");
    private readonly LauncherView _view;
    private readonly SteamLoginSession _login;

    public CloudSaveSendFlow(LauncherView view, SteamLoginSession login)
    {
        _view = view;
        _login = login;
    }

    /// <summary><c>STS2_CLOUD_SEND_DRY_RUN=1</c>: everything but the upload calls.</summary>
    public static bool DryRun => OS.GetEnvironment("STS2_CLOUD_SEND_DRY_RUN") == "1";

    public Task<(Notice? Result, string? Status)> SendAsync(CancellationToken attempt) => SendAsync(SaveSetKind.Standard, attempt);

    public async Task<(Notice? Result, string? Status)> SendAsync(SaveSetKind sourceSet, CancellationToken attempt)
    {
        bool dryRun = DryRun;
        string account = _login.SteamId.ToString();
        var imports = new SaveImportStore(ProjectSettings.GlobalizePath("user://"));
        _view.ShowProgress(LauncherText.Pick("Comparing local saves with Steam Cloud...", "正在比对本地存档与 Steam 云存档..."), -1, canGoBack: true);

        IReadOnlyList<SaveFileState> local;
        try { local = await Task.Run(() => imports.ListSaves(account, sourceSet), attempt); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            GD.PushError("Local saves could not be read: " + error.Message);
            return (Notice.Failure(NotSent, LauncherText.Pick(
                $"Local saves could not be read ({error.GetType().Name}). Nothing was sent.",
                $"无法读取本地存档（{error.GetType().Name}），未发送任何文件。")), null);
        }
        if (local.Count == 0)
        {
            string setLabel = sourceSet == SaveSetKind.Modded ? LauncherText.Pick("modded saves", "模组存档") : LauncherText.Pick("saves", "存档");
            return (Notice.Failure(NotSent, LauncherText.Pick(
                $"This {LauncherTheme.DeviceNoun()} has no {setLabel} for this account yet, so there is nothing to send. Steam Cloud is as it was.",
                $"此 {LauncherTheme.DeviceNoun()} 上尚无该账号的{setLabel}，无需发送。Steam 云存档保持原样。")), null);
        }

        var connection = _login.Connection;
        connection.SuspendIdleTimeout();
        try
        {
            using var cloud = new CloudClient(connection, GodotSteamLogger.Instance);
            var downloader = new CloudSaveDownloader(cloud);
            List<CloudFileInfo> listed;
            try
            {
                var all = await Task.Run(() => downloader.ListAsync(attempt), attempt).WaitAsync(attempt);
                listed = all.Where(file => SaveImportStore.IsImportable(file.Name)).ToList();
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                GD.PushError("Steam Cloud saves could not be listed: " + error.GetType().Name + ": " + error.Message);
                return (Notice.Failure(NotSent, CloudDiagnostics.Describe(error, "listing", LauncherTheme.DeviceNoun()) + LauncherText.Pick(" Nothing was sent.", " 未发送任何文件。")), null);
            }

            var comparison = CloudSaveComparison.Compare(local, listed.Select(ToState));
            if (comparison.NothingToSend)
            {
                GD.Print("Cloud send: nothing to send.");
                return (NothingToSendNotice(comparison), null);
            }

            if (!await AskAsync(comparison, Question(comparison, dryRun, sourceSet), attempt))
            {
                GD.Print("Cloud send declined; Steam Cloud is unchanged.");
                return (null, Unchanged);
            }

            // Keep Steam Cloud's copies of every file this Send replaces or removes before writing anything.
            var replaced = new HashSet<string>(comparison.ToSend.Concat(comparison.ToRemove), StringComparer.Ordinal);
            var backedUp = listed.Where(file => replaced.Contains(file.Name)).ToList();
            if (backedUp.Count > 0)
            {
                int backupTotal = backedUp.Count;
                _view.ShowProgress(LauncherText.Pick(
                    $"Backing up {backupTotal} Steam Cloud {Files(backupTotal)} first: 0 of {backupTotal}...",
                    $"正在先备份 {backupTotal} 个 Steam 云端文件：0 / {backupTotal}..."), 0.0, canGoBack: true);
                var progress = new Progress<int>(done =>
                    Callable.From(() =>
                    {
                        if (!attempt.IsCancellationRequested)
                            _view.ShowProgress(LauncherText.Pick(
                                $"Backing up {backupTotal} Steam Cloud {Files(backupTotal)} first: {done} of {backupTotal}...",
                                $"正在先备份 {backupTotal} 个 Steam 云端文件：{done} / {backupTotal}..."), done / (double)backupTotal, canGoBack: true);
                    }).CallDeferred());
                try
                {
                    var copies = await downloader.DownloadAsync(backedUp, progress, attempt);
                    string backup = await Task.Run(() => imports.BackUpCloud(account,
                        copies.Select(file => new StagedSave(file.Name, file.Content, file.Sha1Hex, file.Timestamp.ToUnixTimeSeconds())).ToList(),
                        DateTime.UtcNow), attempt);
                    GD.Print("Cloud send: Steam Cloud's copies of ", copies.Count, " files kept in ", Path.GetFileName(backup));
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    GD.PushError("Steam Cloud's copies could not be backed up before Send: " + error.GetType().Name + ": " + error.Message);
                    return (Notice.Failure(NotSent, LauncherText.Pick(
                        "Could not back up Steam Cloud's existing files first: ",
                        "无法先备份 Steam 云端现有文件：") + CloudDiagnostics.Describe(error, "backup download", LauncherTheme.DeviceNoun()) + LauncherText.Pick(" Nothing was sent.", " 未发送任何文件。")), null);
                }
            }

            var states = local.ToDictionary(file => file.Name, StringComparer.Ordinal);
            List<CloudUpload> uploads;
            try
            {
                uploads = await Task.Run(() =>
                {
                    var list = new List<CloudUpload>(comparison.ToSend.Count);
                    foreach (string name in comparison.ToSend)
                    {
                        byte[] content = imports.ReadSave(account, name, sourceSet);
                        if (!Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(content)).Equals(states[name].Sha1Hex, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("A save changed after it was compared: " + name);
                        list.Add(new CloudUpload(name, content, states[name].Time));
                    }
                    return list;
                }, attempt);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                GD.PushError("Cloud send stopped before writing: " + error.Message);
                return (Notice.Failure(NotSent, LauncherText.Pick(
                    "Local saves changed or could not be read while preparing the upload, so nothing was sent. Try again.",
                    "准备上传期间本地存档发生变化或无法读取，未发送任何文件，请重试。")), null);
            }

            if (dryRun)
            {
                foreach (var file in uploads) GD.Print($"Cloud send (dry run): would write {file.Name} ({file.Content.Length} bytes, changed {file.Timestamp:yyyy-MM-dd HH:mm:ss}Z)");
                foreach (string name in comparison.ToRemove) GD.Print($"Cloud send (dry run): would remove {name}");
                return (Notice.Success(LauncherText.Pick("Dry run: nothing sent", "演练模式：未发送"),
                    LauncherText.Pick(
                        $"A Send would write {uploads.Count} {Files(uploads.Count)} to Steam Cloud and remove {comparison.ToRemove.Count}. Nothing was sent."
                        + (backedUp.Count > 0 ? $" Steam Cloud's copies of {backedUp.Count} {Files(backedUp.Count)} were backed up on this {LauncherTheme.DeviceNoun()}." : ""),
                        $"本次操作将向 Steam 云端写入 {uploads.Count} 个文件并移除 {comparison.ToRemove.Count} 个文件（当前为演练模式，未实际发送）。"
                        + (backedUp.Count > 0 ? $"已在此 {LauncherTheme.DeviceNoun()} 上备份了 {backedUp.Count} 个云端文件。" : ""))), null);
            }
            if (ConfirmedByAutoTap && OS.GetEnvironment("STS2_CLOUD_SEND_REAL") != "1")
            {
                GD.PushError("Cloud send refused: the confirmation is pressed by STS2_AUTO_TAP and STS2_CLOUD_SEND_REAL is not set.");
                return (Notice.Failure(NotSent, "A test run pressed the confirmation, and a real Send needs a person or STS2_CLOUD_SEND_REAL=1. Nothing was sent."), null);
            }

            int total = uploads.Count + comparison.ToRemove.Count;
            _view.ShowProgress(LauncherText.Pick($"Uploading saves to Steam Cloud: 0 of {total}...", $"正在上传存档到 Steam 云端：0 / {total}..."), 0.0, canGoBack: true);
            var sending = new Progress<int>(done =>
                Callable.From(() =>
                {
                    if (!attempt.IsCancellationRequested)
                        _view.ShowProgress(LauncherText.Pick($"Uploading saves to Steam Cloud: {done} of {total}...", $"正在上传存档到 Steam 云端：{done} / {total}..."), done / (double)Math.Max(total, 1), canGoBack: true);
                }).CallDeferred());
            try
            {
                var result = await new CloudSaveUploader(cloud).SendAsync(uploads, comparison.ToRemove, sending, attempt);
                GD.Print($"Cloud send finished: {result.Written} written, {result.AlreadyThere} already there, {result.Removed} removed.");
                return (SentNotice(result, backedUp.Count, sourceSet), null);
            }
            catch (CloudSendException error)
            {
                Exception cause = error.InnerException ?? error;
                GD.PushError("Cloud send stopped: " + cause.GetType().Name + ": " + cause.Message);
                return (StoppedNotice(error.Done, uploads.Count, comparison.ToRemove.Count, cause, backedUp.Count), null);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                GD.PushError("Cloud send failed before writing: " + error.GetType().Name + ": " + error.Message);
                return (Notice.Failure(NotSent, CloudDiagnostics.Describe(error, "upload", LauncherTheme.DeviceNoun()) + LauncherText.Pick(" Nothing was sent.", " 未发送任何文件。")), null);
            }
        }
        finally
        {
            connection.ResumeIdleTimeout();
        }
    }

    public static string Question(CloudSaveComparison comparison, bool dryRun, SaveSetKind sourceSet = SaveSetKind.Standard)
    {
        string device = LauncherTheme.DeviceNoun();
        var lines = new List<string>();
        string fromLabel = sourceSet == SaveSetKind.Modded
            ? LauncherText.Pick("your Modded saves", "你的模组存档")
            : LauncherText.Pick($"this {device}", $"此 {device}");
        string write = LauncherText.Pick(
            $"This writes {comparison.ToSend.Count} {Files(comparison.ToSend.Count)} from {fromLabel} to Steam Cloud",
            $"这将把{fromLabel}中的 {comparison.ToSend.Count} 个文件写入 Steam 云存档");
        if (comparison.ToRemove.Count > 0)
            write += LauncherText.Pick(
                $", and removes {comparison.ToRemove.Count} no longer present here ({Names(comparison.ToRemove)})",
                $"，并移除本机已不存在的 {comparison.ToRemove.Count} 个云端文件（{Names(comparison.ToRemove)}）");
        lines.Add(write + LauncherText.Pick(".", "。"));
        if (sourceSet == SaveSetKind.Modded)
            lines.Add(LauncherText.Pick(
                "Caution: you are uploading Modded save profiles to Steam Cloud's main save slots. If you used content mods, those saves may not open in an unmodded PC game.",
                "注意：你正在将模组存档上传至 Steam 云端的主存档槽位。若使用了内容类模组，这些存档可能无法在未装模组的电脑端游戏中打开。"));
        if (comparison.NewerInCloud > 0)
            lines.Add(LauncherText.Pick(
                $"Steam Cloud has a newer copy of {comparison.NewerInCloud} {(comparison.NewerInCloud == 1 ? "file" : "files")} (for example from playing on a computer). Sending replaces {(comparison.NewerInCloud == 1 ? "it" : "them")}.",
                $"Steam 云端有 {comparison.NewerInCloud} 个文件比本机更新（例如在电脑上游玩过），发送将会覆盖它们。"));
        lines.Add(LauncherText.Pick(
            $"Steam Cloud's existing copies of changed files are backed up on this {device} first. Run history is never removed.",
            $"发送前会先在此 {device} 上备份将被改动的云端文件。历史对局记录不会被删除。"));
        if (dryRun) lines.Add(DryRunLineText);
        return string.Join("\n", lines);
    }

    public static Notice NothingToSendNotice(CloudSaveComparison comparison) => Notice.Success(
        LauncherText.Pick("Nothing to send", "无需发送"),
        LauncherText.Pick(
            "Steam Cloud already matches these local saves, so nothing was sent."
            + (comparison.KeptInCloud > 0 ? $" Steam Cloud also holds {comparison.KeptInCloud} extra {Files(comparison.KeptInCloud)} that stay untouched." : ""),
            "Steam 云存档已与本地存档一致，无需发送。"
            + (comparison.KeptInCloud > 0 ? $"云端另有 {comparison.KeptInCloud} 个额外文件保持不变。" : "")));

    public static Notice SentNotice(CloudSendResult result, int backedUp, SaveSetKind sourceSet = SaveSetKind.Standard) => Notice.Success(Sent,
        LauncherText.Pick(
            $"Uploaded {(sourceSet == SaveSetKind.Modded ? "Modded saves " : "")}to Steam Cloud: {result.Written} {Files(result.Written)} written"
            + (result.AlreadyThere > 0 ? $", {result.AlreadyThere} already up to date" : "")
            + (result.Removed > 0 ? $", {result.Removed} removed" : "") + "."
            + (backedUp > 0 ? $" Previous Steam Cloud copies were backed up on this {LauncherTheme.DeviceNoun()}." : ""),
            $"已上传{(sourceSet == SaveSetKind.Modded ? "模组存档" : "存档")}至 Steam 云端：写入 {result.Written} 个"
            + (result.AlreadyThere > 0 ? $"，{result.AlreadyThere} 个已是最新" : "")
            + (result.Removed > 0 ? $"，移除 {result.Removed} 个" : "") + "。"
            + (backedUp > 0 ? $"之前的云端副本已备份在此 {LauncherTheme.DeviceNoun()} 上。" : "")));

    public static Notice StoppedNotice(CloudSendResult done, int uploads, int removals, Exception cause, int backedUp)
    {
        int written = done.Written + done.AlreadyThere;
        string progress = written == 0 && done.Removed == 0
            ? LauncherText.Pick("No files were written before the upload stopped.", "上传中断前尚未写入任何文件。")
            : LauncherText.Pick(
                $"Uploaded {written} of {uploads} {Files(uploads)}" + (removals > 0 ? $" and removed {done.Removed} of {removals}" : "") + " before stopping.",
                $"中断前已上传 {written} / {uploads} 个文件" + (removals > 0 ? $"、移除 {done.Removed} / {removals} 个" : "") + "。");
        return Notice.Failure(NotSent, progress + " " + CloudDiagnostics.Describe(cause, "upload", LauncherTheme.DeviceNoun())
            + (backedUp > 0 ? LauncherText.Pick(" Previous Steam Cloud copies are safe in Save backups.", " 之前的云端副本已安全保存在“存档备份”中。") : ""));
    }

    private static SaveFileState ToState(CloudFileInfo file) => new(file.Name, file.Sha1Hex, file.Size, file.Timestamp);

    private static string Files(int count) => count == 1 ? "file" : "files";

    private static string Names(IReadOnlyList<string> names) =>
        string.Join(", ", names.Take(3)) + (names.Count > 3 ? LauncherText.Pick($" and {names.Count - 3} more", $" 等另外 {names.Count - 3} 个") : "");

    private static bool ConfirmedByAutoTap =>
        (OS.GetEnvironment("STS2_AUTO_TAP") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).Contains(ConfirmLabel);

    private Task<bool> AskAsync(CloudSaveComparison comparison, string question, CancellationToken attempt) =>
        _view.AskCloudAsync(comparison, question, ConfirmLabelText, DeclineLabelText, attempt);
}
