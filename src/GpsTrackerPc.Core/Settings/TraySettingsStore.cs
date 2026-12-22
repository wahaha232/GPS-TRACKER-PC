using GpsTrackerPc.Core.Util;

namespace GpsTrackerPc.Core.Settings;

public sealed record TraySettings(bool MinimizeToTray);

/// <summary>視窗縮小後是否收到工具列圖示區（系統匣）的設定。</summary>
public sealed class TraySettingsStore
{
    private readonly string _filePath;

    public TraySettingsStore(string filePath)
    {
        _filePath = Path.GetFullPath(filePath);
    }

    public string FilePath => _filePath;

    public TraySettings Load()
    {
        var stored = JsonFile.Read<StoredTraySettings>(_filePath, JsonFile.SettingsOptions);
        return new TraySettings(stored?.MinimizeToTray ?? false);
    }

    public void Save(TraySettings settings)
    {
        JsonFile.Write(_filePath, new StoredTraySettings { MinimizeToTray = settings.MinimizeToTray }, JsonFile.SettingsOptions);
    }

    public void SetMinimizeToTray(bool enabled) => Save(new TraySettings(enabled));

    private sealed class StoredTraySettings
    {
        public bool? MinimizeToTray { get; set; }
    }
}
