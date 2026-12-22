namespace GpsTrackerPc.Core.Util;

/// <summary>內嵌網頁與本機資料夾的安全判斷（純字串規則，方便測試）。</summary>
public static class LocalSafety
{
    /// <summary>
    /// 網址是否為 App 自己的本機頁面（https＋指定的虛擬主機）。
    /// 網頁匯出檔案用的 <c>blob:https://本機主機/…</c> 也算。
    /// </summary>
    public static bool IsLocalPage(string? uri, params string[] allowedHosts) =>
        uri != null && uri.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)
            ? IsLocalPage(uri[5..], allowedHosts)
            : Uri.TryCreate(uri, UriKind.Absolute, out var parsed) &&
        parsed.Scheme == Uri.UriSchemeHttps &&
        allowedHosts.Any(host => string.Equals(parsed.Host, host, StringComparison.OrdinalIgnoreCase));

    /// <summary>可以交給系統瀏覽器開啟的外部網址（只限 http／https）。</summary>
    public static bool IsExternalWebLink(string? uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var parsed) &&
        (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps);

    /// <summary>
    /// 紀錄資料夾整個會對應給網頁讀取，所以不能是磁碟根目錄，也不能包含受保護的資料夾
    /// （程式設定、Token、程式本身）。不合法時回傳原因。
    /// </summary>
    public static string? CheckDataDirectory(string fullPath, params string[] protectedDirectories)
    {
        var candidate = Path.TrimEndingDirectorySeparator(Path.GetFullPath(fullPath));
        if (string.Equals(
                candidate,
                Path.TrimEndingDirectorySeparator(Path.GetPathRoot(candidate) ?? string.Empty),
                StringComparison.OrdinalIgnoreCase))
        {
            return "不能直接使用磁碟根目錄，請在裡面建立一個子資料夾。";
        }

        foreach (var directory in protectedDirectories)
        {
            var protectedPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
            if (string.Equals(candidate, protectedPath, StringComparison.OrdinalIgnoreCase) ||
                protectedPath.StartsWith(candidate + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return $"這個資料夾包含程式設定或程式本身（{protectedPath}），紀錄網頁會讀得到；請改選一個專用的子資料夾。";
            }
        }

        return null;
    }
}
