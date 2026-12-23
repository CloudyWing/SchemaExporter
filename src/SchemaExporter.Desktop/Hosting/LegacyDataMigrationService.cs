using CloudyWing.SchemaExporter.Infrastructure.Migration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CloudyWing.SchemaExporter.Desktop.Hosting;

/// <summary>
/// 啟動時轉換舊版本的主題偏好，並記錄舊設定欄位無法轉換的提醒。轉換規則見 Infrastructure 的 Migration 資料夾。
/// </summary>
internal sealed partial class LegacyDataMigrationService : IHostedService {
    private readonly string userConfigDirectory;
    private readonly ILogger<LegacyDataMigrationService> logger;

    /// <summary>
    /// 初始化 <see cref="LegacyDataMigrationService"/> 類別的新執行個體。
    /// </summary>
    /// <param name="userConfigDirectory">使用者設定目錄。</param>
    /// <param name="logger">記錄器。</param>
    public LegacyDataMigrationService(string userConfigDirectory, ILogger<LegacyDataMigrationService> logger) {
        ArgumentException.ThrowIfNullOrWhiteSpace(userConfigDirectory);
        ArgumentNullException.ThrowIfNull(logger);

        this.userConfigDirectory = userConfigDirectory;
        this.logger = logger;
    }

    /// <inheritdoc/>
    public async Task StartAsync(CancellationToken cancellationToken) {
        // 兩項轉換分開攔截例外：遷移失敗不可擋住啟動，也不可讓另一項略過。
        try {
            foreach (string warning in LegacySettingsMigration.FindWarnings(userConfigDirectory)) {
                LogMigrationWarning(logger, warning);
            }
        } catch (Exception ex) {
            LogMigrationFailed(logger, ex);
        }

        try {
            foreach (string warning in await LegacyThemeMigration.ApplyAsync(userConfigDirectory, cancellationToken)) {
                LogMigrationWarning(logger, warning);
            }
        } catch (Exception ex) {
            LogMigrationFailed(logger, ex);
        }
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken) {
        return Task.CompletedTask;
    }

    [LoggerMessage(EventId = 4000, Level = LogLevel.Warning, Message = "舊版資料轉換提醒：{Warning}")]
    private static partial void LogMigrationWarning(ILogger logger, string warning);

    [LoggerMessage(EventId = 4001, Level = LogLevel.Warning, Message = "舊版資料轉換失敗，已略過。")]
    private static partial void LogMigrationFailed(ILogger logger, Exception exception);
}
