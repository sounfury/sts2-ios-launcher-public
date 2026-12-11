using System.Globalization;
using STS2Mobile.GamePatcher;
using STS2Mobile.Platform;

namespace STS2Mobile.Launcher;

/// <summary>What the player reads about getting the game: plain sentences that say what happened to their files and what to do.</summary>
public static class GameInstallMessages
{
    public const string ChooseVersion = "Which version of the game do you want?\nSteam's normal version (Stable), or its beta. Saves do not always move between them.";
    public const string UntestedChecked = "This build has not been tested with this app, but its code was checked first: every change the game needs fits it, and it has everything the app's code uses.";
    public const string BetaToStable = "Saves made in the beta may not open in Stable.";
    private const double Gigabyte = 1_000_000_000;

    public static string ChooseVersionText => LauncherText.Pick(
        ChooseVersion,
        "你想安装哪个游戏版本？\nSteam 正式版（Stable）或测试版（Beta）。两个版本之间的存档不一定互通。");

    public static string UntestedCheckedText => LauncherText.Pick(
        UntestedChecked,
        "此构建尚未经过完整测试，但已提前校验其代码：所有必需补丁均可正常应用，且兼容本应用的全部依赖。");

    public static string BetaToStableText => LauncherText.Pick(
        BetaToStable,
        "在测试版中创建的存档可能无法在正式版中打开。");

    public static string KeptOn(string device = "iPhone") => LauncherText.Pick(
        $"Your saves and Steam sign-in stay on this {device}.",
        $"你的存档和 Steam 登录状态会保留在此 {device} 上。");

    public static string UntestedOn(string device = "iPhone") => LauncherText.Pick(
        $"This build has not been tested with this app. The app patches it on this {device} after the download, and if a change the game needs cannot be made to this build, it tells you then.",
        $"此构建尚未经过本应用测试。下载后应用会在此 {device} 上自动打补丁；若某项必需补丁不兼容，届时会给出提示。");

    public static string Gb(long bytes) => string.Create(CultureInfo.InvariantCulture, $"{bytes / Gigabyte:0.0} GB");

    public static string Mb(long bytes) => string.Create(CultureInfo.InvariantCulture, $"{Math.Max(1, bytes / 1_000_000)} MB");

    /// <summary>The branch as the player knows it: Stable or Beta.</summary>
    public static string Name(string branch) => branch == GameInstaller.BetaBranch
        ? LauncherText.Pick("Beta", "测试版")
        : LauncherText.Pick("Stable", "正式版");

    /// <summary>Formats a stored branch label ("Beta"/"Stable") for display.</summary>
    public static string BranchDisplay(string branch) => branch switch
    {
        "Beta" or GameInstaller.BetaBranch => LauncherText.Pick("Beta", "测试版"),
        "Stable" or GameInstaller.NormalBranch => LauncherText.Pick("Stable", "正式版"),
        _ => branch,
    };

    /// <summary>Which build, and whether this app has tested it: "v0.115.0, tested" or "build 23811903, untested".</summary>
    public static string Describe(GameVersionCheck check) => check.Profile is { } profile
        ? LauncherText.Pick($"v{profile.Version}, tested", $"v{profile.Version}，已测试")
        : check.Build is { BuildId: > 0 } build
            ? LauncherText.Pick($"build {build.BuildId}, untested", $"构建 {build.BuildId}，未测试")
            : LauncherText.Pick("untested", "未测试");

    /// <summary>Why this version cannot be used, with nothing changed.</summary>
    public static string Problem(GameVersionCheck check, string name, string device = "iPhone") => check.Problem switch
    {
        GameVersionProblem.NotEnoughSpace => LauncherText.Pick(
            $"The {name} version needs {Gb(check.RequiredBytes)} free and this {device} has {Gb(check.AvailableBytes)}, so nothing was downloaded or deleted.\nFree up some space and try again.",
            $"{name}需要 {Gb(check.RequiredBytes)} 可用空间，但此 {device} 仅剩 {Gb(check.AvailableBytes)}，因此未执行下载或删除。\n请清理空间后重试。"),
        GameVersionProblem.CannotRun => LauncherText.Pick(
            $"{CannotRun(check, name)} Only its code was fetched to check that, and nothing else was downloaded or deleted.",
            $"{CannotRun(check, name)} 仅拉取了代码用于检测，未下载或删除其他文件。"),
        _ => LauncherText.Pick(
            $"Steam has no {name} version for this account, so nothing was downloaded or deleted.",
            $"Steam 未向此账号提供{name}，因此未执行下载或删除。"),
    };

    /// <summary>The same for neither version, which leaves the player nothing to choose.</summary>
    public static string NeitherUsable(GameVersionCheck normal, GameVersionCheck beta, string device = "iPhone") =>
        Short(normal, Name(GameInstaller.NormalBranch), device) + "\n" + Short(beta, Name(GameInstaller.BetaBranch), device) + "\n"
        + (normal.CodeChecked || beta.CodeChecked
            ? LauncherText.Pick("Only code was fetched for the check, and nothing else was downloaded or deleted.", "仅拉取了代码用于检测，未下载或删除其他文件。")
            : LauncherText.Pick("Nothing was downloaded or deleted.", "未执行任何下载或删除。"));

    /// <summary>Asked before anything is deleted or fetched.</summary>
    /// <param name="installed">The installed game, when this replaces it; null when there is none, or only part of a download.</param>
    /// <param name="other">The version that cannot be used, when that is why the player is not choosing. Null when they chose.</param>
    public static string Confirm(GameVersionCheck check, long downloadBytes, bool replacesGame, InstalledBuild? installed = null, GameVersionCheck? other = null, string? otherName = null, string device = "iPhone")
    {
        string name = Name(check.Build!.Branch);
        string what = LauncherText.Pick($"{Describe(check)}, {Gb(downloadBytes)}", $"{Describe(check)}，{Gb(downloadBytes)}");
        string first = replacesGame
            ? LauncherText.Pick(
                $"This deletes the game on this {device}{(installed == null ? "" : " (" + Describe(installed) + ")")}, then downloads Steam's {name} version ({what}).",
                $"此操作会先删除此 {device} 上的游戏{(installed == null ? "" : "（" + Describe(installed) + "）")}，再下载 Steam {name}（{what}）。")
            : LauncherText.Pick(
                $"Download Steam's {name} version ({what})?",
                $"要下载 Steam {name}（{what}）吗？");
        var lines = new List<string> { first };
        if (other != null) lines.Add(Short(other, BranchDisplay(otherName!), device));
        if (IsSwitch(installed, check.Build.Branch))
            lines.Add((installed!.Branch == GameInstaller.BetaBranch && check.Build.Branch == GameInstaller.NormalBranch ? BetaToStableText + " " : "")
                + LauncherText.Pick("Your saves are copied to a backup before anything is deleted.", "在删除任何文件前会先自动备份你的存档。"));
        if (!check.Tested) lines.Add(UntestedNote(check, device));
        if (LeftOutNote(check) is { } leftOut) lines.Add(leftOut);
        lines.Add(LauncherText.Pick(
            $"Setting it up needs {Gb(check.RequiredBytes)} free for a while. {KeptOn(device)}",
            $"准备过程临时需要 {Gb(check.RequiredBytes)} 可用空间。{KeptOn(device)}"));
        return string.Join("\n", lines);
    }

    /// <summary>The installed game came from the other branch, so replacing it is a switch, and the saves are backed up first.</summary>
    public static bool IsSwitch(InstalledBuild? installed, string branch) => installed is { Branch.Length: > 0 } && installed.Branch != branch;

    /// <summary>The installed game, as the version screen and the confirmations name it: "v0.115.0, Beta, tested".</summary>
    public static string Describe(InstalledBuild installed)
    {
        string branch = BranchDisplay(InstalledBuild.BranchName(installed.Branch));
        return LauncherText.Pick(
            $"v{installed.Version}{(branch.Length > 0 ? ", " + branch : "")}, {(installed.Tested ? "tested" : "untested")}",
            $"v{installed.Version}{(branch.Length > 0 ? "，" + branch : "")}，{(installed.Tested ? "已测试" : "未测试")}");
    }

    /// <param name="gameBytes">What deleting frees, or null for a download under way, whose partial files have their final length but not that much on disk.</param>
    public static string ConfirmDelete(long? gameBytes, string device = "iPhone") => gameBytes is { } bytes
        ? LauncherText.Pick(
            $"Delete the game from this {device}? That frees {Gb(bytes)}.\n{KeptOn(device)} Playing again means downloading it again.",
            $"要从此 {device} 删除游戏吗？这将释放 {Gb(bytes)} 空间。\n{KeptOn(device)} 下次游玩需重新下载。")
        : LauncherText.Pick(
            $"Delete what was downloaded so far?\n{KeptOn(device)} Playing means downloading the game from the start.",
            $"要删除目前已下载的部分文件吗？\n{KeptOn(device)} 下次游玩需从头重新下载。");

    public static string Deleted => DeletedOn();

    public static string DeletedOn(string device = "iPhone") => LauncherText.Pick(
        $"The game was deleted. {KeptOn(device)}",
        $"游戏已删除。{KeptOn(device)}");

    /// <summary>The result the player sees once every file is in.</summary>
    /// <param name="version">The game's version, from the release information the download brought.</param>
    /// <param name="backup">Where the saves were copied before a switch, or null.</param>
    public static Notice Downloaded(GameVersionCheck check, string version, long downloadBytes, string? backup = null, string device = "iPhone") => Notice.Success(
        LauncherText.Pick("Download complete", "下载完成"),
        LauncherText.Pick(
            $"Steam's {Name(check.Build!.Branch)} version (v{version}, {(check.Tested ? "tested" : "untested")}, {Gb(downloadBytes)}) came from Steam and every file was checked. "
            + (backup == null ? "" : "Your saves were copied to a backup first. ")
            + $"Next the app prepares it for this {device}, once.",
            $"已从 Steam 下载{Name(check.Build!.Branch)}（v{version}，{(check.Tested ? "已测试" : "未测试")}，{Gb(downloadBytes)}），且所有文件均已校验通过。"
            + (backup == null ? "" : "已提前备份你的存档。")
            + $"接下来应用会为此 {device} 执行一次性准备。"));

    /// <summary>The result the player sees when a download stopped or never started; <paramref name="why"/> says which and what to do.</summary>
    public static Notice NotDownloaded(string why) => Notice.Failure(LauncherText.Pick("Not downloaded", "未完成下载"), why);

    public static Notice DeletedNoticeFor(string device = "iPhone") => Notice.Success(LauncherText.Pick("Game deleted", "游戏已删除"), DeletedOn(device));

    /// <summary>The saves could not be copied, so nothing was deleted and the switch did not start.</summary>
    public static string BackupFailed(Exception error) => LauncherText.Pick(
        $"Your saves could not be copied to a backup ({error.GetType().Name}), so nothing was downloaded or deleted.\nFree up some space and try again.",
        $"无法备份你的存档（{error.GetType().Name}），未执行任何下载或删除。\n请清理空间后重试。");

    /// <summary>While an untested build's code is fetched and checked, before the choice or the confirmation.</summary>
    public static string CheckingCode(string name, long codeBytes) => LauncherText.Pick(
        $"Checking Steam's {name} version with this app.\nOnly its code comes first ({Mb(codeBytes)}), to see that it runs before the whole game is downloaded.",
        $"正在校验 Steam {BranchDisplay(name)}与本应用的兼容性。\n仅先拉取代码部分（{Mb(codeBytes)}），确认能运行后再下载完整游戏。");

    public static string Progress(int percent, long doneBytes, long totalBytes) => LauncherText.Pick(
        $"Downloading the game: {percent}%, {Gb(doneBytes)} of {Gb(totalBytes)}.\nIf you leave this app, it carries on from here when you come back.",
        $"正在下载游戏：{percent}%（{Gb(doneBytes)} / {Gb(totalBytes)}）。\n如果切出应用，下次回来时会从此处断点续传。");

    /// <summary>Why a download stopped. <see cref="IOException"/> 28 is the system's "no space left on device".</summary>
    public static string Failure(Exception error, string device = "iPhone")
    {
        string rest = LauncherText.Pick("\nWhat it already fetched is kept. ", "\n已下载的内容会保留。") + KeptOn(device);
        return error switch
        {
            IOException { HResult: 28 } => LauncherText.Pick($"This {device} ran out of space, so the download stopped.", $"此 {device} 存储空间不足，下载已停止。") + rest,
            UnauthorizedAccessException => LauncherText.Pick("Steam refused the download (" + error.Message + ").", $"Steam 拒绝了下载（{error.Message}）。"),
            InvalidDataException => LauncherText.Pick("The downloaded game was not what this app expects (" + error.Message + ").", $"下载的游戏文件与预期不符（{error.Message}）。"),
            _ when IsNetwork(error) => LauncherText.Pick("The download stopped because Steam could not be reached. Check the connection and try again.", "无法连接到 Steam，下载已中断。请检查网络后重试。") + rest,
            _ => LauncherText.Pick("Something went wrong and the download stopped (" + error.GetType().Name + "). Try again.", $"发生错误，下载已中断（{error.GetType().Name}），请重试。") + rest,
        };
    }

    /// <summary>
    /// A failure of the connection itself: no route, a dropped socket or Steam connection, or a request that timed out. The player going back
    /// never reaches <see cref="Failure"/>, so a cancellation here is a timeout.
    /// </summary>
    private static bool IsNetwork(Exception error) =>
        error is HttpRequestException or TimeoutException or System.Net.Sockets.SocketException or OperationCanceledException or SteamKit2.AsyncJobFailedException;

    /// <summary>What the confirmation says about an untested build: checked before the download when it was, and what it plays without.</summary>
    public static string UntestedNote(GameVersionCheck check, string device = "iPhone") => !check.CodeChecked ? UntestedOn(device)
        : check.Skipped is { Count: > 0 } skipped
            ? LauncherText.Pick(
                $"This build has not been tested with this app, but its code was checked first: it runs, and plays without: {string.Join("; ", skipped)}.",
                $"此构建尚未经过完整测试，但代码校验已通过：可以运行，但以下补丁未生效：{string.Join("；", skipped)}。")
            : UntestedCheckedText;

    /// <summary>The built-in mods the game would start without on this build, each with why, or null when it fits them all.</summary>
    public static string? LeftOutNote(GameVersionCheck check) => check.LeftOut is { Count: > 0 } mods
        ? string.Join("\n", mods.Select(mod => LauncherText.Pick(
            $"{mod.Name} does not fit this build, so the game would start without it: {mod.Reason}.",
            $"{mod.Name} 与此构建不兼容，启动游戏时将跳过它：{mod.Reason}。")))
        : null;

    private static string CannotRun(GameVersionCheck check, string name) => LauncherText.Pick(
        $"Steam's {name} version ({Describe(check)}) cannot run with this app: {check.Reason}.",
        $"Steam {name}（{Describe(check)}）无法在本应用中运行：{check.Reason}。");

    private static string Short(GameVersionCheck check, string name, string device) => check.Problem switch
    {
        GameVersionProblem.NotEnoughSpace => LauncherText.Pick(
            $"The {name} version needs {Gb(check.RequiredBytes)} free and this {device} has {Gb(check.AvailableBytes)}.",
            $"{name}需要 {Gb(check.RequiredBytes)} 可用空间，此 {device} 仅剩 {Gb(check.AvailableBytes)}。"),
        GameVersionProblem.CannotRun => CannotRun(check, name),
        _ => LauncherText.Pick(
            $"Steam has no {name} version for this account.",
            $"Steam 未向此账号提供{name}。"),
    };
}
