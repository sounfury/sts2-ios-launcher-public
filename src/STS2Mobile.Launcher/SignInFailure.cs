using System.Net.Http;
using SteamKit2;
using SteamKit2.Authentication;
using STS2Mobile.Platform;
using STS2Mobile.Steam.Auth;
using STS2Mobile.Steam.Connection;

namespace STS2Mobile.Launcher;

/// <summary>Turns a sign-in failure into one sentence the player can act on. Details stay in the log.</summary>
public static class SignInFailure
{
    public static string Describe(Exception error, string device = "iPhone") => error switch
    {
        AuthenticationException { Result: EResult.InvalidPassword } => LauncherText.Pick(
            "Steam did not accept that account name or password.",
            "Steam 拒绝了该账号名或密码。"),
        AuthenticationException { Result: EResult.RateLimitExceeded or EResult.AccountLoginDeniedThrottle } => LauncherText.Pick(
            "Steam is limiting sign-in attempts for now. Wait a while before trying again.",
            "Steam 暂时限制了登录尝试，请稍等片刻再试。"),
        AuthenticationException { Result: EResult.Expired or EResult.FileNotFound } => LauncherText.Pick(
            "That sign-in request expired. Start again.",
            "本次登录请求已过期，请重新开始。"),
        AuthenticationException { Result: EResult.AccessDenied } => LauncherText.Pick(
            "The sign-in was declined in the Steam app.",
            "登录已在 Steam 应用中被拒绝。"),
        AuthenticationException rejected => LauncherText.Pick(
            "Steam refused the sign-in (" + rejected.Result + ").",
            $"Steam 拒绝了登录请求（{rejected.Result}）。"),
        SteamLoginFailedException { Result: var result } when SteamLoginSession.IsServerBusy(result) => LauncherText.Pick(
            "Steam is busy right now. Try again in a moment.",
            "Steam 当前繁忙，请稍后再试。"),
        SteamLoginFailedException { Result: EResult.RateLimitExceeded or EResult.AccountLoginDeniedThrottle } => LauncherText.Pick(
            "Steam is limiting sign-in attempts for now. Wait a while before trying again.",
            "Steam 暂时限制了登录尝试，请稍等片刻再试。"),
        SteamLoginFailedException refused => LauncherText.Pick(
            $"Steam no longer accepts the sign-in stored on this {device} ({refused.Result}). Sign in again.",
            $"Steam 不再接受此 {device} 上保存的登录状态（{refused.Result}），请重新登录。"),
        SteamTokenUnavailableException { InnerException: null } => LauncherText.Pick(
            $"The Steam sign-in on this {device} can no longer be read. Sign in again.",
            $"无法读取此 {device} 上保存的 Steam 登录信息，请重新登录。"),
        SteamTokenUnavailableException => LauncherText.Pick(
            $"Steam was not used because the sign-in on this {device} was not unlocked. Try again, and use Face ID or your passcode when asked.",
            $"由于未解锁此 {device} 上的登录凭证，未能连接 Steam。请重试并在提示时完成面容 ID 或密码验证。"),
        UnauthorizedAccessException => LauncherText.Pick(
            "This Steam account does not own Slay the Spire 2. Sign in with an account that does.",
            "此 Steam 账号未拥有《杀戮尖塔 2》，请换用已购买游戏的账号登录。"),
        TimeoutException or HttpRequestException => LauncherText.Pick(
            "Steam could not be reached. Check the connection and try again.",
            "无法连接到 Steam，请检查网络后重试。"),
        _ => LauncherText.Pick(
            "Sign-in could not continue (" + error.GetType().Name + "). Try again.",
            $"无法继续登录（{error.GetType().Name}），请重试。"),
    };

    /// <summary>The game itself failed to start after a good sign-in: not the sign-in's fault, so it does not say so.</summary>
    public static string DescribeGameStart(Exception error) => LauncherText.Pick(
        "The game could not start (" + error.GetType().Name + "). Your saves are unchanged. Press Play to try again.",
        $"游戏未能启动（{error.GetType().Name}），你的存档未受影响。请点击“开始游戏”重试。");
}
