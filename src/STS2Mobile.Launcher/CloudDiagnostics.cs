using System.Net;
using System.Net.Http;
using SteamKit2;
using STS2Mobile.Platform;
using STS2Mobile.Steam.Auth;
using STS2Mobile.Steam.Connection;
using STS2Mobile.Steam.Network;

namespace STS2Mobile.Launcher;

/// <summary>
/// Turns Steam Cloud transfer and listing failures into messages that say what to do, without signed URL paths or tokens.
/// </summary>
public static class CloudDiagnostics
{
    private static string OperationText(string operation) => !LauncherText.IsChinese ? operation : operation switch
    {
        "download" => "下载",
        "upload" => "上传",
        "check" => "检查",
        "listing" => "获取列表",
        _ => operation,
    };

    public static string Describe(Exception error, string operation, string device = "iPhone")
    {
        string op = OperationText(operation);
        if (error is NetworkPolicyException policy)
        {
            string host = string.IsNullOrEmpty(policy.Destination) ? LauncherText.Pick("an unrecognized server", "未知服务器") : policy.Destination;
            return policy.Failure switch
            {
                NetworkPolicyFailure.Redirect => LauncherText.Pick(
                    $"Steam Cloud redirected the {operation} to {host}, which this app does not follow. Try again, or report this address if it keeps happening.",
                    $"Steam 云存档将{op}重定向至 {host}，本应用默认拒绝跟随重定向。请重试，若持续出现请反馈此域名。"),
                NetworkPolicyFailure.InvalidDestination => LauncherText.Pick(
                    $"Steam Cloud tried to use {host}, which is outside this app's allowed storage hosts. Report this address so it can be reviewed.",
                    $"Steam 云存档尝试访问 {host}，该地址不在本应用允许的存储域名白名单内，请反馈此域名以便审核加入。"),
                _ => LauncherText.Pick(
                    $"The {operation} was blocked by this app's network policy ({policy.Failure}, {host}).",
                    $"本次{op}被应用的网络策略拦截（{policy.Failure}，{host}）。"),
            };
        }
        if (error is SteamTokenUnavailableException token)
            return token.InnerException == null
                ? LauncherText.Pick(
                    $"The Steam sign-in on this {device} can no longer be read. Sign in again under Steam account.",
                    $"无法读取此 {device} 上的 Steam 登录信息，请在“Steam 账号”中重新登录。")
                : LauncherText.Pick(
                    "Steam Cloud was not used because the stored sign-in was not unlocked. Try again and complete Face ID or passcode verification.",
                    "未解锁已保存的登录凭证，未能使用 Steam 云存档。请重试并完成面容 ID 或密码验证。");
        if (error is SteamLoginFailedException login)
            return SignInFailure.Describe(login, device);
        if (error is CloudRequestException cloud)
            return cloud.Result switch
            {
                EResult.LimitExceeded or EResult.DiskFull => LauncherText.Pick(
                    "Your Steam Cloud storage quota for Slay the Spire 2 is full.",
                    "你的《杀戮尖塔 2》Steam 云存档空间已满。"),
                EResult.AccessDenied or EResult.NotLoggedOn or EResult.InvalidLoginAuthCode => LauncherText.Pick(
                    "Steam refused the Cloud request (" + cloud.Result + "). Sign in again under Steam account.",
                    $"Steam 拒绝了云存档请求（{cloud.Result}），请在“Steam 账号”中重新登录。"),
                EResult.TooManyPending or EResult.Busy or EResult.ServiceUnavailable or EResult.TryAnotherCM or EResult.RateLimitExceeded => LauncherText.Pick(
                    "Steam Cloud is busy right now (" + cloud.Result + "). Wait a moment and try again.",
                    $"Steam 云存档当前繁忙（{cloud.Result}），请稍后重试。"),
                EResult.RemoteFileConflict => LauncherText.Pick(
                    "Steam Cloud reported a file conflict. Try Get from Steam Cloud first, or wait for your other device to finish syncing.",
                    "Steam 云存档报告文件冲突。请先尝试从 Steam 云存档获取，或等待其他设备同步完成。"),
                EResult.FileNotFound => LauncherText.Pick(
                    "A file listed by Steam Cloud is no longer there. Try again to refresh the list.",
                    "Steam 云存档列表中的某个文件已不存在，请重试以刷新列表。"),
                _ => LauncherText.Pick(
                    $"Steam Cloud refused the {operation} ({cloud.Method}: {cloud.Result}). Try again.",
                    $"Steam 云存档拒绝了{op}（{cloud.Method}: {cloud.Result}），请重试。"),
            };
        if (error is HttpRequestException http)
            return http.StatusCode switch
            {
                HttpStatusCode.Forbidden => LauncherText.Pick(
                    $"Steam Cloud storage refused the {operation} (HTTP 403). The signed transfer link may have expired; try again.",
                    $"Steam 云存储拒绝了{op}（HTTP 403），签名传输链接可能已过期，请重试。"),
                HttpStatusCode.NotFound => LauncherText.Pick(
                    $"A file was not found on Steam Cloud storage (HTTP 404). Try again to refresh the list.",
                    "Steam 云存储中未找到该文件（HTTP 404），请重试以刷新列表。"),
                HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable or HttpStatusCode.BadGateway or HttpStatusCode.GatewayTimeout => LauncherText.Pick(
                    $"Steam Cloud storage is temporarily unavailable (HTTP {(int)http.StatusCode}). Wait a moment and try again.",
                    $"Steam 云存储暂时不可用（HTTP {(int)http.StatusCode}），请稍后重试。"),
                { } status => LauncherText.Pick(
                    $"Steam Cloud storage returned HTTP {(int)status} during the {operation}. Try again.",
                    $"Steam 云存储在{op}时返回 HTTP {(int)status}，请重试。"),
                _ => LauncherText.Pick(
                    $"Could not reach Steam Cloud storage during the {operation}. Check your internet connection and try again.",
                    $"{op}期间无法连接到 Steam 云存储，请检查网络后重试。"),
            };
        if (error is TimeoutException)
            return LauncherText.Pick(
                $"Steam Cloud took too long to respond during the {operation}. Check your connection and try again.",
                $"Steam 云存档在{op}期间响应超时，请检查网络后重试。");
        if (error is NotSupportedException unsupported)
            return unsupported.Message;
        if (error is FileNotFoundException missing)
            return missing.Message + LauncherText.Pick(" Try again to refresh the list.", " 请重试以刷新列表。");
        if (error is InvalidDataException invalid)
            return invalid.Message + LauncherText.Pick(" Try again.", " 请重试。");
        if (error is IOException { HResult: 28 })
            return LauncherText.Pick(
                $"This {device} ran out of storage space. Free up space and try again.",
                $"此 {device} 存储空间不足，请清理空间后重试。");
        return LauncherText.Pick(
            $"The Steam Cloud {operation} failed ({error.GetType().Name}). Check your connection and try again.",
            $"Steam 云存档{op}失败（{error.GetType().Name}），请检查网络后重试。");
    }
}
