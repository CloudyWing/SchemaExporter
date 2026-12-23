using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Infrastructure.Configuration;
using CloudyWing.SchemaExporter.Infrastructure.Security;
using CloudyWing.SchemaExporter.Infrastructure.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace CloudyWing.SchemaExporter.Infrastructure;

/// <summary>
/// 提供跨 Host 共用基礎服務的相依性注入輔助方法。
/// </summary>
public static class ServiceCollectionExtensions {
    /// <summary>
    /// 註冊使用者設定存取、連線字串解析與開啟輸出資料夾等跨 Host 共用服務。
    /// </summary>
    /// <param name="services">要更新的服務集合。</param>
    /// <returns>已更新的服務集合。</returns>
    public static IServiceCollection AddSchemaExporterInfrastructure(this IServiceCollection services) {
        return services.AddSchemaExporterInfrastructure(AppPaths.UserConfigDirectory);
    }

    /// <summary>
    /// 註冊跨 Host 共用服務，使用者設定存取改用指定的使用者設定目錄。
    /// </summary>
    /// <param name="services">要更新的服務集合。</param>
    /// <param name="userConfigDirectory">使用者設定目錄。</param>
    /// <returns>已更新的服務集合。</returns>
    public static IServiceCollection AddSchemaExporterInfrastructure(this IServiceCollection services, string userConfigDirectory) {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(userConfigDirectory);

        services.AddSingleton<ISettingsService>(_ => new JsonSettingsService(userConfigDirectory));
        services.AddSingleton<IOutputFolderLauncher, ShellOutputFolderLauncher>();
        services.AddSingleton<IConnectionStringProtector, DpapiConnectionStringProtector>();
        services.AddSingleton<IConnectionStringResolver, ConnectionStringResolver>();

        return services;
    }
}
