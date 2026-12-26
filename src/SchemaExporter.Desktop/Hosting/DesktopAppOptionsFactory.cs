using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using CloudyWing.DesktopKit.Hosting;
using CloudyWing.DesktopKit.Wpf;
using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;

namespace CloudyWing.SchemaExporter.Desktop.Hosting;

/// <summary>
/// 組裝桌面程式交給 DesktopKit 的啟動選項。
/// </summary>
internal static class DesktopAppOptionsFactory {
    private const string ApplicationId = "CloudyWing.SchemaExporter";
    private const string DisplayName = "資料庫結構匯出工具";
    private const string IconUri = "/Assets/SchemaExporter.ico";

    /// <summary>
    /// 建立啟動選項。
    /// </summary>
    /// <param name="redirectedDataDirectory">要改用的資料目錄；只有完整路徑會被採用。</param>
    /// <returns>啟動選項。建立過程不讀寫任何檔案。</returns>
    public static DesktopAppOptions Create(string? redirectedDataDirectory) {
        bool isRedirected = Path.IsPathFullyQualified(redirectedDataDirectory ?? "");
        string dataDirectory = Path.GetFullPath(AppPaths.ResolveUserConfigDirectory(redirectedDataDirectory));
        IConfiguration? configuration = null;
        StartupGuardOptions? startupGuard = null;

        DesktopAppOptions options = new() {
            AppId = ApplicationId,
            DisplayName = DisplayName,
            UICulture = System.Globalization.CultureInfo.GetCultureInfo("zh-Hant"),
            RootComponentType = typeof(Components.App),
            // 更新只在使用者按下套用時進行，關閉程式不套用。
            ApplyUpdateOnExit = false,
            StartUpdateServiceOnStartup = true,
            // 預設目錄是 <AppId>.Data；既有的設定、連線與主題存放在這個目錄，命令列工具也讀同一份，因此指定沿用。
            ConfigureDataDirectory = directory => directory.RootOverride = dataDirectory,
            OnBeforeServices = (_, _) => {
                try {
                    SpreadsheetExporterBootstrapper.Configure();
                    AppPaths.EnsureUserConfigExists(dataDirectory);
                    configuration = SchemaExporterConfiguration.Build(requiresUserConfig: true, dataDirectory);
                } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or JsonException) {
                    // DesktopKit 在啟動失敗當下才讀取訊息，改寫後使用者看得到失敗原因。
                    if (startupGuard is not null) {
                        startupGuard.FailureMessage = $"應用程式啟動失敗：{ex.Message}";
                    }

                    return Task.FromException(ex);
                }

                return Task.CompletedTask;
            },
#if DEBUG
            ConfigureWpf = wpf => wpf.AreDevToolsEnabled = true,
#endif
            ConfigureHost = (builder, _) => builder.Services.AddSchemaExporterDesktop(
                configuration ?? throw new InvalidOperationException("尚未建立組態。"),
                dataDirectory,
                usesIsolatedUpdates: isRedirected
            )
        };

        options.StartupGuard.Configure = (guardOptions, _) => {
            guardOptions.FailureTitle = "啟動失敗";
            startupGuard = guardOptions;
        };
        options.MainWindow.Title = DisplayName;
        options.MainWindow.IconUri = new Uri(IconUri, UriKind.Relative);
        // 沒有記憶的視窗位置時由 WPF 置中；有記憶位置時以記憶的位置為準。
        options.MainWindow.StartupLocation = WindowStartupLocation.CenterScreen;
        options.MainWindow.Width = 1100;
        options.MainWindow.Height = 760;
        options.MainWindow.MinWidth = 900;
        options.MainWindow.MinHeight = 600;
        options.MainWindow.Tray.IsEnabled = false;
        // 登出或關機時系統等待應用程式的時間有限，縮短等待進行中匯出收尾的上限。
        options.MainWindow.CloseController.Configure = (close, _) => close.SessionEndingShutdownTimeout = TimeSpan.FromSeconds(4);
        options.MainWindow.ConfigureWebView = (webView, _) => {
            webView.UserDataFolder = Path.Combine(dataDirectory, "webview2");
            // 介面只顯示本機打包的資源；外部網址不在 WebView 內開啟，也不交給瀏覽器。
            webView.ExternalLinks = ExternalLinkMode.Cancel;
        };

        if (isRedirected) {
            // 導向到其他資料目錄的執行個體不可與正式安裝互相喚起，也不可執行安裝程式的掛勾。
            string suffix = CreateDirectorySuffix(dataDirectory);
            options.SingleInstance.Configure = (instance, _) => instance.AppId = $"{ApplicationId}.{suffix}";
            options.Velopack.Replacement = () => { };
        }

        return options;
    }

    // string.GetHashCode 每個處理序不同，不能用來讓兩個執行個體得到相同名稱。
    private static string CreateDirectorySuffix(string dataDirectory) {
        string normalized = Path.TrimEndingDirectorySeparator(dataDirectory).ToUpperInvariant();
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(hash.AsSpan(0, 8));
    }
}
