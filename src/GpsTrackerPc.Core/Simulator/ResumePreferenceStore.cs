using System.Text.Json;
using GpsTrackerPc.Core.Util;

namespace GpsTrackerPc.Core.Simulator;

public enum RestartPromptChoice
{
    AlwaysAsk,
    Continue,
    SaveAndEnd,
    Discard,
}

/// <summary>記住使用者對「重啟後如何處理暫停模擬」的選擇，可在設定重設。</summary>
public sealed class ResumePreferenceStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _filePath;

    public ResumePreferenceStore(string filePath)
    {
        _filePath = Path.GetFullPath(filePath);
    }

    public string FilePath => _filePath;

    public RestartPromptChoice Load()
    {
        var document = JsonFile.Read<PreferenceDocument>(_filePath, SerializerOptions);
        return document?.Choice is { } choice && Enum.IsDefined(choice)
            ? choice
            : RestartPromptChoice.AlwaysAsk;
    }

    public void Save(RestartPromptChoice choice)
    {
        JsonFile.Write(_filePath, new PreferenceDocument { Choice = choice }, SerializerOptions);
    }

    public void Reset() => Save(RestartPromptChoice.AlwaysAsk);

    private sealed class PreferenceDocument
    {
        public RestartPromptChoice Choice { get; set; }
    }
}
