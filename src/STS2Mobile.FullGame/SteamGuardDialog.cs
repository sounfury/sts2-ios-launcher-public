using System;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using STS2Mobile.Launcher;
using STS2Mobile.Platform;

namespace STS2Mobile.FullGame;

/// <summary>
/// Shows Steam Guard steps on the launcher view for one sign-in attempt. Steam calls it from a
/// background thread, so every view change is deferred to the main thread.
/// </summary>
public sealed class SteamGuardDialog : ISteamGuardPrompt, IDisposable
{
    private readonly LauncherView _view;
    private readonly CancellationToken _attempt;
    private TaskCompletionSource<string>? _pendingCode;
    private CancellationTokenRegistration _cancelPendingCode;

    public SteamGuardDialog(LauncherView view, CancellationToken attempt)
    {
        _view = view;
        _attempt = attempt;
    }

    public void AwaitingMobileApproval() => Callable.From(() => _view.ShowWorking(
        LauncherText.Pick(
            "Open the Steam app, approve this sign-in under Steam Guard, then come back here.",
            "请打开 Steam 手机应用，在 Steam 令牌中确认此次登录，然后返回这里。"), canGoBack: true)).CallDeferred();

    public Task<string> RequestCodeAsync(string? sentTo, bool previousCodeWasIncorrect)
    {
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingCode = pending;
        _cancelPendingCode.Dispose();
        // Backing out must release Steam's wait as well, or the attempt would never end.
        _cancelPendingCode = _attempt.Register(() => pending.TrySetCanceled(_attempt));
        string source = sentTo == null
            ? LauncherText.Pick("Enter the Steam Guard code shown in the Steam app.", "请输入 Steam 应用中显示的令牌验证码。")
            : LauncherText.Pick("Enter the Steam Guard code emailed to " + sentTo + ".", $"请输入已发送至 {sentTo} 的 Steam 令牌验证码。");
        string prompt = previousCodeWasIncorrect
            ? LauncherText.Pick("That code was not accepted. ", "验证码无效。") + source
            : source;
        Callable.From(() => _view.ShowGuardCode(prompt)).CallDeferred();
        return pending.Task;
    }

    /// <summary>Called on the main thread when the player submits a code.</summary>
    public void Submit(string code)
    {
        if (_pendingCode?.TrySetResult(code) == true) _view.ShowWorking(LauncherText.Pick("Checking the code with Steam...", "正在向 Steam 验证令牌..."));
    }

    public void Dispose() => _cancelPendingCode.Dispose();
}
