using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GpsTrackerPc.Core.Util;

/// <summary>本機 JSON 設定／清單檔的共用讀寫。</summary>
internal static class JsonFile
{
    /// <summary>單值設定檔共用的格式（camelCase、讀取不分大小寫、縮排）。</summary>
    public static readonly JsonSerializerOptions SettingsOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    /// <summary>
    /// 檔案不存在或暫時讀不到時回傳 null。
    /// 內容壞掉時先把壞檔改名成 <c>*.corrupt-時間</c> 保留，再回傳 null；
    /// 這樣呼叫端之後用預設值存檔，也不會把原本的資料蓋掉。
    /// <paramref name="decode"/> 用於加密存放的檔案：把檔案位元組還原成 UTF-8 JSON；解不開同樣視為壞檔。
    /// </summary>
    public static T? Read<T>(
        string path,
        JsonSerializerOptions? options = null,
        Func<byte[], byte[]>? decode = null)
        where T : class
    {
        string? text = null;
        byte[]? bytes = null;
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            if (decode is null)
            {
                text = File.ReadAllText(path);
            }
            else
            {
                bytes = File.ReadAllBytes(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        try
        {
            text ??= Encoding.UTF8.GetString(decode!(bytes!));
            return JsonSerializer.Deserialize<T>(text, options);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or CryptographicException)
        {
            // ArgumentException：反序列化時 record 建構子（例如座標）驗證失敗，同樣視為壞檔。
            // CryptographicException：加密檔解不開（例如從別台電腦複製過來）。
            Quarantine(path);
            return null;
        }
    }

    public static void Write<T>(
        string path,
        T value,
        JsonSerializerOptions? options = null,
        Func<byte[], byte[]>? encode = null)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, options);
        AtomicFile.WriteAllBytes(path, encode is null ? bytes : encode(bytes));
    }

    private static void Quarantine(string path)
    {
        try
        {
            File.Move(path, $"{path}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss-fff}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 改名失敗時原檔仍在；最壞情況等同舊行為（下次存檔覆蓋）。
        }
    }
}
