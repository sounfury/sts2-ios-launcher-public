using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using STS2Mobile.Launcher;
using STS2Mobile.Platform;

namespace STS2Mobile.FullGame;

/// <summary>
/// Mods screen: the mods switch, the pending-changes notice, a card per mod with its switch, type and dependency fix,
/// and the import and Workshop actions in the dock.
/// </summary>
public sealed partial class LauncherView
{
    private VBoxContainer _modsSection = null!;
    private Button _modImport = null!;
    private Button _modApply = null!;

    public event Action? ModsRequested;
    public event Action? ModImportRequested;
    public event Action? ModChangesApplyRequested;
    public event Action<string>? ModDeleteRequested;
    public event Action<string>? ModSwitchRequested;
    public event Action<string>? ModDependenciesRequested;
    public event Action? GameLogShareRequested;

    private Control[] CreateModControls(VBoxContainer page, VBoxContainer actions)
    {
        _modsSection = new VBoxContainer { Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _modsSection.AddThemeConstantOverride("separation", 28);
        page.AddChild(_modsSection);

        _modApply = MakePrimaryAction(LauncherText.Pick("Apply changes", "应用更改"), () => ModChangesApplyRequested?.Invoke());
        _modImport = MakePrimaryAction(LauncherText.Pick("Import from Files", "从“文件”导入"), () => ModImportRequested?.Invoke());
        actions.AddChild(_modApply);
        actions.AddChild(_modImport);
        return [_modsSection, _modApply, _modImport];
    }

    /// <param name="reopenToApply">Play cannot prepare the pending changes, so Apply changes closes the app for them.</param>
    /// <param name="lastStartStopped">Why the last start with mods did not reach the main menu, when it did not.</param>
    /// <param name="lastStartRefused">Connections the app refused at the last start that no mod is named for.</param>
    /// <param name="canShareLog">The game's log from the launch before can be shared.</param>
    /// <param name="signInNote">What a code mod can do with the Steam sign-in on this device, when that needs saying.</param>
    /// <param name="preserveScroll">Scroll offset to keep across in-place toggle or dependency rebuilds.</param>
    public void ShowMods(IReadOnlyList<ModLibraryItem> mods, bool enabled, bool pending, bool reopenToApply = false, string? refusal = null, bool canGoBack = true, bool fromWorkshop = false,
        string? lastStartStopped = null, string? lastStartRefused = null, bool canShareLog = false, string? signInNote = null, int? preserveScroll = null)
    {
        _dynamicButtons.Clear();
        ClearChildren(_modsSection);

        var modLoaderGroup = LauncherControls.Section(LauncherText.Pick("Mod loader", "模组加载器"), out var modLoaderRows,
            enabled
                ? LauncherText.Pick("Mods are enabled. With mods on, the game plays from a separate modded saves folder.", "模组已开启。开启模组时，游戏将使用独立的模组存档目录。")
                : LauncherText.Pick("Mods are disabled. Your imported mods stay saved here for later.", "模组已关闭。你导入的模组仍会保留在此，随时可重新启用。"));
        var modLoaderToggle = LauncherControls.MakeToggleRow(
            enabled ? "Turn mods off" : "Turn mods on",
            LauncherText.Pick("Enable mods", "启用模组"),
            enabled ? LauncherText.Pick("Active on launch", "启动时加载模组") : LauncherText.Pick("Start unmodded", "以纯净原版启动"),
            enabled,
            LauncherIconKind.Mods,
            enabled ? LauncherTheme.Success : LauncherTheme.NeutralWell,
            LauncherTheme.OnAccent,
            () => ModsToggleRequested?.Invoke(), out var masterBtn);
        modLoaderRows.AddChild(modLoaderToggle);
        _dynamicButtons.Add(masterBtn);
        _modsSection.AddChild(modLoaderGroup);

        if (refusal != null)
        {
            _modsSection.AddChild(LauncherControls.MakeCalloutCard(
                LauncherText.Pick("Mods could not be prepared", "模组准备失败"),
                refusal + LauncherText.Pick("\nTurn off or delete the affected mod, or disable mods above to play.", "\n请关闭或删除受影响的模组，或在上方关闭模组开关后再游玩。"),
                LauncherIconKind.Error, LauncherTheme.DestructiveFill, LauncherTheme.DestructiveText));
        }
        else if (pending)
        {
            _modsSection.AddChild(LauncherControls.MakeCalloutCard(
                LauncherText.Pick("Changes pending", "有待生效的更改"),
                reopenToApply
                    ? LauncherText.Pick(
                        "Changes are saved. Apply changes below asks you to close the app; they take effect when you open it again.",
                        "更改已保存。点击下方“应用更改”会提示关闭应用，重新打开后生效。")
                    : LauncherText.Pick(
                        "Changes are saved. They take effect when you press Play.",
                        "更改已保存，将在你点击“开始游戏”时生效。"),
                LauncherIconKind.Refresh, LauncherTheme.AccentFill, LauncherTheme.Accent));
        }

        if (lastStartStopped != null)
        {
            _modsSection.AddChild(LauncherControls.MakeCalloutCard(
                LauncherText.Pick("Last start stopped early", "上次启动提前中止"), lastStartStopped,
                LauncherIconKind.Error, LauncherTheme.DestructiveFill, LauncherTheme.DestructiveText));
        }

        if (lastStartRefused != null)
        {
            _modsSection.AddChild(LauncherControls.MakeCalloutCard(
                LauncherText.Pick("Blocked network connections", "已拦截的网络连接"), lastStartRefused,
                LauncherIconKind.Warning, LauncherTheme.AccentFill, LauncherTheme.Accent));
        }

        if (signInNote != null)
        {
            _modsSection.AddChild(LauncherControls.MakeCalloutCard(
                LauncherText.Pick("Steam sign-in unlocked", "Steam 登录未锁定"), signInNote,
                LauncherIconKind.Warning, LauncherTheme.DestructiveFill, LauncherTheme.DestructiveText));
        }

        // Keep Get mods above the installed list so Browse Steam Workshop and Check Workshop updates stay reachable without scrolling past every mod.
        var sourcesGroup = LauncherControls.Section(LauncherText.Pick("Get mods", "获取模组"), out var sourceRows);
        var workshopRow = LauncherControls.MakeGroupedRow(
            "Browse Steam Workshop",
            LauncherText.Pick("Browse Steam Workshop", "浏览 Steam 创意工坊"),
            LauncherText.Pick("Search, subscriptions, and direct installs", "搜索、查看已订阅模组并直接安装"),
            null, null,
            LauncherIconKind.Workshop, LauncherTheme.Accent, LauncherTheme.OnAccent,
            disclosure: true, destructive: false,
            () => WorkshopRequested?.Invoke(), out var workshopBtn);
        sourceRows.AddChild(workshopRow);
        _dynamicButtons.Add(workshopBtn);

        if (fromWorkshop)
        {
            sourceRows.AddChild(LauncherControls.InsetDivider(134));
            var updatesRow = LauncherControls.MakeGroupedRow(
                "Check Workshop updates",
                LauncherText.Pick("Check Workshop updates", "检查创意工坊更新"),
                LauncherText.Pick("Check installed Workshop mods for updates", "检查已安装的创意工坊模组是否有新版本"),
                null, null,
                LauncherIconKind.Refresh, LauncherTheme.NeutralWell, LauncherTheme.OnAccent,
                disclosure: true, destructive: false,
                () => WorkshopUpdatesRequested?.Invoke(), out var updatesBtn);
            sourceRows.AddChild(updatesRow);
            _dynamicButtons.Add(updatesBtn);
        }
        _modsSection.AddChild(sourcesGroup);

        if (mods.Count == 0)
        {
            var emptyCard = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Pass };
            emptyCard.AddThemeStyleboxOverride("panel", LauncherTheme.CardBox(padX: 34, padY: 32));
            var col = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            col.AddThemeConstantOverride("separation", 10);
            col.AddChild(LauncherTheme.Text(LauncherText.Pick("No mods installed", "尚未安装模组"), LauncherTheme.BodyStrong, LauncherTheme.RowTitleSize, LauncherTheme.Ink));
            var hint = LauncherTheme.Text(
                LauncherText.Pick("Import a mod .zip from Files below, or browse the Steam Workshop above.", "可点击下方从“文件”导入模组 .zip，或在上方浏览 Steam 创意工坊。"),
                LauncherTheme.Body, LauncherTheme.SmallSize, LauncherTheme.InkSecondary);
            hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(hint);
            emptyCard.AddChild(col);
            _modsSection.AddChild(emptyCard);
        }
        else
        {
            var listGroup = LauncherControls.Section(LauncherText.Pick($"Installed mods ({mods.Count})", $"已安装模组（{mods.Count}）"), out var listRows);
            for (int i = 0; i < mods.Count; i++)
            {
                if (i > 0) listRows.AddChild(LauncherControls.InsetDivider(32));
                listRows.AddChild(ModCardRow(mods[i]));
            }
            _modsSection.AddChild(listGroup);
        }

        if (canShareLog)
        {
            var problemsGroup = LauncherControls.Section(LauncherText.Pick("Mod problems", "模组排查"), out var problemRows);
            var logRow = LauncherControls.MakeGroupedRow(
                ToolsScreen.ShareGameLogLabel,
                ToolsScreen.ShareGameLogLabelText,
                LauncherText.Pick(
                    "The log from the last game launch (plus watch.log if present), which a mod's author asks for first. It shows your Steam account number.",
                    "上次启动的游戏日志（如有 watch.log 会一并包含），供排查模组问题使用。内含你的 Steam 账号 ID。"),
                null, null,
                LauncherIconKind.Tools, LauncherTheme.NeutralWell, LauncherTheme.OnAccent,
                disclosure: false, destructive: false,
                () => GameLogShareRequested?.Invoke(), out var logBtn);
            problemRows.AddChild(logRow);
            _dynamicButtons.Add(logBtn);
            _modsSection.AddChild(problemsGroup);
        }

        _modApply.Text = LauncherText.Pick("Apply changes", "应用更改");
        _modImport.Text = LauncherText.Pick("Import from Files", "从“文件”导入");
        _modImport.ThemeTypeVariation = pending && reopenToApply ? "Button" : LauncherTheme.PrimaryButton;
        var visible = new List<Control> { _modsSection, _modImport };
        if (pending && reopenToApply) visible.Insert(1, _modApply);
        if (canGoBack) visible.Add(_back);

        string status = refusal != null ? "Mods could not be prepared."
            : pending ? (reopenToApply ? "Mod changes pending reopen." : "Mod changes apply at Play.")
            : mods.Count == 0 ? "No mods imported."
            : enabled ? "Mods are on." : "Mods are off.";
        if (!_refreshingTheme)
        {
            GD.Print("Mods list: ", string.Join("; ", mods.Select(mod => mod.Id + " = " + mod.Status + string.Concat(mod.Issues.Select(issue => " [" + issue.Text + "]"))
                + (mod.OffInGame ? " [" + OffInGameText + "]" : "") + (mod.LastStart is { } last ? " {" + last.Text + "}" : ""))));
            if (lastStartStopped != null) GD.Print("Mods last start: ", lastStartStopped);
            if (lastStartRefused != null) GD.Print("Mods last start: ", lastStartRefused);
            if (signInNote != null) GD.Print("Mods sign-in: ", signInNote);
        }
        Show(null, "", form: false, navTitle: LauncherText.Pick("Mods", "模组"), visible: visible.ToArray(), logOverride: status, preserveScroll: preserveScroll);
        _lastDynamicRebuild = () => ShowMods(mods, enabled, pending, reopenToApply, refusal, canGoBack, fromWorkshop, lastStartStopped, lastStartRefused, canShareLog, signInNote);
    }

    private const string OffInGameText = "Off in the game's Settings > Mods, so the game skips it. Turn it on there to load it.";
    private static string OffInGameDisplay => LauncherText.Pick(OffInGameText, "已在游戏内“设置 > 模组”中被禁用，游戏会跳过它；请在游戏内重新启用。");

    private Control ModCardRow(ModLibraryItem mod)
    {
        var wrap = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        wrap.AddThemeConstantOverride("margin_left", 32);
        wrap.AddThemeConstantOverride("margin_right", 32);
        wrap.AddThemeConstantOverride("margin_top", 24);
        wrap.AddThemeConstantOverride("margin_bottom", 24);

        var col = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 16);

        string id = mod.Id;
        var topRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        topRow.AddThemeConstantOverride("separation", 18);

        var titleCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        titleCol.AddThemeConstantOverride("separation", 6);

        var nameRow = new HFlowContainer();
        nameRow.AddThemeConstantOverride("h_separation", 12);
        nameRow.AddThemeConstantOverride("v_separation", 8);
        var name = LauncherTheme.Text(mod.Name, LauncherTheme.BodyStrong, LauncherTheme.RowTitleSize, LauncherTheme.Ink);
        nameRow.AddChild(name);
        nameRow.AddChild(LauncherControls.Pill(
            mod.HasCode ? LauncherText.Pick("Code", "代码") : LauncherText.Pick("Pack", "资源"),
            mod.HasCode ? LauncherTheme.AccentFill : LauncherTheme.SurfaceElevated,
            mod.HasCode ? LauncherTheme.Accent : LauncherTheme.InkSecondary));
        titleCol.AddChild(nameRow);

        var st = LauncherTheme.Text(mod.Status, LauncherTheme.Body, LauncherTheme.CaptionSize, mod.Refused ? LauncherTheme.DestructiveText : LauncherTheme.InkSecondary);
        st.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        titleCol.AddChild(st);
        topRow.AddChild(titleCol);

        if (!mod.Refused)
        {
            var toggleBtn = new Button
            {
                Text = (mod.On ? "Turn off " : "Turn on ") + id,
                ThemeTypeVariation = LauncherTheme.RowButton,
                CustomMinimumSize = new Vector2(144, LauncherTheme.MinTouchTarget),
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                MouseFilter = Control.MouseFilterEnum.Pass,
                FocusMode = Control.FocusModeEnum.None,
            };
            toggleBtn.Pressed += () =>
            {
                DeviceHaptics.Selection();
                ModSwitchRequested?.Invoke(id);
            };
            var sw = LauncherControls.MakeSwitchVisual(mod.On);
            sw.AnchorLeft = 0.5f; sw.AnchorRight = 0.5f; sw.AnchorTop = 0.5f; sw.AnchorBottom = 0.5f;
            sw.OffsetLeft = -64; sw.OffsetRight = 64; sw.OffsetTop = -38; sw.OffsetBottom = 38;
            toggleBtn.AddChild(sw);
            topRow.AddChild(toggleBtn);
            _dynamicButtons.Add(toggleBtn);
        }
        col.AddChild(topRow);

        if (mod.OffInGame)
        {
            var offLbl = LauncherTheme.Text(OffInGameDisplay, LauncherTheme.Body, LauncherTheme.CaptionSize, LauncherTheme.DestructiveText);
            offLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(offLbl);
        }

        if (mod.LastStart is { } lastStart)
        {
            var lastLbl = LauncherTheme.Text(lastStart.Text, LauncherTheme.Body, LauncherTheme.CaptionSize, lastStart.Problem ? LauncherTheme.DestructiveText : LauncherTheme.InkSecondary);
            lastLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(lastLbl);
        }

        foreach (var issue in mod.Issues)
        {
            var issueLbl = LauncherTheme.Text(issue.Text, LauncherTheme.Body, LauncherTheme.CaptionSize, LauncherTheme.DestructiveText);
            issueLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(issueLbl);
        }

        // The button shows the mod's display name, while its Text stays the id that STS2_AUTO_TAP presses.
        bool hasDependencyFix = mod.Issues.Any(issue => issue.Kind == ModIssueKind.DisabledDependency);
        if (hasDependencyFix)
        {
            var fixControl = LauncherControls.MakeActionPillButton(
                "Turn on what " + id + " needs",
                LauncherText.Pick("Turn on what " + mod.Name + " needs", $"启用 {mod.Name} 所需的依赖模组"),
                LauncherTheme.AccentFill,
                LauncherTheme.Accent,
                LauncherIconKind.Check,
                expandFill: true,
                warningHaptic: false,
                () => ModDependenciesRequested?.Invoke(id),
                out var fixBtn);
            col.AddChild(fixControl);
            _dynamicButtons.Add(fixBtn);
            col.AddChild(LauncherControls.InsetDivider(0));
        }

        var deleteRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.End };
        var delControl = LauncherControls.MakeActionPillButton(
            "Delete " + id,
            LauncherText.Pick("Delete " + mod.Name, "删除 " + mod.Name),
            LauncherTheme.DestructiveFill,
            LauncherTheme.DestructiveText,
            LauncherIconKind.Trash,
            expandFill: false,
            warningHaptic: true,
            () => ModDeleteRequested?.Invoke(id),
            out var delBtn);
        deleteRow.AddChild(delControl);
        _dynamicButtons.Add(delBtn);
        col.AddChild(deleteRow);

        wrap.AddChild(col);
        return wrap;
    }
}
