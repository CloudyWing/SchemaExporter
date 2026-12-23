using CloudyWing.SchemaExporter.Infrastructure.Configuration;

namespace CloudyWing.SchemaExporter.Infrastructure.Tests.Configuration;

internal sealed class AppSettingsTestScope : IDisposable {
    private readonly string? originalLocalAppData;
    private readonly byte[]? originalInstallConfig;
    private readonly byte[]? originalInstallBackupConfig;
    private readonly string temporaryRoot;

    public AppSettingsTestScope() {
        originalLocalAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        temporaryRoot = Path.Combine(
            Path.GetTempPath(),
            "SchemaExporter.Tests",
            Guid.NewGuid().ToString("N")
        );
        // 受測成員一律以參數接收目錄；環境變數改指向暫存目錄只是避免漏傳目錄時寫到使用者的真實設定。
        LocalAppDataDirectory = Path.Combine(temporaryRoot, "LocalAppData");
        Environment.SetEnvironmentVariable("LOCALAPPDATA", LocalAppDataDirectory);

        InstallConfigPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        InstallBackupConfigPath = Path.Combine(AppContext.BaseDirectory, "appsettings.backup.json");
        UserConfigDirectory = Path.Combine(temporaryRoot, "data");
        UserConfigPath = AppPaths.GetUserConfigFile(UserConfigDirectory);

        originalInstallConfig = ReadBytesIfExists(InstallConfigPath);
        originalInstallBackupConfig = ReadBytesIfExists(InstallBackupConfigPath);
    }

    public string InstallConfigPath { get; }

    public string UserConfigDirectory { get; }

    public string UserConfigPath { get; }

    public string LocalAppDataDirectory { get; }

    private string InstallBackupConfigPath { get; }

    public void Dispose() {
        RestoreFile(InstallConfigPath, originalInstallConfig);
        RestoreFile(InstallBackupConfigPath, originalInstallBackupConfig);
        Environment.SetEnvironmentVariable("LOCALAPPDATA", originalLocalAppData);

        if (Directory.Exists(temporaryRoot)) {
            Directory.Delete(temporaryRoot, recursive: true);
        }
    }

    private static byte[]? ReadBytesIfExists(string path) {
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    private static void RestoreFile(string path, byte[]? content) {
        if (content is null) {
            if (File.Exists(path)) {
                File.Delete(path);
            }

            return;
        }

        File.WriteAllBytes(path, content);
    }
}
