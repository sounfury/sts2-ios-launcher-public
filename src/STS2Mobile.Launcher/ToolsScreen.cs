using STS2Mobile.Platform;

namespace STS2Mobile.Launcher;

/// <summary>Where Unlock all stands on the Tools screen.</summary>
public enum UnlockAllState
{
    /// <summary>The player can queue it.</summary>
    Offered,
    /// <summary>Queued: the game applies it when it starts next.</summary>
    Queued,
    /// <summary>The game on this iPhone was prepared without what Unlock all needs.</summary>
    Unavailable,
}

/// <summary>
/// What the player reads on the Tools screen: storage breakdown, shader cache reset, Save backups shortcut,
/// Share game log, and Unlock all (the game's own <c>unlock all</c> console command, queued here and applied
/// when the game starts next). The labels are also what <c>STS2_AUTO_TAP</c> presses.
/// </summary>
public static class ToolsScreen
{
    public const string Heading = "Tools";
    public const string UnlockLabel = "Unlock all";
    public const string ConfirmLabel = "Back up and unlock all";
    public const string KeepLabel = "Cancel";
    public const string CancelQueuedLabel = "Cancel Unlock all";
    public const string Working = "Copying your saves to a backup...";
    public const string ClearShaderCacheLabel = "Clear shader cache";
    public const string ClearShaderCacheWorking = "Clearing shader cache...";
    public const string ShareGameLogLabel = "Share game log";

    public static string HeadingText => LauncherText.Pick(Heading, "工具");
    public static string UnlockLabelText => LauncherText.Pick(UnlockLabel, "全部解锁");
    public static string ConfirmLabelText => LauncherText.Pick(ConfirmLabel, "备份存档并全部解锁");
    public static string KeepLabelText => LauncherText.Pick(KeepLabel, "取消");
    public static string CancelQueuedLabelText => LauncherText.Pick(CancelQueuedLabel, "取消全部解锁");
    public static string WorkingText => LauncherText.Pick(Working, "正在备份你的存档...");
    public static string ClearShaderCacheLabelText => LauncherText.Pick(ClearShaderCacheLabel, "清除着色器缓存");
    public static string ClearShaderCacheWorkingText => LauncherText.Pick(ClearShaderCacheWorking, "正在清除着色器缓存...");
    public static string ShareGameLogLabelText => LauncherText.Pick(ShareGameLogLabel, "分享游戏日志");

    public static string ClearShaderCacheQuestionFor(string device = "iPhone") => LauncherText.Pick(
        $"Clear the shader cache on this {device}?\nYou will need to close and reopen the app. Preparing effects for the installed game takes a few minutes.",
        $"要清除此 {device} 上的着色器缓存吗？\n之后需要关闭并重新打开应用，为当前游戏重新预热特效大约需要几分钟。");

    public static string ShaderCacheCleared(string freedSize) => LauncherText.Pick(
        $"Shader cache cleared. Freed {freedSize}. Close and reopen the app to prepare effects for the installed game.",
        $"着色器缓存已清除，释放了 {freedSize} 空间。请关闭并重新打开应用，为已安装的游戏重新预热特效。");

    private const string What = "Unlock all marks every card, relic, potion, monster, event and act as discovered, reveals every epoch on the timeline and opens every ascension, as the game's own unlock all command does. It changes the save profile the game opens with; with mods on, that is the game's separate saves for mods. Runs in progress are kept.";
    private const string WhatZh = "全部解锁会像游戏内置的 unlock all 命令一样，将所有卡牌、遗物、药水、怪物、事件和章节标记为已发现，揭开时间线上的全部纪元并开放全部进阶等级。该操作作用于下次进入游戏时的存档槽（开启模组时作用于独立的模组存档），进行中的对局会保留。";

    /// <summary>Send is the one way the unlocks reach another device's game.</summary>
    public const string CloudWarning = "If you play on a computer too and want to keep its progress, do not press Send to Steam Cloud after this: Send would replace the saves in Steam Cloud with these.";
    private const string CloudWarningZh = "如果你同时在电脑上游玩且想保留电脑进度，操作后请勿点击“发送到 Steam 云存档”，否则会用当前存档覆盖云端存档。";

    public static string QuestionFor(string device = "iPhone") => LauncherText.Pick(
        $"Unlock everything when the game starts next?\nYour saves are copied to a backup on this {device} first. The game cannot undo Unlock all, and your progress in Steam Cloud stays as it is unless you press Send.\n" + CloudWarning,
        $"要在下次启动游戏时全部解锁吗？\n系统会先在此 {device} 上备份你的存档。游戏内无法撤销全部解锁；除非你手动点击“发送”，否则 Steam 云存档不会受影响。\n" + CloudWarningZh);

    public static string Status(UnlockAllState state, string device = "iPhone") => state switch
    {
        UnlockAllState.Queued => LauncherText.Pick(
            "Unlock all is queued: the game applies it when it starts next, before its main menu. Your saves were backed up first. Cancel it here to play without it.\n" + CloudWarning,
            "已加入全部解锁队列：下次启动游戏进入主菜单前将自动生效，原存档已提前备份。你也可以在此取消。\n" + CloudWarningZh),
        UnlockAllState.Unavailable => LauncherText.Pick(
            What + $"\nThe game version on this {device} does not have the unlock all command this app runs, so Unlock all is not offered.",
            WhatZh + $"\n此 {device} 上当前的游戏版本不包含该命令，暂不支持全部解锁。"),
        _ => LauncherText.Pick(
            What + $"\nYour saves are copied to a backup on this {device} first.\n" + CloudWarning,
            WhatZh + $"\n操作前会先在此 {device} 上自动备份你的存档。\n" + CloudWarningZh),
    };

    /// <summary>The home screen row's value.</summary>
    public static string RowValue(bool queued) => queued ? LauncherText.Pick("Unlock all queued", "待全部解锁") : "";

    public static Notice Queued(string? backup) => Notice.Success(
        LauncherText.Pick("Unlock all queued", "已加入全部解锁队列"),
        LauncherText.Pick(
            (backup == null ? "There were no saves to back up." : $"Your saves are backed up in {Path.GetFileName(backup)}.") + " Unlock all is applied when the game starts next.",
            (backup == null ? "当前没有可备份的存档。" : $"存档已备份至 {Path.GetFileName(backup)}。") + "下次启动游戏时将自动执行全部解锁。"));

    public static Notice NotQueued(Exception error) => Notice.Failure(
        LauncherText.Pick("Unlock all not queued", "未能加入全部解锁队列"),
        LauncherText.Pick(
            "Your saves could not be backed up, or Unlock all could not be noted for the next start (" + error.GetType().Name + "). Nothing was changed.",
            $"无法备份存档或写入解锁标记（{error.GetType().Name}），未做任何更改。"));

    public static readonly Notice Cancelled = Notice.Success("Unlock all cancelled", "The game starts without it. The backup of your saves is kept.");

    public static readonly Notice NotCancelled = Notice.Failure("Unlock all still queued", "It could not be cancelled. Try again.");

    public static Notice CancelledNotice => LauncherText.IsChinese
        ? Notice.Success("已取消全部解锁", "下次启动游戏不会执行解锁，之前创建的存档备份仍会保留。")
        : Cancelled;

    public static Notice NotCancelledNotice => LauncherText.IsChinese
        ? Notice.Failure("仍处于全部解锁队列中", "未能取消，请重试。")
        : NotCancelled;
}
