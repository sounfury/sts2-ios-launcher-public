using STS2Mobile.Platform;

namespace STS2Mobile.Launcher;

/// <summary>
/// Presentation logic, labels and state transitions for the launcher's Settings screen,
/// which shares <c>phone-graphics.json</c> with in-game Settings &gt; Graphics and <c>appearance</c>
/// with <see cref="LauncherAppearance"/>.
/// </summary>
public static class SettingsScreen
{
    public const string Heading = "Settings";
    public const string AppearanceSection = "Appearance";
    public const string LanguageSection = "Language";
    public const string DisplaySection = "Display & orientation";
    public const string PerformanceSection = "Performance & battery";

    public const string AppearanceFooter = "Follows iOS Appearance when set to System. Changes apply right away.";
    public const string LanguageFooter = "Follows iOS system language when set to System. Changes apply to the launcher right away.";

    public static readonly string[] AppearanceOptions = ["System", "Light", "Dark"];
    public static readonly string[] LanguageOptions = ["System", "English", "简体中文"];
    public static readonly string[] OrientationOptions = ["Start in Landscape", "Start in Portrait"];
    public static readonly string[] ScreenFitOptions = ["Safe area", "Full screen"];
    public static readonly string[] PresetOptions = ["Off", "Balanced", "Maximum"];
    public static readonly string[] PresetOptionsWithCustom = ["Off", "Balanced", "Maximum", "Custom"];
    public static readonly string[] ResolutionOptions = ["100%", "83%", "67%"];

    public const string HapticsButton = "In-game haptics";
    public const string HapticsSubtitle = "Taptic feedback for cards, choices, purchases, and the map";
    public const string LowerIdleButton = "Lower FPS when idle";
    public const string CoolDownButton = "Cool down when hot";
    public const string LowerIdleSubtitle = "Drops to 30 fps while you are not touching the screen";
    public const string ResolutionPendingNote = "Reopen to apply";
    public const string PerformanceFooter =
        "Battery saver presets update the choices below together. Render resolution is read when the app opens, so a change takes effect after reopening the app.";

    public static string HeadingText => LauncherText.Pick(Heading, "设置");
    public static string AppearanceSectionText => LauncherText.Pick(AppearanceSection, "外观");
    public static string LanguageSectionText => LauncherText.Pick(LanguageSection, "语言");
    public static string DisplaySectionText => LauncherText.Pick(DisplaySection, "显示与方向");
    public static string PerformanceSectionText => LauncherText.Pick(PerformanceSection, "性能与省电");

    public static string AppearanceFooterText => LauncherText.Pick(AppearanceFooter, "设为“跟随系统”时同步 iOS 系统外观，更改后立即生效。");
    public static string LanguageFooterText => LauncherText.Pick(LanguageFooter, "设为“跟随系统”时同步 iOS 系统语言，更改后启动器界面立即生效（不影响游戏内语言）。");

    public static string[] AppearanceOptionLabels => LauncherText.IsChinese ? ["跟随系统", "浅色", "深色"] : AppearanceOptions;
    public static string[] LanguageOptionLabels => LauncherText.IsChinese ? ["跟随系统", "English", "简体中文"] : LanguageOptions;
    public static string[] OrientationOptionLabels => LauncherText.IsChinese ? ["横屏启动", "竖屏启动"] : OrientationOptions;
    public static string[] ScreenFitOptionLabels => LauncherText.IsChinese ? ["安全区域", "全屏铺满"] : ScreenFitOptions;
    public static string[] PresetOptionLabels => LauncherText.IsChinese ? ["关闭", "均衡", "极致省电"] : PresetOptions;
    public static string[] PresetOptionLabelsWithCustom => LauncherText.IsChinese ? ["关闭", "均衡", "极致省电", "自定义"] : PresetOptionsWithCustom;

    public static string LaunchOrientationTitle => LauncherText.Pick("Launch orientation", "启动方向");
    public static string LandscapeScreenFitTitle => LauncherText.Pick("Landscape screen fit", "横屏画面适配");
    public static string HapticsTitle => LauncherText.Pick(HapticsButton, "游戏内触感反馈");
    public static string HapticsSubtitleText => LauncherText.Pick(HapticsSubtitle, "出牌、选择、购买和查看地图时的轻触震动反馈");
    public static string BatterySaverTitle => LauncherText.Pick("Battery saver", "省电模式");
    public static string RenderResolutionTitle => LauncherText.Pick("Render resolution", "渲染分辨率");
    public static string LowerIdleTitle => LauncherText.Pick(LowerIdleButton, "空闲时降帧");
    public static string CoolDownTitle => LauncherText.Pick(CoolDownButton, "发热时降频降温");
    public static string LowerIdleSubtitleText => LauncherText.Pick(LowerIdleSubtitle, "未触摸屏幕时帧率降至 30 fps");
    public static string ResolutionPendingNoteText => LauncherText.Pick(ResolutionPendingNote, "重启后生效");
    public static string PerformanceFooterText => LauncherText.Pick(
        PerformanceFooter,
        "省电预设会联动修改下方选项。渲染分辨率仅在应用启动时读取，修改后需重新打开应用生效。");

    public static string CoolDownSubtitle(string device = "iPhone") => LauncherText.Pick(
        $"Lowers frame rate when this {device} gets warm",
        $"当此 {device} 机身发热时自动降低帧率");

    public const string DisplayFooter =
        "You can also switch Portrait Mode, Screen Fit, and Haptics live in-game under Settings > Graphics.";

    public static string DisplayFooterText => LauncherText.Pick(
        DisplayFooter,
        "你也可以在游戏内的“设置 > 图像”中随时切换竖屏模式、画面适配和触感反馈。");

    public static string ScreenFitHelp(PhoneGraphicsSettings settings) =>
        settings.StartInPortrait
            ? LauncherText.Pick(
                "Applies when playing in landscape. Safe area adds black side bars beside the notch or Dynamic Island; Full screen stretches edge-to-edge.",
                "横屏游玩时生效。安全区域会在刘海或灵动岛两侧留黑边；全屏铺满会将画面延展至整块屏幕。")
            : settings.ScreenFit == ScreenFit.FullScreen
                ? LauncherText.Pick(
                    "Full screen stretches landscape edge-to-edge across the entire display; HUD edges may sit near the notch or rounded corners.",
                    "全屏铺满会将横屏画面延展至整块屏幕，边缘界面可能贴近刘海、灵动岛或圆角。")
                : LauncherText.Pick(
                    "Safe area adds black side bars beside the notch or Dynamic Island so nothing at the edges is clipped.",
                    "安全区域会在刘海或灵动岛两侧留黑边，避免边缘内容被遮挡。");

    public static string[] BatteryPresetOptions(PhoneGraphicsSettings settings) =>
        settings.Preset == BatteryPreset.Custom ? PresetOptionLabelsWithCustom : PresetOptionLabels;

    public static int BatteryPresetIndex(PhoneGraphicsSettings settings) => (int)settings.Preset;

    public static bool IsResolutionPending(PhoneGraphicsSettings settings, double appliedFactor) =>
        Math.Abs(settings.ResolutionFactor - appliedFactor) >= 0.001;

    /// <summary>Updates launch orientation in <see cref="PhoneGraphicsSettings"/> without altering other choices.</summary>
    public static PhoneGraphicsSettings WithStartInPortrait(PhoneGraphicsSettings settings, bool startInPortrait) =>
        startInPortrait
            ? settings.WithPortraitMode(true).WithPortraitDefault(true)
            : settings.WithPortraitMode(false);

    /// <summary>Applies a segment index from <see cref="AppearanceOptions"/>.</summary>
    public static LauncherAppearanceMode AppearanceForIndex(int index) => index switch
    {
        1 => LauncherAppearanceMode.Light,
        2 => LauncherAppearanceMode.Dark,
        _ => LauncherAppearanceMode.System,
    };

    /// <summary>Applies a segment index from <see cref="LanguageOptions"/>.</summary>
    public static LauncherLanguageMode LanguageForIndex(int index) => index switch
    {
        1 => LauncherLanguageMode.English,
        2 => LauncherLanguageMode.ChineseSimplified,
        _ => LauncherLanguageMode.System,
    };

    /// <summary>Applies a segment index from <see cref="ScreenFitOptions"/>.</summary>
    public static ScreenFit ScreenFitForIndex(int index) =>
        index == 1 ? ScreenFit.FullScreen : ScreenFit.SafeArea;

    /// <summary>Applies a segment index from <see cref="PresetOptions"/> (Custom leaves settings unchanged).</summary>
    public static PhoneGraphicsSettings WithBatteryPresetIndex(PhoneGraphicsSettings settings, int index) => index switch
    {
        0 => settings.WithPreset(BatteryPreset.Off),
        1 => settings.WithPreset(BatteryPreset.Balanced),
        2 => settings.WithPreset(BatteryPreset.Maximum),
        _ => settings,
    };

    /// <summary>Applies a segment index from <see cref="ResolutionOptions"/>.</summary>
    public static PhoneGraphicsSettings WithResolutionIndex(PhoneGraphicsSettings settings, int index) => index switch
    {
        0 => settings with { Resolution = RenderResolution.Full },
        1 => settings with { Resolution = RenderResolution.Reduced },
        2 => settings with { Resolution = RenderResolution.Low },
        _ => settings,
    };

    public static string Summary(LauncherAppearanceMode appearance, PhoneGraphicsSettings settings) =>
        $"Appearance {LauncherAppearance.Label(appearance)}, {(settings.StartInPortrait ? "Start in Portrait" : "Start in Landscape")}, "
        + $"Screen fit {(settings.ScreenFit == ScreenFit.FullScreen ? "Full screen" : "Safe area")}, "
        + $"Haptics {(settings.HapticsEnabled ? "On" : "Off")}, "
        + $"Battery saver {settings.Preset}.";
}
