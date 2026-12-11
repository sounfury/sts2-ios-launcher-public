using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using STS2Mobile.GamePatcher;
using STS2Mobile.Launcher;
using STS2Mobile.Platform;

namespace STS2Mobile.FullGame;

public partial class Launcher
{
    private bool _modPicking;
    private bool _modInstalling;
    private bool _modsPrepared;
    private string? _modRefusal;
    private CancellationTokenSource? _modQuestion;
    // Mods added, deleted or switched since this launch's preparation: Play prepares them again, or the next launch does when it cannot.
    private readonly HashSet<string> _modsChanged = new(StringComparer.Ordinal);
    private bool _modsSwitchChanged;
    private static string ModInputs => ProjectSettings.GlobalizePath("user://" + ModPackageImport.FolderName);

    private static string PreparingModChanges => LauncherText.Pick("Preparing your mod changes...", "正在准备你的模组变更...");
    private string ModChangesReopen => (_entry != null
        ? LauncherText.Pick(
            "This launch already loaded the game, so your mod changes take effect when the app opens again.",
            "本次启动已加载过游戏，你的模组变更将在重新打开应用后生效。")
        : LauncherText.Pick(
            "Mods turn on when the app opens again, because the app gets ready for mods as it starts.",
            "开启模组需要重新打开应用，因为应用仅在启动阶段初始化模组运行环境。"))
        + LauncherText.Pick("\nClose the app and open it again from the Home Screen.", "\n请关闭本应用并从主屏幕重新打开。");

    /// <summary>Changes saved since this launch's preparation, which the game would not have.</summary>
    private bool ModChangesPending => _modsChanged.Count > 0 || _modsSwitchChanged;

    /// <summary>The mods switch as Play will use it.</summary>
    private bool ModsOnAtPlay => _modsSwitchChanged ? ModLaunchSettings.Read(LauncherFolder) : ModLaunchSettings.Enabled;

    /// <summary>
    /// Play cannot apply the changes: the game's assembly is loaded (a start failed before the game was created) and cannot be replaced,
    /// or mods are turning on in a process that started without hot reload, which the woven assembly needs and the runtime reads only as it starts.
    /// </summary>
    private bool ModChangesNeedReopen => _entry != null || ModsOnAtPlay && OS.GetEnvironment("DOTNET_MODIFIABLE_ASSEMBLIES") != "debug";

    private void WireMods()
    {
        _view.ModsRequested += () => ShowMods();
        _view.ModImportRequested += PickMod;
        _view.ModDeleteRequested += id => DeleteModAsync(id).FireAndForget("Delete mod");
        _view.ModSwitchRequested += id => SwitchModAsync(id).FireAndForget("Switch mod");
        _view.ModDependenciesRequested += id => EnableDependenciesAsync(id).FireAndForget("Enable mod dependencies");
        _view.ModChangesApplyRequested += () => ShowReopen(ModChangesReopen);
        _view.GameLogShareRequested += ShareGameLog;
        WireWorkshop();
    }

    /// <summary>
    /// This launch's mods choice, as the assembly hook set it. After a start with mods that stopped before the main menu, the player
    /// may play this launch without mods, as with the game's -nomods; the saved switch stays as it is.
    /// </summary>
    private async Task<string> ModsForThisStartAsync()
    {
        string choice = OS.GetEnvironment("STS2_MODS");
        if (choice != "1" || ModStartRecord.Read(LauncherFolder)?.StopSummary is not { } stopped) return choice;
        bool withoutMods = await AskModAsync(
            stopped + LauncherText.Pick(
                " Play this time without mods? Your mods stay installed and the Mods screen says what each one did.",
                " 本次要禁用模组启动吗？已安装的模组会保留，你可以在“模组”页面查看具体原因。"),
            LauncherText.Pick("Play without mods", "本次不加载模组"),
            LauncherText.Pick("Play with mods", "继续带模组启动"), canGoBack: false);
        GD.Print($"Last start with mods stopped before the main menu; this start is {(withoutMods ? "without" : "with")} mods.");
        _view.ShowWorking(LauncherText.Pick("Preparing the game...", "正在准备游戏..."));
        return withoutMods ? "0" : choice;
    }

    /// <summary>Prepares the mod changes saved before Play, so the game starts with them. False when it is not to start; the screen says why.</summary>
    private async Task<bool> ApplyModChangesAsync()
    {
        if (!ModChangesPending) return true;
        if (_modsSwitchChanged)
        {
            ModLaunchSettings.Capture(LauncherFolder);
            OS.SetEnvironment("STS2_MODS", ModLaunchSettings.Enabled ? "1" : "0");
        }
        _modsChanged.Clear();
        _modsSwitchChanged = false;
        GD.Print($"Mod changes prepared at Play: mods {(ModLaunchSettings.Enabled ? "on" : "off")}; game assembly: {ModLaunchSettings.AssemblyFile}.");
        _view.ShowProgress(PreparingModChanges, -1);
        return await PrepareForThisLaunchAsync();
    }

    /// <summary>
    /// The game would load a mod with code, with the mods switch at <paramref name="modsOn"/> and the mods switched on now. Mods that cannot
    /// be read count as code, which keeps the sign-in out of the game.
    /// </summary>
    private static bool CodeModsOn(bool modsOn)
    {
        if (!modsOn) return false;
        try { return ModLibrary.AnyCodeOn(ModInputs, ModSelectionSettings.Read(LauncherFolder)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException) { return true; }
    }

    /// <summary>What to say when a code mod could read the Steam sign-in without a prompt: the lock is wanted, but this device has no passcode.</summary>
    private string? SignInNote(bool anyCode) => anyCode && _login.HasStoredCredentials && _login.LockToken && !_login.TokenLocked ? ModSignIn.NoPasscodeFor(LauncherTheme.DeviceNoun()) : null;

    private void ShowMods(int? preserveScroll = null)
    {
        _view.Step = null;
        _settled = true;
        LeaveSubScreens();
        _workshopItem = null;
        bool enabled = ModLaunchSettings.Read(LauncherFolder);
        try
        {
            ModPackageImport.Recover(ModInputs);
            var selection = ModSelectionSettings.Read(LauncherFolder);
            var lastStart = ModStartRecord.Read(LauncherFolder);
            var offInGame = TryAccountId() is { } account ? GameModList.OffInGame(ProjectSettings.GlobalizePath("user://"), account) : null;
            var items = ModLibrary.Read(ModInputs, selection, ModLaunchSettings.Enabled, _modsPrepared, _modsChanged, Installed?.Version, lastStart, offInGame);
            _view.ShowMods(items, enabled, ModChangesPending, ModChangesNeedReopen, _modRefusal, canGoBack: _modRefusal == null || ModChangesPending && !ModChangesNeedReopen,
                fromWorkshop: selection.Workshop.Count > 0,
                lastStartStopped: lastStart?.StopSummary, lastStartRefused: lastStart?.UnnamedRefusalSummary,
                canShareLog: ShareSheet.Available && GameLog.HasLastLaunch(ProjectSettings.GlobalizePath("user://")), signInNote: SignInNote(items.Any(item => item.HasCode)),
                preserveScroll: preserveScroll);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Mods unavailable", "无法读取模组"),
                LauncherText.Pick("The imported files could not be read: ", "无法读取已导入的模组文件：") + error.Message));
            _view.ShowMods([], enabled, ModChangesPending, ModChangesNeedReopen, _modRefusal, canGoBack: _modRefusal == null || ModChangesPending && !ModChangesNeedReopen);
        }
    }

    private void ShareGameLog()
    {
        _view.SetNotice(null);
        try
        {
            string? copy = GameLog.CopyForSharing(ProjectSettings.GlobalizePath("user://"), Path.Combine(Path.GetTempPath(), "shared-log"));
            bool shown = copy != null && ShareSheet.Open(copy);
            GD.Print(shown ? $"Share sheet opened for {Path.GetFileName(copy)}." : "Game log not shared: the share sheet could not be shown.");
            if (!shown) _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Log not shared", "未能分享日志"),
                LauncherText.Pick("The share sheet could not be shown. Try again.", "无法打开系统分享面板，请重试。")));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Log not shared", "未能分享日志"),
                LauncherText.Pick("The log could not be copied: ", "无法复制日志文件：") + error.Message));
        }
    }

    private async Task SwitchModAsync(string id)
    {
        if (_modInstalling || _modPicking) return;
        int scroll = _view.ScrollPosition;
        _modInstalling = true;
        _view.SetNotice(null);
        try
        {
            var selection = ModSelectionSettings.Read(LauncherFolder);
            bool on = !selection.IsEnabled(id);
            selection.WithEnabled(id, on).Write(LauncherFolder);
            _modsChanged.Add(id);
            GD.Print($"Mod {id} saved {(on ? "on" : "off")}; {(ModChangesNeedReopen ? "applies after reopening" : "applies at Play")}.");
            if (on) await CheckModsAsync();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Mod unchanged", "模组状态未更改"),
                LauncherText.Pick("The choice could not be saved: ", "无法保存设置：") + error.Message));
        }
        finally { _modInstalling = false; }
        ShowMods(preserveScroll: scroll);
    }

    /// <summary>Turns on every installed mod that <paramref name="id"/> needs, directly or through another.</summary>
    private async Task EnableDependenciesAsync(string id)
    {
        if (_modInstalling || _modPicking) return;
        int scroll = _view.ScrollPosition;
        _modInstalling = true;
        _view.SetNotice(null);
        try
        {
            var selection = ModSelectionSettings.Read(LauncherFolder);
            var disabled = ModDiagnostics.EnableRequiredDependencies(ModLibrary.Manifests(ModInputs), selection.DisabledIds, id);
            var turnedOn = selection.DisabledIds.Except(disabled).ToArray();
            selection.WithDisabledIds(disabled).Write(LauncherFolder);
            _modsChanged.UnionWith(turnedOn);
            GD.Print($"Mods turned on for {id}: {string.Join(", ", turnedOn)}.");
            await CheckModsAsync();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Mods unchanged", "模组状态未更改"),
                LauncherText.Pick("The choice could not be saved: ", "无法保存设置：") + error.Message));
        }
        finally { _modInstalling = false; }
        ShowMods(preserveScroll: scroll);
    }

    /// <summary>
    /// Checks the mods that will be on as the next preparation does, so a mod it refuses is named now rather than at Play.
    /// Needs the game's own files; without them preparation says so later.
    /// </summary>
    private async Task CheckModsAsync()
    {
        if (_noGameReason != null) return;
        _view.ShowWorking(LauncherText.Pick("Checking the mods against the game...", "正在检查模组与当前游戏的兼容性..."));
        var selection = ModSelectionSettings.Read(LauncherFolder);
        string game = GamePreparation.GameFolderOnDisk;
        try
        {
            string? refusal = await Task.Run(() => GameAssemblyPreparation.ForApp(game, includeImportedMods: true, selection: selection).CheckMods());
            GD.Print("Mod check: ", refusal ?? "the mods can be prepared.");
            if (refusal != null) _view.SetNotice(Notice.Failure(LauncherText.Pick("Mod cannot be prepared", "模组无法准备"), refusal));
        }
        catch (Exception error)
        {
            GD.PushError("Mod check failed: " + error);
        }
    }

    private void PickMod()
    {
        if (_modPicking || _modInstalling || _savePicking || _saveImporting) return;
        _view.SetNotice(null);
        if (!FilesPicker.Open())
        {
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Import not started", "未能开始导入"),
                LauncherText.Pick("The Files picker could not be opened. Try again.", "无法打开文件选择器，请重试。")));
            return;
        }
        _modPicking = true;
    }

    /// <summary>
    /// The launcher is on a screen the player can leave, with nothing under way, so a zip from Open In or the Share Sheet can be imported
    /// now. Until then it waits in <c>native/mod_import.mm</c>; once the game is running, the game's Mods screen flow takes it.
    /// </summary>
    private bool TakesIncomingMods => _settled && !_gameStarted && _attempt == null && _workshopAttempt == null && !_modInstalling && !_savePicking && !_saveImporting && FilesPicker.Available;

    public override void _Process(double delta)
    {
        PollAppearance(delta);
        bool picking = _modPicking || _savePicking;
        if (!picking && !TakesIncomingMods) return;
        string? path;
        var result = picking ? FilesPicker.Poll(out path) : FilesPicker.PollIncoming(out path);
        if (result == FilesPickerResult.Nothing) return;
        if (_savePicking)
        {
            _savePicking = false;
            if (result == FilesPickerResult.Picked)
            {
                RunAsync(null, "", _ => Task.CompletedTask, attempt => ImportSavesAsync(path!, attempt)).FireAndForget("Import saves");
            }
            else if (result == FilesPickerResult.Failed)
            {
                _view.SetNotice(Notice.Failure(
                    LauncherText.Pick("Saves not imported", "未导入存档"),
                    LauncherText.Pick("The chosen file could not be read. Try choosing it again.", "无法读取所选文件，请重新选择。")));
                OpenBackupsAsync(preserveNotice: true).FireAndForget("Save backups");
            }
            return;
        }
        _modPicking = false;
        if (result == FilesPickerResult.Picked)
        {
            if (!picking) GD.Print("Mod zip received from another app.");
            ImportModAsync(path!).FireAndForget("Import mod");
        }
        else if (result == FilesPickerResult.Failed)
        {
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Mod not imported", "未导入模组"),
                picking
                    ? LauncherText.Pick("The chosen file could not be read. Try choosing it again.", "无法读取所选文件，请重新选择。")
                    : LauncherText.Pick("The zip from the other app could not be read. Try opening it again.", "无法读取来自其他应用的压缩包，请重试。")));
            ShowMods();
        }
        else if (picking) ShowMods();
    }

    private async Task ImportModAsync(string archive)
    {
        _modInstalling = true;
        try
        {
            string inputs = ModInputs;
            _view.ShowWorking(LauncherText.Pick("Checking the mod's zip...", "正在检查模组压缩包..."));
            if (await PickedModImport.InstallAsync(archive, inputs, ConfirmModAsync) is not { } result) { ShowMods(); return; }
            GD.Print($"Mod import {result.Status}: {result.Message}");
            if (result.Status == ModImportStatus.Installed)
            {
                var selection = ModSelectionSettings.Read(LauncherFolder).Added(result.Ids);
                selection.Write(LauncherFolder);
                _modsChanged.UnionWith(result.Ids);
                _view.SetNotice(Notice.Success(
                    result.Ids.Count == 1 ? LauncherText.Pick("Mod added", "已添加模组") : LauncherText.Pick("Mods added", "已添加模组"),
                    result.Message));
                if (result.Ids.Any(id => selection.IsEnabled(id) && File.Exists(Path.Combine(inputs, id, id + ".dll")))) await CheckModsAsync();
            }
            else _view.SetNotice(Notice.Failure(LauncherText.Pick("Mod not imported", "未导入模组"), result.Message));
            ShowMods();
        }
        catch (Exception error)
        {
            GD.PushError("Mod import failed: " + error);
            _view.SetNotice(Notice.Failure(
                LauncherText.Pick("Mod not imported", "未导入模组"),
                LauncherText.Pick("The zip could not be imported: ", "无法导入压缩包：") + error.Message));
            ShowMods();
        }
        finally
        {
            _modInstalling = false;
            if (PickedModImport.Discard(archive) is { } why) GD.PushWarning("Picked mod copy not removed: " + why);
        }
    }

    /// <summary>Asks before a mod with code is added or a mod is replaced, then says what happens next.</summary>
    private async Task<bool> ConfirmModAsync(ModImportResult question)
    {
        if (question.Status == ModImportStatus.NeedsRelayConfirmation)
        {
            bool allow = await AskModAsync(question.Message, LauncherText.Pick("Allow relay", "允许中继"), LauncherText.Pick("Keep relay off", "保持禁用中继"));
            _view.ShowWorking(LauncherText.Pick("Adding the mod...", "正在添加模组..."));
            return allow;
        }
        bool code = question.Status == ModImportStatus.NeedsCodeConfirmation;
        bool several = question.Ids.Count > 1;
        if (!await AskModAsync(
            code ? question.Message + (SignInNote(true) is { } note ? " " + note : "") : question.Message + LauncherText.Pick(" Your saves are kept.", " 你的存档会保留。"),
            code
                ? (several ? LauncherText.Pick("Add code mods", "添加代码模组") : LauncherText.Pick("Add code mod", "添加代码模组"))
                : (several ? LauncherText.Pick("Replace mods", "替换模组") : LauncherText.Pick("Replace mod", "替换模组")))) return false;
        _view.ShowWorking(code
            ? (several ? LauncherText.Pick("Adding the mods...", "正在添加模组...") : LauncherText.Pick("Adding the mod...", "正在添加模组..."))
            : (several ? LauncherText.Pick("Replacing the mods...", "正在替换模组...") : LauncherText.Pick("Replacing the mod...", "正在替换模组...")));
        return true;
    }

    private async Task DeleteModAsync(string id)
    {
        if (_modInstalling || _modPicking) return;
        int scroll = _view.ScrollPosition;
        _modInstalling = true;
        _view.SetNotice(null);
        try
        {
            string displayName = ModLibrary.Manifests(ModInputs).FirstOrDefault(m => m.Id == id)?.Name ?? id;
            if (!await AskModAsync(LauncherText.Pick(
                $"Delete {displayName} from this {LauncherTheme.DeviceNoun()}? Its imported files will be removed. Your game and saves are kept.",
                $"要从此 {LauncherTheme.DeviceNoun()} 删除 {displayName} 吗？已导入的文件将被移除，游戏本体和存档会保留。"),
                LauncherText.Pick("Delete mod", "删除模组")))
            { ShowMods(preserveScroll: scroll); return; }
            _view.ShowWorking(LauncherText.Pick("Deleting the mod...", "正在删除模组..."));
            string inputs = ModInputs;
            await Task.Run(() => ModPackageImport.Delete(inputs, id));
            ModSelectionSettings.Read(LauncherFolder).Removed(id).Write(LauncherFolder);
            _modsChanged.Add(id);
            GD.Print("Mod deleted: ", id);
            _view.SetNotice(Notice.Success(
                LauncherText.Pick("Mod deleted", "模组已删除"),
                LauncherText.Pick(displayName + " was deleted.", $"已删除 {displayName}。")));
            ShowMods();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _view.SetNotice(Notice.Failure(LauncherText.Pick("Mod not deleted", "未能删除模组"), error.Message));
            ShowMods(preserveScroll: scroll);
        }
        finally { _modInstalling = false; }
    }

    /// <summary>Asks a question about a mod; Back answers no.</summary>
    private async Task<bool> AskModAsync(string question, string confirm, string? cancel = null, bool canGoBack = true)
    {
        cancel ??= LauncherText.Pick("Cancel", "取消");
        using var back = new CancellationTokenSource();
        _modQuestion = back;
        try { return await _view.AskAsync(question, confirm, cancel, canGoBack, heading: LauncherText.Pick("Mods", "模组"), cancel: back.Token); }
        catch (OperationCanceledException) when (back.IsCancellationRequested) { return false; }
        finally { _modQuestion = null; }
    }
}
