using System.Net;
using System.Net.Sockets;

namespace GpsTrackerPc.Core.Social;

/// <summary>邀請碼與本機設定共用的格式檢查；所有外部字串都要先經過這裡。</summary>
public static class SocialValidation
{
    public static bool IsSafeId(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 64 &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    public static bool IsSafeTopic(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 64 &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    public static bool IsSafeName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > SocialLimits.MaxNameLength)
        {
            return false;
        }

        return value.Trim().All(character => !char.IsControl(character));
    }

    public static string NormalizeName(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length > SocialLimits.MaxNameLength)
        {
            trimmed = trimmed[..SocialLimits.MaxNameLength];
        }

        return trimmed;
    }

    public static string NormalizeServer(string? value)
    {
        if (!TryParseServer(value, out var server))
        {
            return SocialLimits.DefaultServer;
        }

        return server;
    }

    public static bool TryParseServer(string? value, out string server)
    {
        server = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri))
        {
            return false;
        }

        // 邀請碼可以指定中繼伺服器：只接受 https 的公開主機，
        // 避免邀請碼把程式導去連內網或本機服務。
        if (uri.Scheme != Uri.UriSchemeHttps || IsPrivateHost(uri))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            string.IsNullOrWhiteSpace(uri.Host))
        {
            return false;
        }

        server = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        return true;
    }

    // shortcut: 只看網址字面（IP、localhost、單節名稱、.local／.internal／.lan），不做 DNS 解析；
    // 公開網域解析到內網位址（DNS rebinding）擋不到，要擋得在連線時檢查實際 IP。
    private static bool IsPrivateHost(Uri uri)
    {
        if (IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip))
        {
            if (ip.IsIPv4MappedToIPv6)
            {
                ip = ip.MapToIPv4();
            }

            if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            {
                // ::1、::、fe80::/10、fec0::/10、fc00::/7
                return IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.IPv6Any) ||
                       ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal;
            }

            var b = ip.GetAddressBytes();
            return b[0] is 0 or 10 or 127 ||
                   (b[0] == 100 && b[1] is >= 64 and <= 127) || // 100.64.0.0/10（電信級 NAT）
                   (b[0] == 169 && b[1] == 254) ||
                   (b[0] == 172 && b[1] is >= 16 and <= 31) ||
                   (b[0] == 192 && b[1] == 168);
        }

        var host = uri.IdnHost.TrimEnd('.');
        return !host.Contains('.') ||
               string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
               host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ||
               host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
               host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase) ||
               host.EndsWith(".lan", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsValidLatitude(double value) => double.IsFinite(value) && value is >= -90.0 and <= 90.0;

    public static bool IsValidLongitude(double value) => double.IsFinite(value) && value is >= -180.0 and <= 180.0;

    public static bool IsPlausibleTimestamp(long unixMilliseconds)
    {
        if (unixMilliseconds <= 0)
        {
            return false;
        }

        var time = DateTimeOffset.FromUnixTimeMilliseconds(unixMilliseconds);
        return time.Year is >= 2020 and <= 2100;
    }

    public static bool IsValidTarget(SocialTarget? target)
    {
        if (target == null)
        {
            return false;
        }

        if (!Enum.IsDefined(target.Kind) ||
            !IsSafeId(target.Id) ||
            !IsSafeName(target.Name) ||
            !IsSafeTopic(target.Topic) ||
            !TryParseServer(target.Server, out _))
        {
            return false;
        }

        if (!SocialCrypto.TryDecodeKey(target.KeyBase64, out _))
        {
            return false;
        }

        return target.CreatedAtMs >= 0;
    }
}
