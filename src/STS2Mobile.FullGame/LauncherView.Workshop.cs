using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using STS2Mobile.Launcher;
using STS2Mobile.Platform;

namespace STS2Mobile.FullGame;

/// <summary>One Steam Workshop item in a list: its title and one line about it.</summary>
public sealed record WorkshopRow(ulong Id, string Title, string Line, bool Problem, bool Installed = false);

public sealed partial class LauncherView
{
    private static string WorkshopHeading => LauncherText.Pick("Steam Workshop", "Steam 创意工坊");
    private VBoxContainer _workshopSection = null!;
    private PanelContainer _workshopSearchCard = null!;
    private LauncherControls.LauncherField _workshopField = null!;
    private LineEdit _workshopQuery = null!;
    private VBoxContainer _workshopResultsHost = null!;
    private Button _workshopSearch = null!;
    private Button _workshopSubscribed = null!;
    private Button _workshopDownload = null!;

    public event Action? WorkshopRequested;
    public event Action<string>? WorkshopSearchRequested;
    public event Action? WorkshopSubscribedRequested;
    public event Action<ulong>? WorkshopItemRequested;
    public event Action? WorkshopDownloadRequested;
    public event Action? WorkshopUpdatesRequested;

    private Control[] CreateWorkshopControls(VBoxContainer page, VBoxContainer actions)
    {
        _workshopSection = new VBoxContainer { Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _workshopSection.AddThemeConstantOverride("separation", 24);

        _workshopSearchCard = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Pass };
        _workshopSearchCard.AddThemeStyleboxOverride("panel", LauncherTheme.CardBox(padX: 28, padY: 24));
        var searchBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        searchBox.AddThemeConstantOverride("separation", 18);

        _workshopField = new LauncherControls.LauncherField(
            LauncherText.Pick("Search mods, link, or Workshop ID", "搜索模组名、链接或创意工坊 ID"),
            LineEdit.VirtualKeyboardTypeEnum.Default, secret: false, trimOnPaste: true);
        _workshopQuery = _workshopField.Input;
        _workshopQuery.TextSubmitted += _ => SubmitWorkshopQuery();
        searchBox.AddChild(_workshopField.Root);

        var buttonRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        buttonRow.AddThemeConstantOverride("separation", 16);
        _workshopSearch = MakePrimaryAction(LauncherText.Pick("Search", "搜索"), SubmitWorkshopQuery);
        _workshopSearch.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _workshopSearch.SizeFlagsStretchRatio = 0.85f;
        _workshopSearch.CustomMinimumSize = new Vector2(0, LauncherTheme.MinTouchTarget);
        _workshopSearch.AddThemeFontSizeOverride("font_size", LauncherTheme.SmallSize);
        _workshopSubscribed = MakeSecondaryAction(LauncherText.Pick("Subscribed on Steam", "已订阅模组"), () => WorkshopSubscribedRequested?.Invoke());
        _workshopSubscribed.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _workshopSubscribed.SizeFlagsStretchRatio = 1.15f;
        _workshopSubscribed.CustomMinimumSize = new Vector2(0, LauncherTheme.MinTouchTarget);
        _workshopSubscribed.AddThemeFontSizeOverride("font_size", LauncherTheme.SmallSize);
        buttonRow.AddChild(_workshopSearch);
        buttonRow.AddChild(_workshopSubscribed);
        searchBox.AddChild(buttonRow);
        _workshopSearchCard.AddChild(searchBox);
        _workshopSection.AddChild(_workshopSearchCard);

        _workshopResultsHost = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _workshopResultsHost.AddThemeConstantOverride("separation", 24);
        _workshopSection.AddChild(_workshopResultsHost);
        page.AddChild(_workshopSection);

        _workshopDownload = MakePrimaryAction("", () => WorkshopDownloadRequested?.Invoke());
        _workshopDownload.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        actions.AddChild(_workshopDownload);

        return [_workshopSection, _workshopDownload];
    }

    public void ShowWorkshop(string status, IReadOnlyList<WorkshopRow> rows)
    {
        _dynamicButtons.Clear();
        ClearChildren(_workshopResultsHost);

        _dynamicButtons.Add(_workshopSearch);
        _dynamicButtons.Add(_workshopSubscribed);

        if (rows.Count > 0)
        {
            var group = LauncherControls.Section(LauncherText.Pick($"Results ({rows.Count})", $"结果（{rows.Count}）"), out var listRows);
            for (int i = 0; i < rows.Count; i++)
            {
                if (i > 0) listRows.AddChild(LauncherControls.InsetDivider(32));
                var item = rows[i];
                ulong id = item.Id;
                bool installed = item.Installed || item.Line.StartsWith("On this ", StringComparison.OrdinalIgnoreCase) || item.Line.StartsWith("已安装在此 ", StringComparison.Ordinal);
                var row = LauncherControls.MakeGroupedRow(
                    item.Title,
                    item.Title,
                    item.Line,
                    installed ? LauncherText.Pick("Installed", "已安装") : null,
                    installed ? LauncherTheme.SuccessText : null,
                    icon: null, iconWell: null, iconGlyph: null,
                    disclosure: true,
                    destructive: item.Problem,
                    () => WorkshopItemRequested?.Invoke(id), out var rowBtn);
                listRows.AddChild(row);
                _dynamicButtons.Add(rowBtn);
            }
            _workshopResultsHost.AddChild(group);
        }

        if (!_refreshingTheme)
            GD.Print("Workshop list: ", string.Join("; ", rows.Select(row => row.Id + " = " + row.Title + (row.Problem ? " [" + row.Line + "]" : ""))));
        Show(null, status, form: false, navTitle: WorkshopHeading, visible: [_workshopSection, _back]);
        _lastDynamicRebuild = () => ShowWorkshop(status, rows);
    }

    public void ShowWorkshopItem(string title, string details, string? download)
    {
        _dynamicButtons.Clear();
        _workshopDownload.Text = download ?? "";
        string navTitle = LauncherText.Pick("Workshop mod", "创意工坊模组");
        if (download != null) Show(title, details, form: false, navTitle: navTitle, visible: [_workshopDownload, _back]);
        else Show(title, details, form: false, navTitle: navTitle, visible: [_back]);
    }

    partial void RefreshLocalizedSubControls()
    {
        _workshopField.ApplyLanguage(LauncherText.Pick("Search mods, link, or Workshop ID", "搜索模组名、链接或创意工坊 ID"));
        _workshopSearch.Text = LauncherText.Pick("Search", "搜索");
        _workshopSubscribed.Text = LauncherText.Pick("Subscribed on Steam", "已订阅模组");
        _modApply.Text = LauncherText.Pick("Apply changes", "应用更改");
        _modImport.Text = LauncherText.Pick("Import from Files", "从“文件”导入");
        _unlockAll.Text = ToolsScreen.UnlockLabelText;
        _cancelUnlockAll.Text = ToolsScreen.CancelQueuedLabelText;
        _backupRestore.Text = LauncherText.Pick(RestoreBackupLabel, "恢复此备份");
        _backupDelete.Text = LauncherText.Pick(DeleteBackupLabel, "删除备份");
        _versionUpdate.Text = VersionScreen.UpdateLabelText;
        _switchToStable.Text = VersionScreen.SwitchToStableLabelText;
        _switchToBeta.Text = VersionScreen.SwitchToBetaLabelText;
        _askSteamAgain.Text = VersionScreen.CheckAgainLabelText;
    }

    private void SubmitWorkshopQuery() => WorkshopSearchRequested?.Invoke(_workshopQuery.Text);
}
