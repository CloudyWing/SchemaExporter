using System.Security.Cryptography;
using System.Text;
using CloudyWing.DesktopKit.Security;

namespace CloudyWing.SchemaExporter.Infrastructure.Security;

/// <summary>
/// 以 Windows DPAPI（目前使用者範圍）實作 <see cref="IConnectionStringProtector"/>。
/// </summary>
/// <remarks>
/// 加密值只能由同一台電腦、同一個 Windows 使用者解開；複製設定檔到其他電腦或使用者後必須重新輸入連線字串。
/// </remarks>
public sealed class DpapiConnectionStringProtector : IConnectionStringProtector {
    private const string NotSupportedMessage = "加密連線字串只支援 Windows。";
    // 額外 entropy 讓其他程式即使以相同使用者呼叫 DPAPI，也無法直接解開本工具的值。
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("CloudyWing.SchemaExporter.ConnectionString.v1");

    /// <inheritdoc/>
    public string Protect(string connectionString) {
        ArgumentNullException.ThrowIfNull(connectionString);
        if (!OperatingSystem.IsWindows()) {
            throw new PlatformNotSupportedException(NotSupportedMessage);
        }

        // 套件的建構式在非 Windows 會擲出例外，因此在平台判斷之後才建立。
        return new DpapiStringProtector(new DpapiSecretProtector(Entropy)).Protect(connectionString);
    }

    /// <inheritdoc/>
    public string Unprotect(string protectedValue) {
        ArgumentNullException.ThrowIfNull(protectedValue);
        if (!OperatingSystem.IsWindows()) {
            throw new PlatformNotSupportedException(NotSupportedMessage);
        }

        string payload = protectedValue.Trim();
        if (!payload.StartsWith(ConnectionStringFormat.ProtectedPrefix, StringComparison.Ordinal)) {
            throw new CryptographicException("連線字串不是加密格式。");
        }

        // 套件的錯誤訊息不同，內容是否損毀在呼叫前自行判定，系統解密失敗的例外則原樣擲出。
        string encoded = payload[ConnectionStringFormat.ProtectedPrefix.Length..];
        try {
            if (Convert.FromBase64String(encoded).Length == 0) {
                throw new CryptographicException("加密連線字串的內容已損毀。");
            }
        } catch (FormatException ex) {
            throw new CryptographicException("加密連線字串的內容已損毀。", ex);
        }

        return new DpapiStringProtector(new DpapiSecretProtector(Entropy)).Unprotect(payload);
    }
}
