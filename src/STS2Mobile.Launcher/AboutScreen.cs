using STS2Mobile.Platform;

namespace STS2Mobile.Launcher;

/// <summary>
/// What the player reads on the About screen: the app's version, what the project is, what it sends where (NETWORK.md), and the
/// third-party components the app holds with their licenses (THIRD_PARTY_NOTICES.md has the full notices).
/// </summary>
public static class AboutScreen
{
    public const string Heading = "About";
    public const string StoreLabel = "Slay the Spire 2 on the Steam Store";
    public const string NoticesHeading = "Third-party components";
    public const string NoticesFooter = "The notices, and where each license text comes from, are in THIRD_PARTY_NOTICES.md in the app's source repository.";

    public static string HeadingText => LauncherText.Pick(Heading, "关于");
    public static string StoreLabelText => LauncherText.Pick(StoreLabel, "在 Steam 商店查看《杀戮尖塔 2》");
    public static string NoticesHeadingText => LauncherText.Pick(NoticesHeading, "第三方组件");
    public static string NoticesFooterText => LauncherText.Pick(NoticesFooter, "完整的声明与各许可证来源见本应用源码仓库中的 THIRD_PARTY_NOTICES.md。");

    /// <param name="version">The version and build iOS has for the app, or null where it cannot say.</param>
    public static string Status((string Version, string Build)? version, string device = "iPhone") =>
        (version is { } known
            ? LauncherText.Pick($"STS2 Mobile {known.Version} (build {known.Build})", $"STS2 Mobile {known.Version}（构建 {known.Build}）")
            : "STS2 Mobile") + "\n"
        + LauncherText.Pick(
            "An unofficial fan project, not made or endorsed by Mega Crit. The app holds none of the game: it downloads Slay the Spire 2 from Steam after you sign in with an account that owns it.\n",
            "非官方玩家自制项目，与 Mega Crit 无关且未获其背书。本应用不包含任何游戏文件：登录拥有正版《杀戮尖塔 2》的 Steam 账号后，将直接从 Steam 下载游戏。\n")
        + Privacy(device);

    /// <summary>What the app sends where and how it keeps the sign-in, as the About screen's privacy card says it.</summary>
    public static string Privacy(string device = "iPhone") => LauncherText.Pick(
        "Without code mods, the app connects only to Steam and the storage Steam Cloud uses, to Mega Crit for the game's own requests, and to relays you approve for mods, "
        + "and sends no logs, screenshots or usage data to anyone. Your saves and runs go to your Steam Cloud only when you press Send and confirm. A code mod is trusted code that runs inside the app and is not held to this. "
        + $"Your password goes only to Steam and is not stored; the sign-in is kept in an encrypted file whose key stays in this {device}'s Keychain.",
        "在不启用代码模组时，本应用仅连接 Steam 及 Steam 云存档存储服务、游戏自身请求的 Mega Crit 服务，以及你为模组批准的中继服务器，"
        + "不会向任何第三方发送日志、截图或使用数据。仅当你点击“发送”并确认后，存档和对局记录才会上传至你的 Steam 云存档。代码模组是在应用内运行的受信任代码，不受此限制。"
        + $"你的密码仅发送给 Steam 且不会保存；登录凭证存于加密文件中，其密钥保存在此 {device} 的钥匙串中。");

    /// <summary>Each component the built app holds, with its license, in the order of THIRD_PARTY_NOTICES.md.</summary>
    public static readonly IReadOnlyList<(string Component, string License)> Notices =
    [
        ("Steam code from Eky's StS2-Launcher", "MIT"),
        ("Atkinson Hyperlegible typefaces", "SIL OFL 1.1"),
        ("Noto Sans SC", "SIL OFL 1.1"),
        ("Mono runtime and .NET libraries", "MIT"),
        ("GodotSharp", "MIT"),
        ("SteamKit2", "LGPL-2.1-only"),
        ("protobuf-net", "Apache-2.0"),
        ("ZstdSharp, System.IO.Hashing, QRCoder, Mono.Cecil", "MIT"),
        ("Harmony 2.4.2 (Lib.Harmony, with MonoMod and Iced)", "MIT"),
        ("astc-encoder", "Apache-2.0"),
        ("bcdec", "MIT"),
        ("Godot Engine", "MIT"),
        ("MoltenVK", "Apache-2.0"),
        ("FMOD Godot integration", "MIT"),
        ("FMOD Engine, Firelight Technologies", "FMOD license"),
        ("Spine runtime, Esoteric Software", "Spine Runtimes License"),
    ];
}
