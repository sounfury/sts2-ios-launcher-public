using STS2Mobile.Platform;

namespace STS2Mobile.Launcher;

/// <summary>
/// What the launcher says about the Steam sign-in when mods with code are on. A launch with code mods holds the sign-in only when the
/// player chose Steam multiplayer before Play, and needs the Face ID or passcode lock on it. The labels are also what
/// <c>STS2_AUTO_TAP</c> presses.
/// </summary>
public static class ModSignIn
{
    public const string Heading = "Mods with code";
    public const string LockQuestion = "Mods with code are on. A code mod runs with the app's access, so playing with one needs the Face ID or passcode lock "
        + "on your Steam sign-in: then no mod can use the sign-in without you seeing the prompt. Turn the lock on and play?";
    public const string LockConfirm = "Turn on the lock and play";
    public const string LockCancel = "Cancel";

    public static string HeadingText => LauncherText.Pick(Heading, "代码模组");
    public static string LockQuestionText => LauncherText.Pick(
        LockQuestion,
        "当前已启用代码模组。代码模组与应用在同一进程内运行，因此游玩时需要为 Steam 登录凭证开启面容 ID 或密码锁，防止模组在未经提示的情况下使用登录凭证。要开启锁定并开始游戏吗？");
    public static string LockConfirmText => LauncherText.Pick(LockConfirm, "开启锁定并开始游戏");
    public static string LockCancelText => LauncherText.Pick(LockCancel, "取消");

    public static string NoPasscodeFor(string device = "iPhone") => LauncherText.Pick(
        $"This {device} has no passcode, so your Steam sign-in cannot be locked and a code mod can read it without a prompt. "
        + "Set a passcode in Settings to lock it.",
        $"此 {device} 未设置锁屏密码，无法锁定 Steam 登录凭证，代码模组可能会在无提示的情况下读取它。请先在系统“设置”中设置锁屏密码。");

    public const string MultiplayerButton = "Steam multiplayer this launch";
    public const string MultiplayerOn = "On: mods can use Steam lobbies. Face ID unlocks your sign-in once, when you press Play. If Steam disconnects, reopen the app";
    public const string MultiplayerOff = "Off: the game gets no Steam connection, so mods cannot use your sign-in. Mods that use Steam lobbies need it on";

    public const string SigningIn = "Signing in to Steam for multiplayer...";
    public const string NotSignedIn = "Not signed in to Steam";
    public const string PlayWithout = " Or turn off Steam multiplayer to play without it.";

    public static string MultiplayerButtonText => LauncherText.Pick(MultiplayerButton, "本次启动启用 Steam 联机");
    public static string MultiplayerOnText => LauncherText.Pick(
        MultiplayerOn,
        "已开启：模组可使用 Steam 大厅。点击“开始游戏”时将通过面容 ID 解锁一次登录凭证；若断线请重新打开应用。");
    public static string MultiplayerOffText => LauncherText.Pick(
        MultiplayerOff,
        "已关闭：游戏不连接 Steam，模组无法使用你的登录凭证。使用 Steam 大厅的联机模组需开启此项。");
    public static string SigningInText => LauncherText.Pick(SigningIn, "正在登录 Steam 以启用联机...");
    public static string NotSignedInText => LauncherText.Pick(NotSignedIn, "未登录 Steam");
    public static string PlayWithoutText => LauncherText.Pick(PlayWithout, " 也可以关闭 Steam 联机开关直接单人游玩。");

    public static string Starting(bool steamMultiplayer) => steamMultiplayer
        ? LauncherText.Pick("Starting the game with Steam multiplayer...", "正在以 Steam 联机模式启动游戏...")
        : LauncherText.Pick("Starting the game without Steam multiplayer...", "正在启动游戏（不含 Steam 联机）...");
}
