using STS2Mobile.Platform;

namespace STS2Mobile.Platform.Tests;

public sealed class LauncherLanguageTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "launcher-language-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void MissingOrInvalidFileDefaultsToSystem()
    {
        Assert.Equal(LauncherLanguageMode.System, LauncherLanguage.Read(_folder));
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, LauncherLanguage.FileName), "klingon");
        Assert.Equal(LauncherLanguageMode.System, LauncherLanguage.Read(_folder));
    }

    [Theory]
    [InlineData(LauncherLanguageMode.System)]
    [InlineData(LauncherLanguageMode.English)]
    [InlineData(LauncherLanguageMode.ChineseSimplified)]
    public void ChoiceRoundTripsAtomically(LauncherLanguageMode mode)
    {
        LauncherLanguage.Write(_folder, mode);
        Assert.Equal(mode, LauncherLanguage.Read(_folder));
        Assert.False(File.Exists(Path.Combine(_folder, LauncherLanguage.FileName + ".partial")));
    }

    [Fact]
    public void EnvironmentOverrideTakesPrecedenceWhenValid()
    {
        Assert.Equal(LauncherLanguageMode.ChineseSimplified, LauncherLanguage.Effective(LauncherLanguageMode.English, "zh-hans"));
        Assert.Equal(LauncherLanguageMode.ChineseSimplified, LauncherLanguage.Effective(LauncherLanguageMode.English, " ZH_CN "));
        Assert.Equal(LauncherLanguageMode.English, LauncherLanguage.Effective(LauncherLanguageMode.ChineseSimplified, "en"));
        Assert.Equal(LauncherLanguageMode.System, LauncherLanguage.Effective(LauncherLanguageMode.ChineseSimplified, "system"));
        Assert.Equal(LauncherLanguageMode.ChineseSimplified, LauncherLanguage.Effective(LauncherLanguageMode.ChineseSimplified, null));
        Assert.Equal(LauncherLanguageMode.English, LauncherLanguage.Effective(LauncherLanguageMode.English, "invalid"));
    }

    [Theory]
    [InlineData(LauncherLanguageMode.System, "zh_CN", LauncherLocale.ChineseSimplified)]
    [InlineData(LauncherLanguageMode.System, "zh-Hans-CN", LauncherLocale.ChineseSimplified)]
    [InlineData(LauncherLanguageMode.System, "zh_Hant_TW", LauncherLocale.ChineseSimplified)]
    [InlineData(LauncherLanguageMode.System, "zh", LauncherLocale.ChineseSimplified)]
    [InlineData(LauncherLanguageMode.System, "en_US", LauncherLocale.English)]
    [InlineData(LauncherLanguageMode.System, "ja_JP", LauncherLocale.English)]
    [InlineData(LauncherLanguageMode.System, null, LauncherLocale.English)]
    [InlineData(LauncherLanguageMode.English, "zh_CN", LauncherLocale.English)]
    [InlineData(LauncherLanguageMode.ChineseSimplified, "en_US", LauncherLocale.ChineseSimplified)]
    public void EffectiveModeResolvesDisplayLocale(LauncherLanguageMode mode, string? systemLocale, LauncherLocale expected) =>
        Assert.Equal(expected, LauncherLanguage.ResolveLocale(mode, systemLocale));

    [Fact]
    public void LanguageStateCachesSavedModeAndPollsSystemOnlyWhenFollowingSystem()
    {
        LauncherLanguage.Write(_folder, LauncherLanguageMode.ChineseSimplified);
        var state = new LauncherLanguageState();
        string systemLocale = "en_US";
        int systemQueries = 0;

        string readSystem()
        {
            systemQueries++;
            return systemLocale;
        }

        Assert.True(state.SyncFromDisk(_folder, envOverride: null, readSystem));
        Assert.Equal(LauncherLanguageMode.ChineseSimplified, state.SavedMode);
        Assert.Equal(LauncherLanguageMode.ChineseSimplified, state.ActiveMode);
        Assert.Equal(LauncherLocale.ChineseSimplified, state.Locale);
        Assert.Equal(0, systemQueries);

        // Polling skips OS queries when mode is forced.
        Assert.False(state.PollSystem(readSystem));
        Assert.Equal(0, systemQueries);

        // Switching to System queries OS once and follows live changes.
        Assert.True(state.ApplySaved(LauncherLanguageMode.System, envOverride: null, readSystem));
        Assert.Equal(LauncherLocale.English, state.Locale);
        Assert.Equal(1, systemQueries);

        Assert.False(state.PollSystem(readSystem));
        Assert.Equal(2, systemQueries);

        systemLocale = "zh_Hans_CN";
        Assert.True(state.PollSystem(readSystem));
        Assert.Equal(LauncherLocale.ChineseSimplified, state.Locale);
        Assert.Equal(3, systemQueries);

        // Switching to English stops OS queries again.
        Assert.True(state.ApplySaved(LauncherLanguageMode.English, envOverride: null, readSystem));
        Assert.Equal(LauncherLocale.English, state.Locale);
        Assert.False(state.PollSystem(readSystem));
        Assert.Equal(3, systemQueries);
    }

    [Fact]
    public void ScopeIsolatesLocaleAndRestoresPreviousValue()
    {
        Assert.Equal(LauncherLocale.English, LauncherText.Current);
        Assert.Equal("Play", LauncherText.Pick("Play", "开始游戏"));

        using (LauncherText.Scope(LauncherLocale.ChineseSimplified))
        {
            Assert.True(LauncherText.IsChinese);
            Assert.Equal("开始游戏", LauncherText.Pick("Play", "开始游戏"));
            Assert.Equal("手动备份", SaveBackupStore.DescribeKind(SaveBackupKind.Manual));
        }

        Assert.False(LauncherText.IsChinese);
        Assert.Equal("Play", LauncherText.Pick("Play", "开始游戏"));
        Assert.Equal("Manual backup", SaveBackupStore.DescribeKind(SaveBackupKind.Manual));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }
}
