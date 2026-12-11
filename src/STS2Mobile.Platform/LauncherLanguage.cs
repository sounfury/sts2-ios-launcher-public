namespace STS2Mobile.Platform;

/// <summary>The launcher language preference: follow iOS system language, or force English or Simplified Chinese.</summary>
public enum LauncherLanguageMode
{
    System = 0,
    English = 1,
    ChineseSimplified = 2,
}

/// <summary>Resolved display language for the launcher UI.</summary>
public enum LauncherLocale
{
    English = 0,
    ChineseSimplified = 1,
}

/// <summary>
/// Persisted launcher language preference in <c>Documents/launcher/language</c>, plus resolution
/// against the OS locale and the optional <c>STS2_LANGUAGE</c> simulator preview override.
/// </summary>
public static class LauncherLanguage
{
    public const string FileName = "language";
    public const string EnvOverride = "STS2_LANGUAGE";

    /// <summary>Missing, unreadable or unknown values default to <see cref="LauncherLanguageMode.System"/>.</summary>
    public static LauncherLanguageMode Read(string launcherFolder)
    {
        try
        {
            string text = File.ReadAllText(Path.Combine(launcherFolder, FileName)).Trim();
            return Parse(text) ?? LauncherLanguageMode.System;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return LauncherLanguageMode.System;
        }
    }

    /// <summary>Atomically writes the player's language choice into <paramref name="launcherFolder"/>.</summary>
    public static void Write(string launcherFolder, LauncherLanguageMode mode)
    {
        Directory.CreateDirectory(launcherFolder);
        string path = Path.Combine(launcherFolder, FileName);
        string temporary = path + ".partial";
        File.WriteAllText(temporary, Format(mode) + "\n");
        File.Move(temporary, path, overwrite: true);
    }

    public static LauncherLanguageMode? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return value.Trim().Replace('_', '-').ToLowerInvariant() switch
        {
            "system" => LauncherLanguageMode.System,
            "en" or "en-us" or "en-gb" or "english" => LauncherLanguageMode.English,
            "zh" or "zh-hans" or "zh-cn" or "zh-sg" or "zh-hans-cn" or "zh-hans-sg" or "chinese" => LauncherLanguageMode.ChineseSimplified,
            _ => null,
        };
    }

    public static string Format(LauncherLanguageMode mode) => mode switch
    {
        LauncherLanguageMode.English => "en",
        LauncherLanguageMode.ChineseSimplified => "zh-hans",
        _ => "system",
    };

    public static string Label(LauncherLanguageMode mode) => mode switch
    {
        LauncherLanguageMode.English => "English",
        LauncherLanguageMode.ChineseSimplified => "简体中文",
        _ => LauncherText.Pick("System", "跟随系统"),
    };

    /// <summary>Applies <paramref name="envOverride"/> (<c>STS2_LANGUAGE=system|en|zh-hans</c>) over the saved mode when valid.</summary>
    public static LauncherLanguageMode Effective(LauncherLanguageMode saved, string? envOverride) =>
        Parse(envOverride) ?? saved;

    /// <summary>Resolves which display locale the launcher should render for the given mode and OS locale string.</summary>
    public static LauncherLocale ResolveLocale(LauncherLanguageMode effectiveMode, string? systemLocale) => effectiveMode switch
    {
        LauncherLanguageMode.English => LauncherLocale.English,
        LauncherLanguageMode.ChineseSimplified => LauncherLocale.ChineseSimplified,
        _ => IsChineseLocale(systemLocale) ? LauncherLocale.ChineseSimplified : LauncherLocale.English,
    };

    public static bool IsChineseLocale(string? locale)
    {
        if (string.IsNullOrWhiteSpace(locale)) return false;
        string normalized = locale.Trim().Replace('_', '-').ToLowerInvariant();
        return normalized == "zh" || normalized.StartsWith("zh-", StringComparison.Ordinal);
    }
}

/// <summary>
/// In-memory cache of the saved launcher language preference, active override mode, and resolved locale.
/// </summary>
public sealed class LauncherLanguageState
{
    private bool _synced;

    public LauncherLanguageMode SavedMode { get; private set; } = LauncherLanguageMode.System;
    public LauncherLanguageMode ActiveMode { get; private set; } = LauncherLanguageMode.System;
    public LauncherLocale Locale { get; private set; } = LauncherLocale.English;

    public bool SyncFromDisk(string launcherFolder, string? envOverride, Func<string?> readSystemLocale) =>
        ApplySaved(LauncherLanguage.Read(launcherFolder), envOverride, readSystemLocale);

    public bool ApplySaved(LauncherLanguageMode saved, string? envOverride, Func<string?> readSystemLocale)
    {
        SavedMode = saved;
        LauncherLanguageMode effective = LauncherLanguage.Effective(saved, envOverride);
        ActiveMode = effective;
        LauncherLocale resolved = effective == LauncherLanguageMode.System
            ? LauncherLanguage.ResolveLocale(effective, readSystemLocale())
            : LauncherLanguage.ResolveLocale(effective, null);
        bool changed = !_synced || resolved != Locale;
        Locale = resolved;
        _synced = true;
        return changed;
    }

    public bool PollSystem(Func<string?> readSystemLocale)
    {
        if (!_synced || ActiveMode != LauncherLanguageMode.System) return false;
        LauncherLocale resolved = LauncherLanguage.ResolveLocale(ActiveMode, readSystemLocale());
        if (resolved == Locale) return false;
        Locale = resolved;
        return true;
    }
}

/// <summary>Active display locale for launcher copy. Defaults to English so off-device tests stay deterministic.</summary>
public static class LauncherText
{
    private static readonly AsyncLocal<LauncherLocale?> ScopedLocale = new();
    private static LauncherLocale _globalLocale = LauncherLocale.English;

    public static LauncherLocale Current
    {
        get => ScopedLocale.Value ?? _globalLocale;
        set => _globalLocale = value;
    }

    public static bool IsChinese => Current == LauncherLocale.ChineseSimplified;

    public static string Pick(string english, string chinese) => IsChinese ? chinese : english;

    /// <summary>Overrides the locale for the current async execution context only, safe for parallel unit tests.</summary>
    public static IDisposable Scope(LauncherLocale locale)
    {
        LauncherLocale? previous = ScopedLocale.Value;
        ScopedLocale.Value = locale;
        return new LocaleScope(previous);
    }

    private sealed class LocaleScope(LauncherLocale? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ScopedLocale.Value = previous;
        }
    }
}
