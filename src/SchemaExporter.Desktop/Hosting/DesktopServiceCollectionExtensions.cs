using System.IO;
using CloudyWing.DesktopKit.Core;
using CloudyWing.DesktopKit.MudBlazor;
using CloudyWing.DesktopKit.Updates;
using CloudyWing.DesktopKit.Wpf;
using CloudyWing.SchemaExporter.Core;
using CloudyWing.SchemaExporter.Desktop.State;
using CloudyWing.SchemaExporter.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MudBlazor.Services;

namespace CloudyWing.SchemaExporter.Desktop.Hosting;

/// <summary>
/// 註冊桌面程式使用的服務。儲存服務與 BlazorWebView 由 DesktopKit 的主機註冊。
/// </summary>
internal static class DesktopServiceCollectionExtensions {
    private const string UpdateRepositoryUrl = "https://github.com/CloudyWing/SchemaExporter";

    /// <summary>
    /// 註冊介面元件、記錄、資料遷移、更新、匯出核心與畫面狀態服務。
    /// </summary>
    /// <param name="services">要更新的服務集合。</param>
    /// <param name="configuration">應用程式組態。</param>
    /// <param name="userConfigDirectory">使用者設定目錄。</param>
    /// <param name="usesIsolatedUpdates">若要改用不連網的更新引擎則為 <see langword="true" />；否則為 <see langword="false" />。</param>
    /// <returns>已更新的服務集合。</returns>
    public static IServiceCollection AddSchemaExporterDesktop(
        this IServiceCollection services,
        IConfiguration configuration,
        string userConfigDirectory,
        bool usesIsolatedUpdates
    ) {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(userConfigDirectory);

        // 遷移必須是第一個啟動的服務，主題偏好在主視窗建立時讀取一次。
        services.AddSingleton<IHostedService>(provider => new LegacyDataMigrationService(
            userConfigDirectory,
            provider.GetRequiredService<ILogger<LegacyDataMigrationService>>()
        ));
        services.AddLogging(logging => {
            logging.SetMinimumLevel(LogLevel.Information);
            logging.AddDesktopKitFileLogger(
                Path.Combine(userConfigDirectory, "logs", "schema-exporter.log"),
                options => options.MinimumLevel = LogLevel.Information
            );
        });

        services.AddMudServices();
        services.AddDesktopKitWpfSystemServices();
        // AddDesktopKitMudBlazor 只在尚未註冊時使用記憶體版本，檔案版本須先註冊。
        services.AddSingleton<IThemePreferenceStore, FileThemePreferenceStore>();
        services.AddDesktopKitMudBlazor();

        // AddDesktopKitUpdates 只在尚未註冊時使用 Velopack 引擎，替代引擎須先註冊。
        if (usesIsolatedUpdates) {
            services.AddSingleton<IUpdateEngine, IsolatedUpdateEngine>();
        }

        services.AddSchemaExporterUpdates();
        // 須排在資料遷移之後，遷移維持第一個啟動的服務。
        services.AddHostedService<ExportSleepPreventionService>();
        services.AddSchemaExporterCore(configuration);
        services.AddSchemaExporterInfrastructure(userConfigDirectory);
        services.AddSingleton<ExportWorkspace>();
        services.AddSingleton<SettingsWorkspace>();

        return services;
    }

    /// <summary>
    /// 註冊更新服務，以及匯出與套用更新共用的忙碌協調器。更新偏好寫入資料目錄。
    /// </summary>
    /// <param name="services">要更新的服務集合。</param>
    /// <returns>已更新的服務集合。</returns>
    public static IServiceCollection AddSchemaExporterUpdates(this IServiceCollection services) {
        ArgumentNullException.ThrowIfNull(services);

        services.AddDesktopKitBusyCoordinator();
        services.AddDesktopKitBusyUpdateApplyGate(options => options.BusyReason = "匯出進行中，請完成後再更新。");
        // AddDesktopKitUpdates 只在尚未註冊時使用記憶體版本，檔案版本須先註冊。
        services.AddSingleton<IUpdatePreferenceStore, FileUpdatePreferenceStore>();
        services.AddDesktopKitUpdates(UpdateRepositoryUrl);

        return services;
    }
}
