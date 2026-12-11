using STS2Mobile.Platform;

namespace STS2Mobile.Launcher;

/// <summary>How a sign-out ended.</summary>
/// <param name="Revoked">Steam confirmed that the sign-in's refresh token can never be used again.</param>
/// <param name="Forgotten">The sign-in is gone from this iPhone and does not come back at the next launch.</param>
public sealed record SignOutResult(bool Revoked, bool Forgotten);

/// <summary>
/// What the player reads about signing out on the Steam account screen. Signing out ends the sign-in on Steam's side too, and the game
/// and saves stay; the labels are also what <c>STS2_AUTO_TAP</c> presses.
/// </summary>
public static class SignOut
{
    public const string Heading = "Steam account";
    public const string ButtonLabel = "Sign out";
    public const string ConfirmLabel = "Sign out of Steam";
    public const string CancelLabel = "Cancel";
    public const string Working = "Signing out of Steam...";

    public static string HeadingText => LauncherText.Pick(Heading, "Steam 账号");
    public static string ButtonLabelText => LauncherText.Pick(ButtonLabel, "退出登录");
    public static string ConfirmLabelText => LauncherText.Pick(ConfirmLabel, "退出 Steam 登录");
    public static string CancelLabelText => LauncherText.Pick(CancelLabel, "取消");
    public static string WorkingText => LauncherText.Pick(Working, "正在退出 Steam 登录...");

    public static string QuestionFor(string device = "iPhone") => LauncherText.Pick(
        $"Sign out of Steam on this {device}?\nThe game and your saves stay on this {device}. To play again, you sign in again.",
        $"要在此 {device} 上退出 Steam 吗？\n游戏和存档会保留在此 {device} 上，下次游玩时需重新登录。");

    public static Notice Result(SignOutResult result, string device = "iPhone")
    {
        string kept = LauncherText.Pick(
            $"The game and your saves are still on this {device}.",
            $"游戏和存档仍保留在此 {device} 上。");
        return result switch
        {
            { Forgotten: false, Revoked: true } => Notice.Failure(
                LauncherText.Pick("Sign-in not deleted", "未能清除本地登录"),
                LauncherText.Pick(
                    $"Steam has ended this {device}'s sign-in, so it no longer works, but it could not be deleted from this {device}. Sign in again to play. ",
                    $"Steam 已注销此 {device} 的授权，但本地凭证未能删除。请重新登录后游玩。") + kept),
            { Forgotten: false } => Notice.Failure(
                LauncherText.Pick("Not signed out", "未能退出登录"),
                LauncherText.Pick(
                    $"The sign-in could not be deleted from this {device}, so it may come back when the app opens again. Try Sign out again. ",
                    $"无法从此 {device} 删除登录凭证，重新打开应用时可能仍处于登录状态，请再次尝试退出。") + kept),
            { Revoked: true } => Notice.Success(
                LauncherText.Pick("Signed out", "已退出登录"),
                LauncherText.Pick(
                    $"This {device} is signed out of Steam, and Steam has ended its sign-in. Sign in again to play. ",
                    $"此 {device} 已退出 Steam，Steam 端授权也已注销。重新登录后即可继续游玩。") + kept),
            _ => Notice.Failure(
                LauncherText.Pick($"Signed out on this {device} only", $"仅在此 {device} 上退出"),
                LauncherText.Pick(
                    $"This {device} is signed out, but Steam could not be told to end the sign-in. It may still be listed under Authorized Devices in your Steam account's settings, where you can remove it. ",
                    $"此 {device} 已退出登录，但未能通知 Steam 注销会话。你可在 Steam 账号设置的“已授权设备”中手动移除。") + kept),
        };
    }
}
