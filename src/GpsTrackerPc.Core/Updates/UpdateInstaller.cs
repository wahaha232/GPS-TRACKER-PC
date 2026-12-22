namespace GpsTrackerPc.Core.Updates;

public sealed record UpdateApplyResult(bool Success, string? ErrorMessage);

/// <summary>
/// 以「目前 EXE 改名成 .old → 放入新檔 → 重新啟動」替換。
/// 任何一步失敗都會把 .old 搬回原位；下次啟動再清掉 .old。
/// </summary>
public static class UpdateInstaller
{
    /// <summary>新版本允許「沒成功載入首頁」的啟動次數；超過就自動換回 .old。</summary>
    public const int MaxUnconfirmedStarts = 2;

    public static string CurrentExecutablePath =>
        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "GpsTrackerPc.exe");

    /// <summary>
    /// 程式一啟動就呼叫。剛安裝的新版本連續 <see cref="MaxUnconfirmedStarts"/> 次啟動都沒有走到
    /// <see cref="CleanupOldVersion"/>（首頁載入成功）時，換回上一個版本並重啟；
    /// 回傳 true 代表已換回，呼叫端要結束本次啟動。
    /// </summary>
    public static bool RollbackIfStartupKeepsFailing(string currentExePath, Action restart)
    {
        var marker = PendingMarkerPath(currentExePath);
        try
        {
            if (!File.Exists(marker))
            {
                return false;
            }

            _ = int.TryParse(File.ReadAllText(marker).Trim(), out var failedStarts);
            if (failedStarts < MaxUnconfirmedStarts)
            {
                File.WriteAllText(marker, (failedStarts + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
                return false;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        return Rollback(currentExePath, restart).Success;
    }

    public static UpdateApplyResult Apply(
        string downloadedFilePath,
        string currentExePath,
        Action restart)
    {
        if (!File.Exists(downloadedFilePath))
        {
            return new UpdateApplyResult(false, "找不到下載的更新檔");
        }

        // 只接受 EXE；舊版 Release 若只提供 ZIP，直接覆蓋 EXE 會讓程式再也開不起來。
        if (!string.Equals(Path.GetExtension(downloadedFilePath), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            return new UpdateApplyResult(false, "更新檔不是 EXE，已停止安裝：" + Path.GetFileName(downloadedFilePath));
        }

        if (!File.Exists(currentExePath))
        {
            return new UpdateApplyResult(false, "找不到目前的執行檔");
        }

        var backupPath = currentExePath + ".old";
        try
        {
            if (File.Exists(backupPath))
            {
                File.Delete(backupPath);
            }

            File.Move(currentExePath, backupPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new UpdateApplyResult(false, "無法備份目前版本：" + ex.Message);
        }

        // File.Move 會保留原檔的修改時間（上一次安裝的時間）；不重設的話，
        // 兩次更新相隔超過 7 天時，CleanupOldVersion 會在下次啟動就刪掉 .old，無法回復。
        try
        {
            File.SetLastWriteTimeUtc(backupPath, DateTime.UtcNow);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 時間設不了不影響安裝；最壞情況是 .old 提早被清掉。
        }

        try
        {
            File.Copy(downloadedFilePath, currentExePath, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Restore(backupPath, currentExePath);
            return new UpdateApplyResult(false, "無法寫入新版本：" + ex.Message);
        }

        try
        {
            restart();
        }
        catch (Exception ex)
        {
            Restore(backupPath, currentExePath);
            return new UpdateApplyResult(false, "無法重新啟動：" + ex.Message);
        }

        try
        {
            File.WriteAllText(PendingMarkerPath(currentExePath), "0");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 寫不了標記只是少了自動回滾，手動「回復上一個版本」仍可用。
        }

        return new UpdateApplyResult(true, null);
    }

    /// <summary>
    /// 首頁載入成功後呼叫：確認新版本可用（清掉待確認標記），
    /// 上一個版本保留 7 天供手動回復，超過時間才刪掉。
    /// </summary>
    public static void CleanupOldVersion(string currentExePath)
    {
        try
        {
            DeleteIfExists(PendingMarkerPath(currentExePath));

            var backupPath = currentExePath + ".old";
            if (File.Exists(backupPath) &&
                DateTime.UtcNow - File.GetLastWriteTimeUtc(backupPath) > TimeSpan.FromDays(7))
            {
                File.Delete(backupPath);
            }

            // 回復版本時被換下來的檔案；下次啟動已不在使用中，可以刪。
            var failedPath = currentExePath + ".failed";
            if (File.Exists(failedPath))
            {
                File.Delete(failedPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 舊檔清不掉不影響本次啟動。
        }
    }

    /// <summary>把上一個版本（.old）換回來，並要求呼叫端重啟。</summary>
    public static UpdateApplyResult Rollback(string currentExePath, Action restart)
    {
        var backupPath = currentExePath + ".old";
        if (!File.Exists(backupPath))
        {
            return new UpdateApplyResult(false, "找不到上一個版本（.old）");
        }

        var failedPath = currentExePath + ".failed";
        try
        {
            if (File.Exists(failedPath))
            {
                File.Delete(failedPath);
            }

            File.Move(currentExePath, failedPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new UpdateApplyResult(false, "無法暫存目前版本：" + ex.Message);
        }

        try
        {
            File.Copy(backupPath, currentExePath, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Restore(failedPath, currentExePath);
            return new UpdateApplyResult(false, "無法還原上一個版本：" + ex.Message);
        }

        try
        {
            restart();
        }
        catch (Exception ex)
        {
            Restore(failedPath, currentExePath);
            return new UpdateApplyResult(false, "無法重新啟動：" + ex.Message);
        }

        try
        {
            // 標記先刪：從啟動檢查回滾時 failedPath 就是執行中的 EXE，刪不掉會跳到 catch。
            DeleteIfExists(PendingMarkerPath(currentExePath));
            File.Delete(failedPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 下次啟動再清。
        }

        return new UpdateApplyResult(true, null);
    }

    /// <summary>
    /// 清掉已安裝或更舊版本的背景下載資料夾，以及放了 7 天以上的 .part；
    /// 比目前版本新的下載會保留，讓使用者重啟後還能續傳／安裝。
    /// </summary>
    public static void CleanupDownloads(string directory, string currentVersion)
    {
        try
        {
            if (!Directory.Exists(directory))
            {
                return;
            }

            foreach (var part in Directory.EnumerateFiles(directory, "*.part", SearchOption.AllDirectories))
            {
                try
                {
                    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(part) > TimeSpan.FromDays(7))
                    {
                        File.Delete(part);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }

            foreach (var subdirectory in Directory.EnumerateDirectories(directory))
            {
                var folderVersion = Path.GetFileName(subdirectory);
                if (!string.IsNullOrWhiteSpace(folderVersion) &&
                    UpdateVersion.VersionOf(folderVersion) != null &&
                    !UpdateVersion.IsNewer(currentVersion, folderVersion))
                {
                    try
                    {
                        Directory.Delete(subdirectory, recursive: true);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 清不掉不影響程式。
        }
    }

    private static string PendingMarkerPath(string currentExePath) => currentExePath + ".pending";

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static void Restore(string backupPath, string currentExePath)
    {
        try
        {
            if (File.Exists(currentExePath))
            {
                File.Delete(currentExePath);
            }

            if (File.Exists(backupPath))
            {
                File.Move(backupPath, currentExePath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 還原失敗時保留 .old，讓使用者至少還能手動處理。
        }
    }
}
