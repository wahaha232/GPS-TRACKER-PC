using GpsTrackerPc.Core.Util;

namespace GpsTrackerPc.Core.Settings;

public sealed record StorageSettings(string? DataDirectory);

/// <summary>
/// 本機資料夾位置設定。設定檔固定在 %LOCALAPPDATA%\GpsTrackerPc，
/// 避免資料夾改到別處後找不到自己的設定。
/// </summary>
public sealed class StorageSettingsStore
{
    private readonly string _filePath;

    public StorageSettingsStore(string filePath)
    {
        _filePath = Path.GetFullPath(filePath);
    }

    public string FilePath => _filePath;

    public StorageSettings Load()
    {
        var path = JsonFile.Read<StoredStorageSettings>(_filePath, JsonFile.SettingsOptions)?.DataDirectory;
        return new StorageSettings(string.IsNullOrWhiteSpace(path) ? null : path.Trim());
    }

    public void Save(StorageSettings settings)
    {
        JsonFile.Write(_filePath, new StoredStorageSettings { DataDirectory = settings.DataDirectory }, JsonFile.SettingsOptions);
    }

    public void SetDataDirectory(string? path) =>
        Save(new StorageSettings(string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path)));

    private sealed class StoredStorageSettings
    {
        public string? DataDirectory { get; set; }
    }
}
