using System.Text.Json;
using GpsTrackerPc.Core.Util;

namespace GpsTrackerPc.Core.Gpx;

public sealed record PendingUploadReport(
    int Uploaded,
    int Duplicates,
    int Failed,
    int Processed,
    string? LastError)
{
    public int Removed => Uploaded + Duplicates;
}

/// <summary>把待上傳紀錄逐一上傳；失敗會把原因寫回本機，讓管理畫面顯示。</summary>
public sealed class PendingRecordUploader
{
    private readonly PendingRecordStore _store;
    private readonly IRecordUploader _uploader;

    public PendingRecordUploader(PendingRecordStore store, IRecordUploader uploader)
    {
        _store = store;
        _uploader = uploader;
    }

    public async Task<PendingUploadReport> UploadAllAsync(
        int maxUploads,
        CancellationToken cancellationToken = default)
    {
        var records = _store.LoadAll();
        var uploaded = 0;
        var duplicates = 0;
        var failed = 0;
        var processed = 0;
        string? lastError = null;

        foreach (var record in records)
        {
            if (cancellationToken.IsCancellationRequested || processed >= maxUploads)
            {
                break;
            }

            processed++;
            try
            {
                var result = await _uploader.UploadAsync(
                    new GpxBuildResult(record.Track, record.Entry, null, null),
                    cancellationToken).ConfigureAwait(false);
                if (result.Status == UploadStatus.Uploaded)
                {
                    _store.Remove(record.Entry.TrackId);
                    uploaded++;
                }
                else if (result.Status == UploadStatus.Duplicate)
                {
                    _store.Remove(record.Entry.TrackId);
                    duplicates++;
                }
                else
                {
                    failed++;
                    lastError = result.ErrorMessage ?? "上傳失敗";
                    _store.RecordFailure(record.Entry.TrackId, lastError);
                    if (ShouldStop(result.FailureKind, record.Attempts))
                    {
                        break;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException)
            {
                failed++;
                lastError = ex.Message;
                _store.RecordFailure(record.Entry.TrackId, lastError);
                if (ShouldStop(UploadFailureKind.Retry, record.Attempts))
                {
                    break;
                }
            }
        }

        return new PendingUploadReport(uploaded, duplicates, failed, processed, lastError);
    }

    /// <summary>同一筆暫時性失敗達到這個次數後，改成跳過它，不再擋住後面的紀錄。</summary>
    public const int SkipAfterAttempts = 3;

    /// <param name="previousAttempts">這次失敗之前已經失敗過的次數。</param>
    private static bool ShouldStop(UploadFailureKind kind, int previousAttempts) => kind switch
    {
        UploadFailureKind.StopAll => true,
        UploadFailureKind.SkipRecord => false,
        // 通常是網路問題，先停等下一輪；但同一筆一直失敗多半是它自己的問題，就跳過。
        _ => previousAttempts + 1 < SkipAfterAttempts,
    };
}

/// <summary>每日自動補傳次數，避免一次把大量紀錄公開上傳。</summary>
public sealed class UploadQuotaStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _filePath;

    public UploadQuotaStore(string filePath)
    {
        _filePath = Path.GetFullPath(filePath);
    }

    public string FilePath => _filePath;

    public int GetTodayCount(DateTimeOffset now)
    {
        var state = JsonFile.Read<QuotaDocument>(_filePath, SerializerOptions);
        return state != null && state.Date == Today(now) ? Math.Max(0, state.Count) : 0;
    }

    public int Remaining(int dailyLimit, DateTimeOffset now) =>
        Math.Max(0, dailyLimit - GetTodayCount(now));

    public int Consume(int count, DateTimeOffset now)
    {
        if (count <= 0)
        {
            return GetTodayCount(now);
        }

        var today = Today(now);
        var next = GetTodayCount(now) + count;
        try
        {
            JsonFile.Write(_filePath, new QuotaDocument { Date = today, Count = next }, SerializerOptions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 寫不進去時仍回傳本次預估，下一輪會重新讀檔。
        }

        return next;
    }

    // 存進檔案的日期一律用西元格式；泰文等佛曆文化下年份會差 543 年。
    private static string Today(DateTimeOffset now) =>
        now.ToLocalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private sealed class QuotaDocument
    {
        public string Date { get; set; } = string.Empty;

        public int Count { get; set; }
    }
}
