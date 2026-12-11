using System;
using System.Collections.Generic;
using Godot;
using STS2Mobile.Launcher;
using STS2Mobile.Platform;

namespace STS2Mobile.FullGame;

/// <summary>
/// The Settings screen: the launcher's appearance and the graphics and orientation choices it shares with the game.
/// </summary>
public sealed partial class LauncherView
{
    private VBoxContainer _settingsSection = null!;

    public event Action? SettingsRequested;
    public event Action<LauncherAppearanceMode>? AppearanceSelected;
    public event Action<LauncherLanguageMode>? LanguageSelected;
    public event Action<bool>? StartInPortraitSelected;
    public event Action<ScreenFit>? ScreenFitSelected;
    public event Action? HapticsToggled;
    public event Action<int>? BatteryPresetSelected;
    public event Action<int>? RenderResolutionSelected;
    public event Action? LowerIdleFrameRateToggled;
    public event Action? CoolDownWhenHotToggled;

    private Control[] CreateSettingsControls(VBoxContainer page)
    {
        _settingsSection = new VBoxContainer { Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _settingsSection.AddThemeConstantOverride("separation", 30);
        page.AddChild(_settingsSection);
        return [_settingsSection];
    }

    public void ShowSettings(LauncherAppearanceMode appearance, PhoneGraphicsSettings graphics, double appliedFactor, int? preserveScroll = null) =>
        ShowSettings(appearance, LauncherTheme.SavedLanguageMode, graphics, appliedFactor, preserveScroll);

    public void ShowSettings(LauncherAppearanceMode appearance, LauncherLanguageMode language, PhoneGraphicsSettings graphics, double appliedFactor, int? preserveScroll = null)
    {
        _dynamicButtons.Clear();
        ClearChildren(_settingsSection);

        var appearanceGroup = LauncherControls.Section(SettingsScreen.AppearanceSectionText, out var appearanceRows, SettingsScreen.AppearanceFooterText);
        appearanceRows.AddChild(MakePickerBlock(
            title: null,
            trailingNote: null,
            SettingsScreen.AppearanceOptionLabels,
            (int)appearance,
            index => AppearanceSelected?.Invoke(SettingsScreen.AppearanceForIndex(index))));
        _settingsSection.AddChild(appearanceGroup);

        var languageGroup = LauncherControls.Section(SettingsScreen.LanguageSectionText, out var languageRows, SettingsScreen.LanguageFooterText);
        languageRows.AddChild(MakePickerBlock(
            title: null,
            trailingNote: null,
            SettingsScreen.LanguageOptionLabels,
            (int)language,
            index => LanguageSelected?.Invoke(SettingsScreen.LanguageForIndex(index))));
        _settingsSection.AddChild(languageGroup);

        var displayGroup = LauncherControls.Section(SettingsScreen.DisplaySectionText, out var displayRows, SettingsScreen.DisplayFooterText);
        displayRows.AddChild(MakePickerBlock(
            title: SettingsScreen.LaunchOrientationTitle,
            trailingNote: null,
            SettingsScreen.OrientationOptionLabels,
            graphics.StartInPortrait ? 1 : 0,
            index => StartInPortraitSelected?.Invoke(index == 1)));
        displayRows.AddChild(LauncherControls.InsetDivider(32));
        displayRows.AddChild(MakePickerBlock(
            title: SettingsScreen.LandscapeScreenFitTitle,
            trailingNote: null,
            SettingsScreen.ScreenFitOptionLabels,
            graphics.ScreenFit == ScreenFit.FullScreen ? 1 : 0,
            index => ScreenFitSelected?.Invoke(SettingsScreen.ScreenFitForIndex(index)),
            help: SettingsScreen.ScreenFitHelp(graphics)));
        displayRows.AddChild(LauncherControls.InsetDivider(32));
        displayRows.AddChild(LauncherControls.MakeToggleRow(
            SettingsScreen.HapticsButton,
            SettingsScreen.HapticsTitle,
            SettingsScreen.HapticsSubtitleText,
            graphics.HapticsEnabled,
            icon: null, iconWell: null, iconGlyph: null,
            () => HapticsToggled?.Invoke(),
            out var hapticsBtn));
        _dynamicButtons.Add(hapticsBtn);
        _settingsSection.AddChild(displayGroup);

        var perfGroup = LauncherControls.Section(SettingsScreen.PerformanceSectionText, out var perfRows, SettingsScreen.PerformanceFooterText);
        perfRows.AddChild(MakePickerBlock(
            title: SettingsScreen.BatterySaverTitle,
            trailingNote: null,
            SettingsScreen.BatteryPresetOptions(graphics),
            SettingsScreen.BatteryPresetIndex(graphics),
            index => BatteryPresetSelected?.Invoke(index)));
        perfRows.AddChild(LauncherControls.InsetDivider(32));
        string? resPending = SettingsScreen.IsResolutionPending(graphics, appliedFactor) ? SettingsScreen.ResolutionPendingNoteText : null;
        perfRows.AddChild(MakePickerBlock(
            title: SettingsScreen.RenderResolutionTitle,
            trailingNote: resPending,
            SettingsScreen.ResolutionOptions,
            (int)graphics.Resolution,
            index => RenderResolutionSelected?.Invoke(index)));
        perfRows.AddChild(LauncherControls.InsetDivider(32));
        perfRows.AddChild(LauncherControls.MakeToggleRow(
            SettingsScreen.LowerIdleButton,
            SettingsScreen.LowerIdleTitle,
            SettingsScreen.LowerIdleSubtitleText,
            graphics.LowerIdleFrameRate,
            icon: null, iconWell: null, iconGlyph: null,
            () => LowerIdleFrameRateToggled?.Invoke(),
            out var idleBtn));
        _dynamicButtons.Add(idleBtn);
        perfRows.AddChild(LauncherControls.InsetDivider(32));
        perfRows.AddChild(LauncherControls.MakeToggleRow(
            SettingsScreen.CoolDownButton,
            SettingsScreen.CoolDownTitle,
            SettingsScreen.CoolDownSubtitle(LauncherTheme.DeviceNoun()),
            graphics.CoolDownWhenHot,
            icon: null, iconWell: null, iconGlyph: null,
            () => CoolDownWhenHotToggled?.Invoke(),
            out var hotBtn));
        _dynamicButtons.Add(hotBtn);
        _settingsSection.AddChild(perfGroup);

        Show(null, "", form: false, navTitle: SettingsScreen.HeadingText, visible: [_settingsSection, _back],
            logOverride: SettingsScreen.Summary(appearance, graphics), preserveScroll: preserveScroll);
        _lastDynamicRebuild = () => ShowSettings(appearance, LauncherTheme.SavedLanguageMode, graphics, appliedFactor);
    }

    private MarginContainer MakePickerBlock(
        string? title,
        string? trailingNote,
        IReadOnlyList<string> options,
        int selectedIndex,
        Action<int> onSelect,
        string? help = null)
    {
        var pad = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        pad.AddThemeConstantOverride("margin_left", 28);
        pad.AddThemeConstantOverride("margin_right", 28);
        pad.AddThemeConstantOverride("margin_top", 22);
        pad.AddThemeConstantOverride("margin_bottom", 22);

        var stack = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        stack.AddThemeConstantOverride("separation", 16);

        if (!string.IsNullOrEmpty(title))
        {
            var header = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
            header.AddThemeConstantOverride("separation", 16);
            var titleLbl = LauncherTheme.Text(title, LauncherTheme.BodyStrong, LauncherTheme.RowTitleSize, LauncherTheme.Ink);
            titleLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            header.AddChild(titleLbl);
            if (!string.IsNullOrEmpty(trailingNote))
            {
                var noteLbl = LauncherTheme.Text(trailingNote, LauncherTheme.BodyStrong, LauncherTheme.CaptionSize, LauncherTheme.Accent);
                noteLbl.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                header.AddChild(noteLbl);
            }
            stack.AddChild(header);
        }

        stack.AddChild(LauncherControls.MakeSegmented(options, selectedIndex, onSelect, out Button[] buttons));
        _dynamicButtons.AddRange(buttons);

        if (!string.IsNullOrEmpty(help))
        {
            var helpLbl = LauncherTheme.Text(help, LauncherTheme.Body, LauncherTheme.CaptionSize, LauncherTheme.InkSecondary);
            helpLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            helpLbl.AddThemeConstantOverride("line_spacing", 4);
            stack.AddChild(helpLbl);
        }

        pad.AddChild(stack);
        return pad;
    }
}
