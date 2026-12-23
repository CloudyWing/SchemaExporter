using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using CloudyWing.SchemaExporter.Infrastructure.Security;

namespace CloudyWing.SchemaExporter.Infrastructure.Tests.Security;

[TestFixture]
[Platform(Include = "Win")]
[SupportedOSPlatform("windows")]
public sealed class DpapiConnectionStringProtectorTests {
    // v0.7.0 直接以 ProtectedData 與此附加熵產生 dpapi: 字串；既有使用者的設定檔依賴這組值。
    private static readonly byte[] LegacyEntropy = Encoding.UTF8.GetBytes("CloudyWing.SchemaExporter.ConnectionString.v1");

    [TestCase("Server=db;Database=Sales;User Id=sa;Password=p@ss")]
    [TestCase("Server=資料庫;Database=業務;Password=密碼")]
    public void Unprotect_WhenValueWasProtectedByLegacyFormat_ReturnsOriginalValue(string connectionString) {
        string legacyValue = ProtectWithLegacyFormat(connectionString);
        DpapiConnectionStringProtector sut = new();

        string result = sut.Unprotect(legacyValue);

        Assert.That(result, Is.EqualTo(connectionString));
    }

    [Test]
    public void Protect_WhenValueIsProtected_CanBeReadByLegacyFormat() {
        DpapiConnectionStringProtector sut = new();

        string result = sut.Protect("Server=資料庫;Password=p");

        byte[] plaintext = ProtectedData.Unprotect(
            Convert.FromBase64String(result["dpapi:".Length..]),
            LegacyEntropy,
            DataProtectionScope.CurrentUser
        );
        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Does.StartWith("dpapi:"));
            Assert.That(Encoding.UTF8.GetString(plaintext), Is.EqualTo("Server=資料庫;Password=p"));
        }
    }

    [Test]
    public void Unprotect_WhenValueHasNoPrefix_ThrowsFormatMessage() {
        DpapiConnectionStringProtector sut = new();

        CryptographicException? exception = Assert.Throws<CryptographicException>(() => sut.Unprotect("Server=db;"));

        Assert.That(exception?.Message, Is.EqualTo("連線字串不是加密格式。"));
    }

    [TestCase("dpapi:")]
    [TestCase("dpapi:not-base64!")]
    public void Unprotect_WhenPayloadIsNotValid_ThrowsCorruptedMessage(string protectedValue) {
        DpapiConnectionStringProtector sut = new();

        CryptographicException? exception = Assert.Throws<CryptographicException>(() => sut.Unprotect(protectedValue));

        Assert.That(exception?.Message, Is.EqualTo("加密連線字串的內容已損毀。"));
    }

    [Test]
    public void Unprotect_WhenSystemCannotDecrypt_ThrowsCryptographicException() {
        DpapiConnectionStringProtector sut = new();
        string protectedValue = "dpapi:" + Convert.ToBase64String([1, 2, 3, 4]);

        Assert.Throws<CryptographicException>(() => sut.Unprotect(protectedValue));
    }

    private static string ProtectWithLegacyFormat(string value) {
        byte[] protectedBytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), LegacyEntropy, DataProtectionScope.CurrentUser);
        return "dpapi:" + Convert.ToBase64String(protectedBytes);
    }
}
