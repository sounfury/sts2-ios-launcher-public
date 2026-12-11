using STS2Mobile.Platform;

namespace STS2Mobile.Launcher;

/// <summary>Which first screen the launcher shows: nothing goes to Steam until the player chooses on it.</summary>
public enum EntryKind
{
    /// <summary>No stored sign-in: the ways to sign in.</summary>
    SignIn,
    /// <summary>Signed in, with no game to play: the way to get one.</summary>
    GetGame,
    /// <summary>Signed in, with a game: Play, and a row for each thing the player can look after.</summary>
    Home,
}

/// <summary>Where things stand when the launcher shows its first screen.</summary>
/// <param name="SignedIn">A sign-in is stored on this iPhone.</param>
/// <param name="AccountName">The stored sign-in's account name, if known.</param>
/// <param name="NoGameReason">Why there is no game to play, or null when there is one.</param>
/// <param name="DownloadUnderWay">A download was started and has not finished, so it can carry on.</param>
/// <param name="InstalledVersion">The game version on this iPhone, as the player knows it, or null.</param>
/// <param name="InstalledBranch">Stable or Beta, if known.</param>
/// <param name="UpdateAvailable">Steam's build of that branch, as the version screen last saw it, is another one.</param>
/// <param name="OwnershipConfirmed">The stored sign-in has passed Steam's ownership check, so Play needs no connection.</param>
/// <param name="ModChangesPending">Mod changes were saved that the game does not have yet.</param>
/// <param name="UnlockAllQueued">Unlock all is queued for the next game start, from the Tools screen.</param>
/// <param name="AppVersion">The app's own version, where iOS says it.</param>
/// <param name="CodeModsOn">The game Play starts loads mods with code.</param>
/// <param name="SteamMultiplayer">The player chose Steam multiplayer for this launch, which only a launch with code mods asks.</param>
/// <param name="ModChangesNeedReopen">Play cannot prepare the pending mod changes, so they wait for the app to open again.</param>
public sealed record LauncherFacts(bool SignedIn, string? AccountName, string? NoGameReason, bool DownloadUnderWay, string? InstalledVersion,
    string? InstalledBranch = null, bool UpdateAvailable = false, bool ModsEnabled = false, bool OwnershipConfirmed = false, bool ModChangesPending = false,
    bool UnlockAllQueued = false, string? AppVersion = null, bool CodeModsOn = false, bool SteamMultiplayer = false, string Device = "iPhone",
    bool ModChangesNeedReopen = false);

/// <summary>One row of the home screen: what it is about, and how that stands now. The label is also the button the row is.</summary>
public sealed record HomeRow(string Label, string Value);

/// <summary>What the first screen says and offers, decided here so the view only draws it.</summary>
/// <param name="Status">The sentence under the heading.</param>
/// <param name="PrimaryAction">The label of the button at the bottom.</param>
/// <param name="Rows">The home screen's rows, top to bottom; empty on the other screens.</param>
/// <param name="OfferSignInAgain">The last attempt failed and the stored sign-in may be why, so another sign-in is offered.</param>
/// <param name="OfferGameVersion">The game version screen is reachable from here.</param>
/// <param name="SteamMultiplayer">The home screen's Steam multiplayer choice for this launch, or null where it is not offered.</param>
public sealed record EntryScreen(EntryKind Kind, string Heading, string Status, string PrimaryAction, IReadOnlyList<HomeRow> Rows, bool OfferSignInAgain, bool OfferGameVersion,
    bool? SteamMultiplayer = null, bool UpdateAvailable = false, bool ModChangesPending = false, bool OfflineReady = false)
{
    public const string DownloadUnderWay = "The download stopped before it finished.\nIt carries on from where it was.";

    public static string WelcomeText(string device = "iPhone") => LauncherText.Pick(
        $"Sign in to Steam to verify that you own the game.\nThis app keeps its saves in its own {device} sandbox.",
        $"登录 Steam 以验证你拥有此游戏。\n本应用会将存档保存在此 {device} 的独立沙盒中。");

    public static string WelcomeNoGameText(string device = "iPhone") => LauncherText.Pick(
        $"Sign in to Steam to download the game you own.\nThis app holds none of it, and keeps its saves in its own {device} sandbox.",
        $"登录 Steam 以下载你拥有的游戏。\n本应用不含游戏本体，存档保存在此 {device} 的独立沙盒中。");

    public static string NoGameText(string device = "iPhone") => LauncherText.Pick(
        $"The game is not on this {device} yet.",
        $"此 {device} 上尚未安装游戏。");

    public static string DownloadUnderWayText => LauncherText.Pick(
        DownloadUnderWay,
        "上次下载在完成前中断了。\n将从中断的位置继续下载。");

    public static string ReadyText(string device = "iPhone") => LauncherText.Pick(
        $"The game is on this {device}. Nothing is sent to Steam until you press Play.",
        $"游戏已安装在此 {device} 上。在你点击“开始游戏”前不会向 Steam 发送任何数据。");

    public static string ReadyOfflineText(string device = "iPhone") => LauncherText.Pick(
        $"The game is on this {device}. Play needs no connection to Steam, so it works offline too.",
        $"游戏已安装在此 {device} 上。开始游戏无需连接 Steam，离线也能游玩。");

    public const string GameVersionRow = "Game version";
    public const string CloudSavesRow = "Cloud saves";
    public const string AccountRow = "Steam account";
    public const string ModsRow = "Mods";
    public const string SettingsRow = "Settings";
    public const string ToolsRow = "Tools";
    public const string AboutRow = "About";

    public static string DisplayRowLabel(string rowKey) => rowKey switch
    {
        GameVersionRow => LauncherText.Pick(GameVersionRow, "游戏版本"),
        CloudSavesRow => LauncherText.Pick(CloudSavesRow, "云存档"),
        AccountRow => LauncherText.Pick(AccountRow, "Steam 账号"),
        ModsRow => LauncherText.Pick(ModsRow, "模组"),
        SettingsRow => LauncherText.Pick(SettingsRow, "设置"),
        ToolsRow => LauncherText.Pick(ToolsRow, "工具"),
        AboutRow => LauncherText.Pick(AboutRow, "关于"),
        _ => rowKey,
    };

    /// <summary>The first screen for <paramref name="facts"/>.</summary>
    /// <param name="message">Said instead of the usual sentence, for example why the last attempt stopped.</param>
    /// <param name="failed">The message is why the last attempt failed.</param>
    public static EntryScreen For(LauncherFacts facts, string? message = null, bool failed = false)
    {
        string device = facts.Device;
        if (!facts.SignedIn)
            return new(EntryKind.SignIn, LauncherText.Pick("Sign in to Steam", "登录 Steam"), message ?? (facts.NoGameReason == null ? WelcomeText(device) : WelcomeNoGameText(device)), "", [], false, false);
        if (facts.NoGameReason != null)
        {
            string status = message ?? (facts.DownloadUnderWay ? DownloadUnderWayText : facts.NoGameReason);
            string action = facts.DownloadUnderWay
                ? LauncherText.Pick("Continue the download", "继续下载")
                : LauncherText.Pick("Download the game", "下载游戏");
            return new(EntryKind.GetGame, LauncherText.Pick("Get the game", "获取游戏"), status, action, [], failed, facts.DownloadUnderWay);
        }
        string branchSuffix = string.IsNullOrEmpty(facts.InstalledBranch)
            ? ""
            : " " + GameInstallMessages.BranchDisplay(facts.InstalledBranch);
        HomeRow[] rows =
        [
            new(GameVersionRow, facts.UpdateAvailable ? LauncherText.Pick("Update available", "有可用更新")
                : facts.InstalledVersion is { } version ? "v" + version + branchSuffix : LauncherText.Pick($"On this {device}", $"在此 {device} 上")),
            new(CloudSavesRow, ""),
            new(AccountRow, facts.AccountName ?? LauncherText.Pick("Signed in", "已登录")),
            new(ModsRow, facts.ModChangesPending
                ? (facts.ModChangesNeedReopen
                    ? LauncherText.Pick("Changes apply after reopening", "重新打开后生效")
                    : LauncherText.Pick("Changes apply at Play", "点击开始游戏时生效"))
                : facts.ModsEnabled ? LauncherText.Pick("On", "开启") : LauncherText.Pick("Off", "关闭")),
            new(SettingsRow, ""),
            new(ToolsRow, ToolsScreen.RowValue(facts.UnlockAllQueued)),
            new(AboutRow, facts.AppVersion ?? ""),
        ];
        return new(EntryKind.Home, LauncherText.Pick("Slay the Spire 2", "杀戮尖塔 2"),
            message ?? (facts.OwnershipConfirmed ? ReadyOfflineText(device) : ReadyText(device)),
            LauncherText.Pick("Play", "开始游戏"), rows, failed, true,
            facts.CodeModsOn ? facts.SteamMultiplayer : null,
            facts.UpdateAvailable, facts.ModChangesPending, facts.OwnershipConfirmed);
    }
}
