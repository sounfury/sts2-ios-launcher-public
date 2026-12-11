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
/// Offers the signed-in player's Steam Cloud saves before the game starts when this device has none of its own,
/// and downloads them incrementally when requested on the Cloud saves screen. Unchanged local files are reused
/// by SHA-1 so large run histories do not re-download from scratch. Any failure leaves local saves untouched.
/// </summary>
public sealed class CloudSaveImportFlow
{
    private readonly LauncherView _view;
    private readonly SteamLoginSession _login;

    public CloudSaveImportFlow(LauncherView view, SteamLoginSession login)
    {
        _view = view;
        _login = login;
    }

    public async Task OfferAsync(CancellationToken attempt)
    {
        string userRoot = ProjectSettings.GlobalizePath("user://");
        var imports = new SaveImportStore(userRoot);
        string account = _login.SteamId.ToString();
        string device = LauncherTheme.DeviceNoun();
        PendingSaveImport? pending;
        try { pending = await Task.Run(() => imports.FindPending(account), attempt); }
        catch (Exception error) when (error is InvalidDataException or IOException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            GD.PushError("Staged save import rejected: " + error.Message);
            await AskAsync(LauncherText.Pick(
                $"Saves were copied to this {device} but could not be verified, so they will not be used.\nThe saves already on this {device} are unchanged.",
                $"复制到此 {device} 的存档未能通过校验，因此不会被使用。\n此 {device} 上原有的存档未受影响。"),
                LauncherText.Pick("Continue", "继续"), null, attempt);
            return;
        }
        if (pending == null)
        {
            bool hasSaves;
            try { hasSaves = await Task.Run(() => imports.HasSaves(account), attempt); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                GD.PushError("Could not tell whether this device has saves, so Steam Cloud's are not offered: " + error.Message);
                return;
            }
            if (hasSaves) GD.Print("Steam Cloud saves not offered: this device has saves. Get and Send are on the Cloud saves screen.");
            else
            {
                _view.ShowProgress(LauncherText.Pick("Checking Steam Cloud for saves...", "正在检查 Steam 云存档..."), -1, canGoBack: true);
                await DownloadAsync(imports, onRequest: false, attempt);
            }
            return;
        }
        string found = LauncherText.Pick(
            $"Steam Cloud saves are ready on this {device}: {pending.Profiles} profiles, {pending.FinishedRuns} finished runs"
            + (pending.LastChangedUtc is { } changed ? $", last played {changed:yyyy-MM-dd}." : ".")
            + $"\nUsing them replaces the saves on this {device}. Previous saves are kept in a backup.",
            $"Steam 云存档已准备就此 {device} 导入：{pending.Profiles} 个存档槽，{pending.FinishedRuns} 局已完成对局"
            + (pending.LastChangedUtc is { } changedZh ? $"，最近游玩于 {changedZh:yyyy-MM-dd}。" : "。")
            + $"\n使用后将替换此 {device} 上的存档，原有存档会自动备份。");
        if (await AskAsync(found,
            LauncherText.Pick("Use my Steam Cloud saves", "使用 Steam 云存档"),
            LauncherText.Pick($"Keep the saves on this {device}", $"保留此 {device} 上的存档"), attempt))
        {
            string backup = await Task.Run(() => imports.Apply(pending, DateTime.UtcNow), attempt);
            GD.Print("Save import applied: ", pending.Files, " files; previous saves moved to ", Path.GetFileName(backup));
        }
        else
        {
            await Task.Run(() => imports.Decline(pending), attempt);
            GD.Print("Save import declined; the saves on this device are unchanged.");
        }
    }

    public async Task<(Notice? Result, string? Status)> GetAsync(CancellationToken attempt)
    {
        _view.ShowProgress(LauncherText.Pick("Checking Steam Cloud for saves...", "正在检查 Steam 云存档..."), -1, canGoBack: true);
        var imports = new SaveImportStore(ProjectSettings.GlobalizePath("user://"));
        return await DownloadAsync(imports, onRequest: true, attempt);
    }

    private static string Downloaded => LauncherText.Pick("Saves downloaded", "存档已下载");
    private static string NotDownloaded => LauncherText.Pick("Saves not downloaded", "未能下载存档");
    private static string Unchanged => LauncherText.Pick("Your local saves were not changed.", "你的本地存档未做更改。");

    private static Notice InSyncResult(SaveImportStore imports, string account)
    {
        string same = LauncherText.Pick(
            "Your local saves already match Steam Cloud, so nothing needed to be downloaded.",
            "你的本地存档与 Steam 云存档完全一致，无需下载。");
        try
        {
            if (imports.ModdedMatchesSynced(account)) return Notice.Success(LauncherText.Pick("Already up to date", "已是最新"), same);
            string? backup = imports.CopySyncedToModded(account, DateTime.UtcNow);
            GD.Print("Steam Cloud saves already here; copied to modded saves", backup != null ? "; previous ones kept in " + Path.GetFileName(backup) : "", ".");
            return Notice.Success(
                LauncherText.Pick("Modded saves updated", "模组存档已更新"),
                same + LauncherText.Pick(" Your modded saves were updated to match, and the previous modded saves were backed up.", " 已同步更新模组存档，原模组存档已备份。"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            GD.PushError("The saves could not be copied to modded saves: " + error.Message);
            return Notice.Failure(
                LauncherText.Pick("Modded saves not updated", "模组存档未更新"),
                same + LauncherText.Pick(" The modded saves folder could not be updated (" + error.GetType().Name + ").", $" 无法更新模组存档目录（{error.GetType().Name}）。"));
        }
    }

    private async Task<(Notice? Result, string? Status)> DownloadAsync(SaveImportStore imports, bool onRequest, CancellationToken attempt)
    {
        string account = _login.SteamId.ToString();
        var connection = _login.Connection;
        connection.SuspendIdleTimeout();
        try
        {
            using var cloud = new CloudClient(connection, GodotSteamLogger.Instance);
            var downloader = new CloudSaveDownloader(cloud);
            List<CloudFileInfo> saves;
            try
            {
                var all = await Task.Run(() => downloader.ListAsync(attempt, retry: onRequest), attempt).WaitAsync(attempt);
                saves = all.Where(file => SaveImportStore.IsImportable(file.Name)).ToList();
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                GD.PushError("Steam Cloud saves could not be listed: " + error.GetType().Name + ": " + error.Message);
                return onRequest
                    ? (Notice.Failure(NotDownloaded, CloudDiagnostics.Describe(error, "listing", LauncherTheme.DeviceNoun()) + " " + Unchanged), null)
                    : default;
            }
            if (saves.Count == 0)
                return onRequest
                    ? (Notice.Success(
                        LauncherText.Pick("No cloud saves found", "未找到云存档"),
                        LauncherText.Pick("Steam Cloud has no saves for this account yet. ", "Steam 云端尚无此账号的存档。") + Unchanged), null)
                    : default;

            string fingerprint = SaveImportStore.Fingerprint(saves.Select(file => (file.Name, file.Sha1Hex)));
            if (!onRequest && imports.WasOffered(account, fingerprint)) return default;

            IReadOnlyList<SaveFileState> local = [];
            CloudSaveComparison? comparison = null;
            if (onRequest)
            {
                try
                {
                    local = await Task.Run(() => imports.ListSaves(account), attempt);
                    comparison = CloudSaveComparison.Compare(local, saves.Select(file => new SaveFileState(file.Name, file.Sha1Hex, file.Size, file.Timestamp)));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    GD.PushError("The saves could not be compared, asking without the table: " + error.Message);
                }
                if (comparison is { InSync: true })
                    return (await Task.Run(() => InSyncResult(imports, account), attempt), null);
            }

            var (profiles, finishedRuns) = SaveImportStore.Describe(saves.Select(file => file.Name));
            var localByName = local.ToDictionary(file => file.Name, StringComparer.Ordinal);
            int toFetchCount = saves.Count(file => !MatchesLocal(file, localByName));
            int reusedCount = saves.Count - toFetchCount;

            string device = LauncherTheme.DeviceNoun();
            string question = LauncherText.Pick(
                $"Steam Cloud holds {profiles} {(profiles == 1 ? "profile" : "profiles")} and {finishedRuns} finished {(finishedRuns == 1 ? "run" : "runs")} (last played {saves.Max(file => file.Timestamp).ToLocalTime():yyyy-MM-dd HH:mm}).\n"
                + (reusedCount > 0
                    ? $"Download {toFetchCount} changed {(toFetchCount == 1 ? "file" : "files")} ({reusedCount} unchanged kept locally)? "
                    : $"Download {saves.Count} {(saves.Count == 1 ? "file" : "files")} to this {device}? ")
                + "Your current saves are copied to a backup first.",
                $"Steam 云端包含 {profiles} 个存档槽和 {finishedRuns} 局已完成对局（最近游玩于 {saves.Max(file => file.Timestamp).ToLocalTime():yyyy-MM-dd HH:mm}）。\n"
                + (reusedCount > 0
                    ? $"要下载 {toFetchCount} 个有变动的文件（本地 {reusedCount} 个相同文件直接复用）吗？"
                    : $"要下载共 {saves.Count} 个文件到此 {device} 吗？")
                + "覆盖前会先自动备份当前存档。");
            if (comparison is { NewerHere: > 0 } or { OnlyHere: > 0 })
                question += LauncherText.Pick(
                    $"\nCaution: this {device} has {comparison.NewerHere + comparison.OnlyHere} files that are newer or not in Steam Cloud. Send them first if you want to keep them.",
                    $"\n注意：此 {device} 上有 {comparison.NewerHere + comparison.OnlyHere} 个文件比云端更新或仅存在于本机。如需保留，请先发送到 Steam 云存档。");

            if (!await AskAsync(question,
                LauncherText.Pick("Download my Steam Cloud saves", "下载 Steam 云存档"),
                LauncherText.Pick($"Keep the saves on this {device}", $"保留此 {device} 上的存档"),
                attempt, onRequest ? LauncherText.Pick("Cloud saves", "云存档") : null, comparison))
            {
                await Task.Run(() => imports.RememberOffer(account, fingerprint), attempt);
                GD.Print("Steam Cloud saves declined; local saves unchanged.");
                return (null, Unchanged);
            }

            // Incremental Get: download only files whose SHA-1/size differ from local disk.
            var toDownload = saves.Where(file => !MatchesLocal(file, localByName)).ToList();
            var reused = saves.Where(file => MatchesLocal(file, localByName)).ToList();

            string? staged = null;
            bool applied = false;
            try
            {
                IReadOnlyList<DownloadedCloudFile> downloaded = [];
                if (toDownload.Count > 0)
                {
                    int total = toDownload.Count;
                    _view.ShowProgress(LauncherText.Pick($"Downloading saves from Steam Cloud: 0 of {total}...", $"正在从 Steam 云存档下载：0 / {total}..."), 0.0, canGoBack: true);
                    var progress = new Progress<int>(done =>
                        Callable.From(() =>
                        {
                            if (!attempt.IsCancellationRequested)
                                _view.ShowProgress(LauncherText.Pick($"Downloading saves from Steam Cloud: {done} of {total}...", $"正在从 Steam 云存档下载：{done} / {total}..."), done / (double)total, canGoBack: true);
                        }).CallDeferred());
                    downloaded = await downloader.DownloadAsync(toDownload, progress, attempt);
                }

                _view.ShowProgress(LauncherText.Pick($"Verifying and saving to this {device}...", $"正在校验并保存到此 {device}..."), -1, canGoBack: false);
                var stagedFiles = new List<StagedSave>(saves.Count);
                foreach (var file in downloaded)
                    stagedFiles.Add(new StagedSave(file.Name, file.Content, file.Sha1Hex, file.Timestamp.ToUnixTimeSeconds()));
                if (reused.Count > 0)
                {
                    await Task.Run(() =>
                    {
                        foreach (var file in reused)
                        {
                            byte[] bytes = imports.ReadSave(account, file.Name);
                            string sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(bytes));
                            if (bytes.LongLength != file.Size || !sha.Equals(file.Sha1Hex, StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException($"Local file '{file.Name}' changed during download.");
                            stagedFiles.Add(new StagedSave(file.Name, bytes, sha, file.Timestamp.ToUnixTimeSeconds()));
                        }
                    }, attempt);
                }

                PendingSaveImport pending = await Task.Run(() =>
                {
                    staged = imports.Stage(account, stagedFiles, "Steam Cloud download", DateTime.UtcNow);
                    return imports.FindPending(account) is { } found && found.Directory == staged
                        ? found
                        : throw new InvalidDataException("The downloaded saves could not be verified after staging.");
                }, attempt);

                string backup = await Task.Run(() => imports.Apply(pending, DateTime.UtcNow), attempt);
                applied = true;
                GD.Print($"Steam Cloud saves applied: {pending.Files} files ({toDownload.Count} downloaded, {reused.Count} reused); previous saves moved to {Path.GetFileName(backup)}");
                await Task.Run(() => imports.RememberOffer(account, fingerprint), attempt);
                string summary = reused.Count > 0
                    ? LauncherText.Pick(
                        $"Downloaded {toDownload.Count} changed {(toDownload.Count == 1 ? "file" : "files")} ({reused.Count} unchanged kept locally). Previous saves were backed up.",
                        $"已下载 {toDownload.Count} 个变更文件（本地 {reused.Count} 个一致文件已复用），原有存档已备份。")
                    : LauncherText.Pick(
                        $"Downloaded {pending.Files} {(pending.Files == 1 ? "file" : "files")} from Steam Cloud. Previous saves were backed up.",
                        $"已从 Steam 云存档下载 {pending.Files} 个文件，原有存档已备份。");
                return (Notice.Success(Downloaded, summary), null);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                if (applied)
                {
                    GD.PushError("Steam Cloud saves applied, but the answer could not be remembered: " + error.Message);
                    return (Notice.Success(Downloaded, LauncherText.Pick(
                        $"Your Steam Cloud saves are now on this {device}. Previous saves were backed up.",
                        $"Steam 云存档已应用到此 {device}，原有存档已备份。")), null);
                }
                GD.PushError("Steam Cloud saves could not be downloaded: " + error.GetType().Name + ": " + error.Message);
                try { if (staged != null && Directory.Exists(staged)) Directory.Delete(staged, recursive: true); }
                catch (IOException cleanup) { GD.PushError("The unused download could not be removed: " + cleanup.Message); }
                if (onRequest)
                    return (Notice.Failure(NotDownloaded, CloudDiagnostics.Describe(error, "download", device) + " " + Unchanged), null);
                await AskAsync(CloudDiagnostics.Describe(error, "download", device) + LauncherText.Pick(
                    "\nThe game will start with your local saves and offer Steam Cloud again next time.",
                    "\n游戏将使用本地存档启动，下次启动时会再次询问是否同步云存档。"),
                    LauncherText.Pick("Continue", "继续"), null, attempt);
                return default;
            }
        }
        finally
        {
            connection.ResumeIdleTimeout();
        }
    }

    private static bool MatchesLocal(CloudFileInfo cloudFile, Dictionary<string, SaveFileState> localByName) =>
        localByName.TryGetValue(cloudFile.Name, out var mine) &&
        mine.Size == cloudFile.Size &&
        !string.IsNullOrEmpty(cloudFile.Sha1Hex) &&
        mine.Sha1Hex.Equals(cloudFile.Sha1Hex, StringComparison.OrdinalIgnoreCase);

    private Task<bool> AskAsync(string question, string first, string? second, CancellationToken attempt, string? heading = null,
        CloudSaveComparison? comparison = null) =>
        comparison != null && second != null
            ? _view.AskCloudAsync(comparison, question, first, second, attempt)
            : _view.AskAsync(question, first, second, heading: heading, cancel: attempt);
}
