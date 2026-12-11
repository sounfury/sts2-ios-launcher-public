using STS2Mobile.Platform;

namespace STS2Mobile.Launcher;

/// <summary>What the Steam account screen says about locking the stored sign-in with Face ID, Touch ID or the passcode.</summary>
public static class SteamAccount
{
    public const string Working = "Changing the lock on the Steam sign-in...";
    public const string NotChanged = "The lock on the Steam sign-in was not changed. Try again.";

    public static string WorkingText => LauncherText.Pick(Working, "正在更改 Steam 登录锁状态...");
    public static string NotChangedText => LauncherText.Pick(NotChanged, "未能更改 Steam 登录锁设置，请重试。");

    public static string NoPasscodeFor(string device = "iPhone") => LauncherText.Pick(
        $"This {device} has no passcode, so the Steam sign-in cannot be locked. Set a passcode in Settings, then turn the lock on again.",
        $"此 {device} 未设置锁屏密码，无法锁定 Steam 登录凭证。请先在系统“设置”中设置密码，再重新开启锁定。");

    public static string LockButton(bool lockToken) => lockToken
        ? LauncherText.Pick("Turn off the Face ID or passcode lock", "关闭面容 ID 或密码锁")
        : LauncherText.Pick("Turn on the Face ID or passcode lock", "开启面容 ID 或密码锁");

    public static string Describe(bool lockToken, bool tokenLocked, string device = "iPhone") => (lockToken, tokenLocked) switch
    {
        (true, true) => LauncherText.Pick(
            "The app asks for Face ID or your passcode before using Steam, such as downloads, Workshop, or Steam Cloud. Offline play does not prompt.",
            "在进行下载、创意工坊或 Steam 云存档等操作前，应用会要求验证面容 ID 或密码。离线游玩不会弹窗。"),
        (true, false) => LauncherText.Pick(
            $"Set a passcode in Settings on this {device} to lock your Steam sign-in.",
            $"请在此 {device} 的系统“设置”中设置锁屏密码，以锁定 Steam 登录凭证。"),
        _ => LauncherText.Pick(
            "Steam downloads, Workshop, and Steam Cloud connect without prompting.",
            "Steam 下载、创意工坊和云存档将直接连接，无需验证提示。"),
    };
}
