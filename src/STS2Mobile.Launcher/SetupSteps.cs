using STS2Mobile.Platform;

namespace STS2Mobile.Launcher;

/// <summary>The steps from a new install to the game, in the order the player goes through them.</summary>
public enum SetupStep
{
    SignIn,
    Ownership,
    Download,
    Prepare,
    Effects,
    Reopen,
    Play,
}

public enum SetupStepState
{
    Done,
    Current,
    Waiting,
}

public readonly record struct SetupStepView(string Label, SetupStepState State);

/// <summary>What the row of steps on the setup screens says, so the view only draws it.</summary>
public static class SetupSteps
{
    private static readonly (SetupStep Step, string English, string Chinese)[] Labels =
    [
        (SetupStep.SignIn, "Sign in", "登录"),
        (SetupStep.Ownership, "Ownership", "验证"),
        (SetupStep.Download, "Download", "下载"),
        (SetupStep.Prepare, "Prepare", "准备"),
        (SetupStep.Effects, "Effects", "着色器"),
        (SetupStep.Reopen, "Reopen", "重启"),
        (SetupStep.Play, "Play", "游玩"),
    ];

    /// <summary>Everything before <paramref name="current"/> is done, even a step this run skipped because its result was already here.</summary>
    public static IReadOnlyList<SetupStepView> For(SetupStep current) =>
        Labels.Select(entry => new SetupStepView(LauncherText.Pick(entry.English, entry.Chinese),
            entry.Step < current ? SetupStepState.Done : entry.Step == current ? SetupStepState.Current : SetupStepState.Waiting)).ToList();
}
