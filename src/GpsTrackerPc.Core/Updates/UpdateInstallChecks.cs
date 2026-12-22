using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GpsTrackerPc.Core.Updates;

/// <summary>更新前的本機檢查：磁碟空間與 EXE 數位簽章。</summary>
public static class UpdateInstallChecks
{
    /// <summary>
    /// 安裝前檢查：簽章不合法或磁碟空間不足時回傳給使用者看的原因；可以安裝時回傳 null。
    /// </summary>
    public static string? CheckBeforeInstall(
        string downloadedFilePath,
        string currentExePath,
        out UpdateSignatureResult signature)
    {
        signature = UpdateSignature.Inspect(downloadedFilePath);
        if (signature.Status == UpdateSignatureStatus.Invalid)
        {
            return "更新檔數位簽章不合法，已停止安裝：" + (signature.Error ?? "簽章驗證失敗");
        }

        var requiredBytes = new FileInfo(downloadedFilePath).Length * 2 + 50L * 1024 * 1024;
        if (!HasFreeSpace(
                Path.GetDirectoryName(currentExePath) ?? AppContext.BaseDirectory,
                requiredBytes,
                out var availableBytes))
        {
            return $"安裝空間不足：需要約 {FormatBytes(requiredBytes)}，可用 {FormatBytes(availableBytes)}。";
        }

        return null;
    }

    public static string FormatBytes(double bytes)
    {
        if (bytes >= 1024 * 1024)
        {
            return $"{bytes / (1024 * 1024):0.0} MB";
        }

        if (bytes >= 1024)
        {
            return $"{bytes / 1024:0.0} KB";
        }

        return $"{bytes:0} B";
    }

    public static bool HasFreeSpace(string directoryPath, long requiredBytes, out long availableBytes)
    {
        availableBytes = 0;
        try
        {
            var directory = new DirectoryInfo(Path.GetFullPath(directoryPath));
            while (!directory.Exists && directory.Parent != null)
            {
                directory = directory.Parent;
            }

            var root = Path.GetPathRoot(directory.FullName);
            if (string.IsNullOrEmpty(root))
            {
                return false;
            }

            var drive = new DriveInfo(root);
            availableBytes = drive.AvailableFreeSpace;
            return availableBytes >= requiredBytes;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }
}

public enum UpdateSignatureStatus
{
    Unsigned,
    Valid,
    Invalid,
}

public sealed record UpdateSignatureResult(UpdateSignatureStatus Status, string? Subject, string? Error)
{
    public static UpdateSignatureResult Unsigned { get; } =
        new(UpdateSignatureStatus.Unsigned, null, "檔案沒有數位簽章");
}

/// <summary>
/// 讀取 Authenticode 簽章。專案目前沒有簽章憑證，所以未簽章只警告、不阻擋；
/// 有簽章但鏈結驗證失敗則視為不合法。
/// </summary>
public static class UpdateSignature
{
    public static UpdateSignatureResult Inspect(string filePath)
    {
        try
        {
#pragma warning disable SYSLIB0057 // 讀取已簽章 PE 的 Authenticode 憑證目前只有這個 API。
            using var certificate = X509Certificate.CreateFromSignedFile(filePath);
#pragma warning restore SYSLIB0057
            using var certificate2 = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
            using var chain = new X509Chain
            {
                ChainPolicy =
                {
                    RevocationMode = X509RevocationMode.NoCheck,
                    VerificationFlags = X509VerificationFlags.NoFlag,
                },
            };

            var valid = chain.Build(certificate2);
            var subject = certificate2.Subject;
            return valid
                ? new UpdateSignatureResult(UpdateSignatureStatus.Valid, subject, null)
                : new UpdateSignatureResult(
                    UpdateSignatureStatus.Invalid,
                    subject,
                    "數位簽章鏈結驗證失敗");
        }
        catch (CryptographicException)
        {
            return UpdateSignatureResult.Unsigned;
        }
        catch (Exception ex)
        {
            return new UpdateSignatureResult(UpdateSignatureStatus.Invalid, null, ex.Message);
        }
    }
}
