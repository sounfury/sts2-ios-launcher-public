using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using STS2Mobile.GamePatcher;
using STS2Mobile.Launcher;
using STS2Mobile.Platform;
using STS2Mobile.Steam;
using STS2Mobile.Steam.Workshop;

namespace STS2Mobile.FullGame;

/// <summary>
/// Mods from the Steam Workshop: the player's subscriptions, search, a mod by its link or ID, a download that brings the mods it
/// needs, and updates. Everything comes over the signed-in Steam connection and Steam's content servers (NETWORK.md), and each download
/// is installed by the same importer, with the same questions, as a zip from Files.
/// </summary>
public partial class Launcher
{
    private const string WorkshopFolderName = "workshop";
    private static string WorkshopIntro => LauncherText.Pick(
        "Search the Slay the Spire 2 Workshop, list the mods you are subscribed to on Steam, or paste a mod's Workshop link or ID.",
        "搜索《杀戮尖塔 2》创意工坊、查看你在 Steam 上订阅的模组，或粘贴模组的创意工坊链接 / ID。");
    private CancellationTokenSource? _workshopAttempt;
    private WorkshopAppInfo? _workshopApp;
    private string? _workshopStatus;
    private IReadOnlyList<WorkshopItem> _workshopResults = [];
    // The open item and the items it needs, the item last; null while the list shows.
    private IReadOnlyList<WorkshopItem>? _workshopItem;
    private WorkshopDownloadPlan? _workshopPlan;

    private void WireWorkshop()
    {
        _view.WorkshopRequested += () =>
        {
            _view.SetNotice(null);
            ShowWorkshop();
        };
        _view.WorkshopSearchRequested += text => RunWorkshopAsync(LauncherText.Pick("Searching the Steam Workshop...", "正在搜索 Steam 创意工坊..."), attempt => SearchWorkshopAsync(text, attempt)).FireAndForget("Workshop search");
        _view.WorkshopSubscribedRequested += () => RunWorkshopAsync(LauncherText.Pick("Asking Steam for your subscriptions...", "正在获取你的 Steam 订阅列表..."), ListSubscribedAsync).FireAndForget("Workshop subscriptions");
        _view.WorkshopItemRequested += id => RunWorkshopAsync(LauncherText.Pick("Asking Steam about the mod...", "正在获取模组详情..."), attempt => OpenWorkshopItemAsync(id, attempt)).FireAndForget("Workshop item");
        _view.WorkshopDownloadRequested += () => RunWorkshopAsync(LauncherText.Pick("Getting ready to download...", "正在准备下载..."), DownloadWorkshopItemAsync).FireAndForget("Workshop download");
        _view.WorkshopUpdatesRequested += () => RunWorkshopAsync(LauncherText.Pick("Checking the Steam Workshop for updates...", "正在检查创意工坊模组更新..."), CheckWorkshopUpdatesAsync, () => ShowMods()).FireAndForget("Workshop updates");
    }

    /// <summary>Back from an item goes to the list, and from the list to the Mods screen. False when no Workshop screen is showing.</summary>
    private bool WorkshopBack()
    {
        if (_workshopAttempt != null)
        {
            _workshopAttempt.Cancel();
            return true;
        }
        if (_subScreen != SubScreen.Workshop) return false;
        _view.SetNotice(null);
        if (_workshopItem != null) ShowWorkshop();
        else ShowMods();
        return true;
    }

    private void ShowWorkshop()
    {
        EnterSubScreen(SubScreen.Workshop);
        _workshopItem = null;
        var here = WorkshopItemsHere();
        _view.ShowWorkshop(_workshopStatus ?? WorkshopIntro, _workshopResults.Select(item => new WorkshopRow(item.Id, item.Title, RowLine(item, here), item.Problem != null, here.Contains(item.Id))).ToList());
    }

    /// <summary>The open item, with what downloading it would bring in, or the list when no item is open.</summary>
    private void ShowWorkshopPage()
    {
        if (_workshopItem == null || _workshopApp == null)
        {
            ShowWorkshop();
            return;
        }
        EnterSubScreen(SubScreen.Workshop);
        var item = _workshopItem[^1];
        var records = ModSelectionSettings.Read(LauncherFolder).Workshop;
        var here = records.Values.Select(record => record.Item).ToHashSet();
        var (branch, branchName) = GameBranch();
        var plan = WorkshopDownloadPlan.For(_workshopItem, here, branch, branchName, _workshopApp);
        _workshopPlan = plan;
        var lines = new List<string>();
        if (item.Summary.Length > 0) lines.Add(item.Summary);
        if (item.Problem == null) lines.Add(LauncherText.Pick($"{Size(item.Bytes)}, updated {Date(item.TimeUpdated)}.", $"大小 {Size(item.Bytes)}，更新于 {Date(item.TimeUpdated)}。"));
        string device = LauncherTheme.DeviceNoun();
        var needs = _workshopItem.Take(_workshopItem.Count - 1).ToList();
        if (needs.Count > 0) lines.Add(LauncherText.Pick(
            "Needs " + string.Join(", ", needs.Select(need => here.Contains(need.Id) ? $"{need.Title} (on this {device})" : need.Title)) + ".",
            "前置依赖：" + string.Join("、", needs.Select(need => here.Contains(need.Id) ? $"{need.Title}（已安装）" : need.Title)) + "。"));
        string? download = null;
        if (plan.Refusal != null) lines.Add(plan.Refusal);
        else
        {
            var installed = records.Where(pair => pair.Value.Item == item.Id).ToArray();
            string names = string.Join(", ", installed.Select(pair => pair.Key).Order(StringComparer.Ordinal));
            bool current = installed.Length > 0 && installed[0].Value.Manifest == plan.Downloads[^1].Manifest && plan.RequiredCount == 0;
            if (installed.Length > 0)
                lines.Add(current
                    ? LauncherText.Pick($"This version is on this {device} as {names}.", $"当前版本已安装在此 {device} 上（{names}）。")
                    : LauncherText.Pick(
                        $"On this {device} as {names}. Updating replaces that copy; your saves and the mods' settings are kept.",
                        $"已安装在此 {device} 上（{names}）。更新会替换当前副本，你的存档和模组设置会保留。"));
            if (!current)
            {
                download = installed.Length > 0 ? LauncherText.Pick("Update", "更新模组") : LauncherText.Pick("Download", "下载模组");
                if (plan.RequiredCount > 0) download += LauncherText.Pick(
                    $" with {plan.RequiredCount} required mod{(plan.RequiredCount == 1 ? "" : "s")}",
                    $"（含 {plan.RequiredCount} 个前置模组）");
            }
        }
        _view.ShowWorkshopItem(item.Title, string.Join("\n\n", lines), download);
    }

    /// <summary>One Workshop call or download at a time, with Back to stop it. A failure or a stop lands on <paramref name="landing"/>.</summary>
    private async Task RunWorkshopAsync(string status, Func<CancellationToken, Task> work, Action? landing = null)
    {
        if (_workshopAttempt != null || _modInstalling || _modPicking || _attempt != null) return;
        landing ??= ShowWorkshopPage;
        _view.SetNotice(null);
        if (!_login.HasStoredCredentials)
        {
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Steam Workshop unavailable", "Steam 创意工坊不可用"),
                LauncherText.Pick("Sign in to Steam first.", "请先登录 Steam。")));
            landing();
            return;
        }
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        _workshopAttempt = attempt;
        _view.ShowWorking(status, canGoBack: true);
        try
        {
            await work(attempt.Token);
        }
        catch (OperationCanceledException) when (attempt.IsCancellationRequested && !_stop.IsCancellationRequested)
        {
            landing();
        }
        catch (Exception error)
        {
            GD.PushError("Steam Workshop failed: " + error);
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Steam Workshop", "Steam 创意工坊"),
                error is InvalidDataException or WorkshopRequestException ? error.Message : SignInFailure.Describe(error, LauncherTheme.DeviceNoun())));
            landing();
        }
        finally { _workshopAttempt = null; }
    }

    private async Task SearchWorkshopAsync(string text, CancellationToken attempt)
    {
        text = text.Trim();
        if (WorkshopClient.ParseId(text) is { } id)
        {
            await OpenWorkshopItemAsync(id, attempt);
            return;
        }
        var client = new WorkshopClient(_login.Connection);
        var items = await OffMainThread(() => client.SearchAsync(text), attempt);
        GD.Print($"Workshop search \"{text}\": {items.Count} items.");
        ListWorkshop(items, items.Count == 0
            ? LauncherText.Pick($"Nothing on the Slay the Spire 2 Workshop matches \"{text}\".", $"在《杀戮尖塔 2》创意工坊中未找到与“{text}”匹配的模组。")
            : text.Length == 0
                ? LauncherText.Pick("The most subscribed Slay the Spire 2 mods. Search, or open one to see what it needs.", "最热门的《杀戮尖塔 2》创意工坊模组。可搜索或点开查看详情及依赖。")
                : LauncherText.Pick($"Slay the Spire 2 mods matching \"{text}\".", $"与“{text}”匹配的《杀戮尖塔 2》模组。"));
    }

    private async Task ListSubscribedAsync(CancellationToken attempt)
    {
        var client = new WorkshopClient(_login.Connection);
        var items = await OffMainThread(client.GetSubscribedAsync, attempt);
        GD.Print($"Workshop subscriptions: {items.Count} items.");
        ListWorkshop(items, items.Count == 0
            ? LauncherText.Pick("This Steam account is not subscribed to any Slay the Spire 2 mods.", "此 Steam 账号尚未订阅任何《杀戮尖塔 2》模组。")
            : LauncherText.Pick(
                "The Slay the Spire 2 mods this Steam account is subscribed to. Downloading one here does not change your subscriptions.",
                "此 Steam 账号已订阅的《杀戮尖塔 2》模组。在此下载不会改变你的 Steam 订阅状态。"));
    }

    private void ListWorkshop(IReadOnlyList<WorkshopItem> items, string status)
    {
        _workshopResults = items;
        _workshopStatus = status;
        ShowWorkshop();
    }

    private async Task OpenWorkshopItemAsync(ulong id, CancellationToken attempt)
    {
        var client = new WorkshopClient(_login.Connection);
        var items = await OffMainThread(() => client.WithRequiredAsync(id), attempt);
        await WorkshopAppAsync(attempt);
        foreach (var item in items)
            GD.Print($"Workshop item {item.Id} \"{item.Title}\": upload {item.Manifest}, updated {item.TimeUpdated}, {item.Snapshots.Count} branch versions"
                + string.Concat(item.Snapshots.Select(snapshot => $" [{snapshot.MinBranch}..{snapshot.MaxBranch} = {snapshot.Manifest}]"))
                + $", needs [{string.Join(", ", item.Required)}]{(item.Problem == null ? "" : ": " + item.Problem)}");
        _workshopItem = items;
        ShowWorkshopPage();
    }

    private async Task DownloadWorkshopItemAsync(CancellationToken attempt)
    {
        if (_workshopPlan is { Refusal: null, Downloads.Count: > 0 } plan) await InstallWorkshopAsync(plan.Downloads, attempt);
        else ShowWorkshopPage();
    }

    private async Task CheckWorkshopUpdatesAsync(CancellationToken attempt)
    {
        var installed = ModSelectionSettings.Read(LauncherFolder).Workshop.Values
            .GroupBy(record => record.Item).ToDictionary(group => group.Key, group => group.First().Manifest);
        var app = await WorkshopAppAsync(attempt);
        var (branch, _) = GameBranch();
        var client = new WorkshopClient(_login.Connection);
        var updates = await OffMainThread(() => client.CheckUpdatesAsync(installed, branch, app), attempt);
        GD.Print("Workshop updates: ", updates.Count == 0 ? "none" : string.Join(", ", updates.Select(update => $"{update.Item.Id} to {update.Manifest}")));
        if (updates.Count == 0)
        {
            _view.SetNotice(Notice.Success(
                LauncherText.Pick("Workshop mods up to date", "创意工坊模组已是最新"),
                LauncherText.Pick("Each mod from the Steam Workshop is its latest version for this game.", "所有从 Steam 创意工坊安装的模组均已是当前游戏版本的最新版。")));
            ShowMods();
            return;
        }
        string names = string.Join("\n", updates.Select(update => update.Item.Title));
        if (!await AskModAsync(LauncherText.Pick(
            $"The Steam Workshop has updates for:\n{names}\n\nEach update replaces the copy on this {LauncherTheme.DeviceNoun()}; your saves and the mods' settings are kept. "
            + "A mod's new code runs inside the app with the same access the app has. An update whose code has something its copy here did not "
            + "is asked about first.",
            $"以下创意工坊模组有可用更新：\n{names}\n\n更新会替换此 {LauncherTheme.DeviceNoun()} 上的现有版本，存档和模组设置会保留。"
            + "新版代码模组与应用同权限运行；若新增了先前版本未涉及的权限访问，安装前会再次向你确认。"),
            LauncherText.Pick("Update all", "全部更新")))
        {
            ShowMods();
            return;
        }
        await InstallWorkshopAsync(updates, attempt);
    }

    /// <summary>
    /// Downloads every upload first, so a download that fails or is stopped adds nothing, then installs each in order, the needed ones
    /// first. A mod already here is an update the player agreed to; a new one gets the importer's questions.
    /// </summary>
    private async Task InstallWorkshopAsync(IReadOnlyList<WorkshopDownload> downloads, CancellationToken attempt)
    {
        var app = await WorkshopAppAsync(attempt);
        string staging = Path.Combine(LauncherFolder, WorkshopFolderName);
        try
        {
            ClearStaging(staging);
            var folders = new List<string>();
            for (int index = 0; index < downloads.Count; index++)
            {
                var download = downloads[index];
                string folder = Path.Combine(staging, download.Item.Id.ToString(CultureInfo.InvariantCulture));
                string label = downloads.Count == 1
                    ? LauncherText.Pick($"Downloading {download.Item.Title}", $"正在下载 {download.Item.Title}")
                    : LauncherText.Pick($"Downloading {download.Item.Title} ({index + 1} of {downloads.Count})", $"正在下载 {download.Item.Title}（{index + 1} / {downloads.Count}）");
                int reported = -1;
                _view.ShowProgress(label + "...", -1, canGoBack: true);
                await WorkshopDownloader.DownloadAsync(_login.Connection, SteamApp.Id, app, download.Manifest, folder, (done, total) =>
                {
                    int percent = (int)(done * 100 / Math.Max(total, 1));
                    if (Interlocked.Exchange(ref reported, percent) == percent) return;
                    Callable.From(() => { if (!attempt.IsCancellationRequested) _view.ShowProgress($"{label}: {percent}%", percent / 100.0, canGoBack: true); }).CallDeferred();
                }, attempt);
                GD.Print($"Workshop download {download.Item.Id}: upload {download.Manifest} done.");
                folders.Add(folder);
            }
            var authors = await AuthorsAsync(downloads, attempt);
            await InstallDownloadedAsync(downloads, folders, authors);
        }
        finally { ClearStaging(staging); }
    }

    /// <summary>The names of the downloads' authors for the code question; none when Steam does not answer, since the question is
    /// asked without them.</summary>
    private async Task<IReadOnlyDictionary<ulong, string>> AuthorsAsync(IReadOnlyList<WorkshopDownload> downloads, CancellationToken attempt)
    {
        try
        {
            return await OffMainThread(() => _login.Connection.GetPersonaNamesAsync([.. downloads.Select(download => download.Item.Creator).Distinct()]), attempt);
        }
        catch (Exception error) when (!attempt.IsCancellationRequested)
        {
            GD.PushWarning("Workshop authors not read: " + error.Message);
            return new Dictionary<ulong, string>();
        }
    }

    private async Task InstallDownloadedAsync(IReadOnlyList<WorkshopDownload> downloads, IReadOnlyList<string> folders, IReadOnlyDictionary<ulong, string> authors)
    {
        string inputs = ModInputs;
        var here = WorkshopItemsHere();
        var added = new List<string>();
        int finished = 0;
        bool code = false;
        _modInstalling = true;
        try
        {
            for (int index = 0; index < downloads.Count; index++)
            {
                var download = downloads[index];
                bool update = here.Contains(download.Item.Id);
                _view.ShowWorking((update ? LauncherText.Pick("Updating ", "正在更新 ") : LauncherText.Pick("Checking ", "正在检查 ")) + download.Item.Title + "...");
                var item = download.Item;
                var source = new ModPackageSource($"the Steam Workshop item \"{item.Title}\"" + (authors.TryGetValue(item.Creator, out var author) ? " by " + author : ""),
                    ModSelectionSettings.Read(LauncherFolder).Workshop.Where(pair => pair.Value.Item == item.Id).Select(pair => pair.Key).ToHashSet());
                var result = await PickedModImport.InstallFolderAsync(folders[index], inputs, ConfirmModAsync, source);
                if (result == null)
                {
                    _view.SetNotice(update
                        ? Notice.Failure(LauncherText.Pick("Mod not updated", "模组未更新"), LauncherText.Pick(
                            $"{item.Title} was not updated. The copy on this {LauncherTheme.DeviceNoun()} stays as it was.{AddedSoFar(added)}",
                            $"{item.Title} 未更新，此 {LauncherTheme.DeviceNoun()} 上的现有版本保持不变。{AddedSoFar(added)}"))
                        : Notice.Failure(LauncherText.Pick("Mod not added", "未添加模组"), LauncherText.Pick(
                            item.Title + " was not added." + AddedSoFar(added),
                            $"未添加 {item.Title}。{AddedSoFar(added)}")));
                    break;
                }
                GD.Print($"Workshop install {download.Item.Id} {result.Status}: {result.Message}");
                if (result.Status != ModImportStatus.Installed)
                {
                    _view.SetNotice(Notice.Failure(LauncherText.Pick("Mod not added", "未添加模组"), download.Item.Title + ": " + result.Message + AddedSoFar(added)));
                    break;
                }
                var selection = ModSelectionSettings.Read(LauncherFolder)
                    .Added(result.Ids, new ModWorkshopRecord(download.Item.Id, download.Item.TimeUpdated, download.Manifest));
                selection.Write(LauncherFolder);
                _modsChanged.UnionWith(result.Ids);
                added.AddRange(result.Ids);
                code |= result.Ids.Any(id => selection.IsEnabled(id) && File.Exists(Path.Combine(inputs, id, id + ".dll")));
                finished++;
            }
            if (finished == downloads.Count)
                _view.SetNotice(Notice.Success(
                    downloads.All(download => here.Contains(download.Item.Id))
                        ? LauncherText.Pick("Mods updated", "模组已更新")
                        : added.Count == 1 ? LauncherText.Pick("Mod added", "已添加模组") : LauncherText.Pick("Mods added", "已添加模组"),
                    LauncherText.Pick(
                        string.Join(", ", added) + (added.Count == 1 ? " is" : " are") + " installed. The Mods screen shows when the change applies.",
                        string.Join("、", added) + " 已安装，生效时机请见模组页提示。")));
            if (code) await CheckModsAsync();
        }
        finally { _modInstalling = false; }
        ShowMods();
    }

    private static string AddedSoFar(List<string> added) => added.Count == 0
        ? ""
        : LauncherText.Pick(" Added before it: " + string.Join(", ", added) + ".", " 此前已添加：" + string.Join("、", added) + "。");

    private Task<WorkshopAppInfo> WorkshopAppAsync(CancellationToken attempt) =>
        _workshopApp is { } known ? Task.FromResult(known) : ReadWorkshopAppAsync(attempt);

    private async Task<WorkshopAppInfo> ReadWorkshopAppAsync(CancellationToken attempt)
    {
        var app = await WorkshopAppInfo.ReadAsync(_login.Connection, SteamApp.Id, attempt);
        GD.Print($"Workshop depot {app.Depot}; branches oldest first: {string.Join(", ", app.BranchesOldestFirst)}.");
        return _workshopApp = app;
    }

    private HashSet<ulong> WorkshopItemsHere() => ModSelectionSettings.Read(LauncherFolder).Workshop.Values.Select(record => record.Item).ToHashSet();

    /// <summary>The installed game's branch, which decides an item's upload, and its name for the player; Stable with no game.</summary>
    private static (string Branch, string Name) GameBranch()
    {
        string branch = Installed?.Branch is { Length: > 0 } known ? known : InstalledBuild.NormalBranch;
        string name = InstalledBuild.BranchName(branch);
        return (branch, name.Length > 0 ? name : branch);
    }

    // The connection's first sign-in blocks its caller.
    private static Task<T> OffMainThread<T>(Func<Task<T>> call, CancellationToken attempt) => Task.Run(call, attempt).WaitAsync(attempt);

    private static void ClearStaging(string staging)
    {
        try
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning("Workshop downloads not removed: " + error.Message);
        }
    }

    private static string RowLine(WorkshopItem item, IReadOnlySet<ulong> here)
    {
        if (item.Problem != null) return item.Problem;
        string summary = item.Summary.ReplaceLineEndings(" ");
        if (summary.Length > 160) summary = summary[..157].TrimEnd() + "...";
        return here.Contains(item.Id)
            ? (LauncherText.Pick($"On this {LauncherTheme.DeviceNoun()}. ", $"已安装在此 {LauncherTheme.DeviceNoun()} 上。") + summary).TrimEnd()
            : summary;
    }

    private static string Size(ulong bytes) => bytes >= 1 << 20
        ? (bytes / (double)(1 << 20)).ToString("0.#", CultureInfo.InvariantCulture) + " MB"
        : Math.Max(1, bytes >> 10).ToString(CultureInfo.InvariantCulture) + " KB";

    private static string Date(uint unixSeconds) =>
        LauncherText.IsChinese
            ? DateTimeOffset.FromUnixTimeSeconds(unixSeconds).ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : DateTimeOffset.FromUnixTimeSeconds(unixSeconds).ToLocalTime().ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
}
