using STS2Mobile.GamePatcher;
using STS2Mobile.Platform;
using STS2Mobile.Steam.Depot;

namespace STS2Mobile.Launcher;

/// <summary>What a button on the version screen does.</summary>
public enum VersionAction
{
    /// <summary>Steam's current build of the installed branch replaces the game.</summary>
    Update,
    SwitchToStable,
    SwitchToBeta,
    /// <summary>Ask Steam again, after it could not be reached.</summary>
    CheckAgain,
    Delete,
}

/// <summary>One button: its label is also what <c>STS2_AUTO_TAP</c> presses.</summary>
public sealed record VersionButton(string Label, VersionAction Action, bool Primary = false, bool Danger = false);

/// <summary>One line of the screen's ledger: what it is about, and how that stands.</summary>
public sealed record VersionFact(string Label, string Value);

/// <summary>Steam's current builds of the two branches, as last asked; a branch it does not offer this account is null.</summary>
public sealed record BuildsOnSteam(BranchBuild? Normal, BranchBuild? Beta)
{
    public BranchBuild? For(string branch) => branch == GameInstaller.BetaBranch ? Beta : branch == GameInstaller.NormalBranch ? Normal : null;
}

/// <summary>Where things stand when the version screen is drawn.</summary>
/// <param name="Installed">The game on this iPhone, or null if nothing says which build it is.</param>
/// <param name="Steam">Steam's builds now, or null if Steam could not be asked.</param>
/// <param name="SteamFailure">Why Steam could not be asked, when <paramref name="Steam"/> is null.</param>
public sealed record VersionFacts(InstalledBuild? Installed, BuildsOnSteam? Steam, string? SteamFailure = null, string Device = "iPhone");

/// <summary>
/// What the version screen says and offers: the game on this device against what Steam serves now, whether an update is available,
/// and Update, Switch and Delete. Decided here so the view only draws it. Nothing here asks Steam or changes a file.
/// </summary>
public sealed record VersionScreen(string Heading, string Status, IReadOnlyList<VersionFact> Facts, IReadOnlyList<VersionButton> Buttons, bool UpdateAvailable)
{
    public const string Title = "Game version";
    public const string UpdateLabel = "Update";
    public const string SwitchToStableLabel = "Switch to Stable";
    public const string SwitchToBetaLabel = "Switch to Beta";
    public const string CheckAgainLabel = "Ask Steam again";
    public const string DeleteLabel = "Delete the game";

    public static string TitleText => LauncherText.Pick(Title, "游戏版本");
    public static string UpdateLabelText => LauncherText.Pick(UpdateLabel, "更新游戏");
    public static string SwitchToStableLabelText => LauncherText.Pick(SwitchToStableLabel, "切换到正式版");
    public static string SwitchToBetaLabelText => LauncherText.Pick(SwitchToBetaLabel, "切换到测试版");
    public static string CheckAgainLabelText => LauncherText.Pick(CheckAgainLabel, "重新查询 Steam");
    public static string DeleteLabelText => LauncherText.Pick(DeleteLabel, "删除游戏");

    public static VersionScreen For(VersionFacts facts)
    {
        string device = facts.Device;
        var installed = facts.Installed;
        var lines = new List<VersionFact>
        {
            new(LauncherText.Pick($"On this {device}", $"当前 {device} 上"),
                installed == null ? LauncherText.Pick("A game of unknown version", "未知版本的游戏") : GameInstallMessages.Describe(installed))
        };
        if (installed is { Build: > 0 })
            lines.Add(new(LauncherText.Pick("Its Steam build", "Steam 构建号"), installed.Build.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var buttons = new List<VersionButton>();
        string status;
        bool update = false;
        if (facts.Steam is not { } steam)
        {
            status = LauncherText.Pick(
                $"Steam could not be asked which builds it has now{(facts.SteamFailure == null ? "" : " (" + facts.SteamFailure + ")")}. The game on this {device} is unchanged.",
                $"无法向 Steam 查询最新版本{(facts.SteamFailure == null ? "" : "（" + facts.SteamFailure + "）")}，此 {device} 上的游戏未做任何改动。");
            buttons.Add(new(CheckAgainLabelText, VersionAction.CheckAgain, Primary: true));
        }
        else
        {
            lines.Add(new(LauncherText.Pick("Steam's Stable now", "Steam 当前正式版"), Describe(steam.Normal, installed, device)));
            lines.Add(new(LauncherText.Pick("Steam's Beta now", "Steam 当前测试版"), Describe(steam.Beta, installed, device)));
            update = IsUpdateAvailable(installed, steam);
            string branch = installed is { Branch.Length: > 0 } ? GameInstallMessages.Name(installed.Branch) : "";
            bool upToDate = !update && branch.Length > 0 && steam.For(installed!.Branch) != null;
            status = update
                ? LauncherText.Pick(
                    $"Update available: Steam's {branch} has a different build from the one on this {device}. Updating deletes the game and downloads the new build. {GameInstallMessages.KeptOn(device)}",
                    $"有可用更新：Steam 上的{branch}已有新版本。更新会先删除旧游戏再下载新构建。{GameInstallMessages.KeptOn(device)}")
                : upToDate
                    ? LauncherText.Pick(
                        $"Up to date with Steam's {branch}. The app never updates the game on its own.",
                        $"已是 Steam {branch}的最新版本。本应用不会自动更新游戏。")
                    : LauncherText.Pick(
                        $"Choose a version from Steam to replace the game on this {device}. The app never updates the game on its own.",
                        $"从 Steam 选择一个版本来替换此 {device} 上的游戏。本应用不会自动更新游戏。");
            if (update) buttons.Add(new(UpdateLabelText, VersionAction.Update, Primary: true));
            // Either branch, tested or not: an untested build's code is checked when the button is pressed, before anything is downloaded or deleted.
            // Keep branch switching secondary when the installed build is already up to date.
            if (steam.Normal != null && installed?.Branch != GameInstaller.NormalBranch) buttons.Add(new(SwitchToStableLabelText, VersionAction.SwitchToStable, Primary: !update && !upToDate && buttons.Count == 0));
            if (steam.Beta != null && installed?.Branch != GameInstaller.BetaBranch) buttons.Add(new(SwitchToBetaLabelText, VersionAction.SwitchToBeta, Primary: !update && !upToDate && buttons.Count == 0));
        }
        if (installed is { Tested: false })
        {
            var skipped = installed.Skipped;
            status += skipped.Count == 0
                ? LauncherText.Pick(
                    "\nThis build has not been tested with this app, but every change the app makes was applied to it.",
                    "\n此构建尚未经过本应用完整测试，但所有适配补丁均已成功应用。")
                : LauncherText.Pick(
                    $"\nThis build has not been tested with this app. It plays without: {string.Join("; ", skipped.Select(patch => patch.Name))}.",
                    $"\n此构建尚未经过完整测试，以下补丁未生效：{string.Join("；", skipped.Select(patch => patch.Name))}。");
        }
        buttons.Add(new(DeleteLabelText, VersionAction.Delete, Danger: true));
        return new VersionScreen(TitleText, status, lines, buttons, update);
    }

    /// <summary>Steam's build of the installed branch is another manifest than the one installed. A new build number alone is not an update: it also moves when only another system's files changed.</summary>
    public static bool IsUpdateAvailable(InstalledBuild? installed, BuildsOnSteam? steam) =>
        installed is { Branch.Length: > 0, Manifest: > 0 } && steam?.For(installed.Branch) is { } now && now.ManifestId != installed.Manifest;

    /// <summary>The branch a button switches to.</summary>
    public static string BranchOf(VersionAction action, InstalledBuild? installed) => action switch
    {
        VersionAction.SwitchToStable => GameInstaller.NormalBranch,
        VersionAction.SwitchToBeta => GameInstaller.BetaBranch,
        _ => installed?.Branch ?? "",
    };

    private static string Describe(BranchBuild? build, InstalledBuild? installed, string device)
    {
        if (build == null) return LauncherText.Pick("not offered to this account", "此账号不可用");
        var profile = GameProfile.ForManifest(build.ManifestId);
        string tested = profile != null
            ? LauncherText.Pick($"v{profile.Version}, tested", $"v{profile.Version}，已测试")
            : LauncherText.Pick("untested", "未测试");
        string same = installed != null && installed.Manifest == build.ManifestId
            ? LauncherText.Pick($", the one on this {device}", $"，当前已安装在此 {device} 上")
            : "";
        return LauncherText.Pick($"build {build.BuildId}, {tested}{same}", $"构建 {build.BuildId}，{tested}{same}");
    }
}
