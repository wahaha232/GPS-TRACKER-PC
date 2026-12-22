using GpsTrackerPc.Core.Util;

namespace GpsTrackerPc.Core.Appearance;

public enum AppThemePreference
{
    System,
    Light,
    Dark,
}

/// <summary>記住使用者的主題選擇（淺色／深色／系統）。</summary>
public sealed class ThemeSettingsStore
{
    private readonly string _filePath;

    public ThemeSettingsStore(string filePath)
    {
        _filePath = Path.GetFullPath(filePath);
    }

    public string FilePath => _filePath;

    public AppThemePreference Load()
    {
        var stored = JsonFile.Read<StoredThemeSettings>(_filePath, JsonFile.SettingsOptions);
        return Parse(stored?.Theme);
    }

    public void Save(AppThemePreference preference)
    {
        JsonFile.Write(_filePath, new StoredThemeSettings { Theme = ToValue(preference) }, JsonFile.SettingsOptions);
    }

    public static AppThemePreference Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "light" => AppThemePreference.Light,
        "dark" => AppThemePreference.Dark,
        "system" => AppThemePreference.System,
        _ => AppThemePreference.System,
    };

    public static string ToValue(AppThemePreference preference) => preference switch
    {
        AppThemePreference.Light => "light",
        AppThemePreference.Dark => "dark",
        _ => "system",
    };

    private sealed class StoredThemeSettings
    {
        public string? Theme { get; set; }
    }
}
