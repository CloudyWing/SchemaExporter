namespace CloudyWing.SchemaExporter.Infrastructure.Configuration;

/// <summary>
/// 提供應用程式各路徑的靜態存取與使用者設定檔初始化輔助。
/// </summary>
public static class AppPaths {
    private const string ApplicationDirectoryName = "SchemaExporter";
    private const string AppSettingsFileName = "appsettings.json";

    /// <summary>
    /// 取得使用者設定目錄路徑（%LocalAppData%\SchemaExporter）。
    /// </summary>
    public static string UserConfigDirectory => ResolveUserConfigDirectory(null);

    /// <summary>
    /// 取得使用者設定檔完整路徑（%LocalAppData%\SchemaExporter\appsettings.json）。
    /// </summary>
    public static string UserConfigFile => GetUserConfigFile(UserConfigDirectory);

    /// <summary>
    /// 取得執行檔所在目錄的出廠設定範本路徑（AppContext.BaseDirectory\appsettings.json）。Desktop 與 CLI 各自從自己的目錄讀取範本。
    /// </summary>
    public static string InstallConfigFile => Path.Combine(AppContext.BaseDirectory, AppSettingsFileName);

    /// <summary>
    /// 解析使用者設定目錄。
    /// </summary>
    /// <param name="redirectedDirectory">要改用的資料目錄；只有完整路徑會被採用。</param>
    /// <returns>
    /// <paramref name="redirectedDirectory"/> 為完整路徑時回傳該值；否則回傳 %LocalAppData%\SchemaExporter，
    /// 其中 <c>LOCALAPPDATA</c> 環境變數優先於系統的已知資料夾。
    /// </returns>
    public static string ResolveUserConfigDirectory(string? redirectedDirectory) {
        return Path.IsPathFullyQualified(redirectedDirectory ?? "")
            ? redirectedDirectory!
            : Path.Combine(GetLocalAppDataDirectory(), ApplicationDirectoryName);
    }

    /// <summary>
    /// 取得指定使用者設定目錄下的設定檔完整路徑。
    /// </summary>
    /// <param name="userConfigDirectory">使用者設定目錄。</param>
    /// <returns>設定檔完整路徑。</returns>
    public static string GetUserConfigFile(string userConfigDirectory) {
        return Path.Combine(userConfigDirectory, AppSettingsFileName);
    }

    /// <summary>
    /// 確保使用者設定檔存在，不存在時從安裝目錄複製預設設定。
    /// </summary>
    public static void EnsureUserConfigExists() {
        EnsureUserConfigExists(UserConfigDirectory);
    }

    /// <summary>
    /// 確保指定目錄下的使用者設定檔存在，不存在時從安裝目錄複製預設設定。
    /// </summary>
    /// <param name="userConfigDirectory">使用者設定目錄。</param>
    public static void EnsureUserConfigExists(string userConfigDirectory) {
        string userConfigFile = GetUserConfigFile(userConfigDirectory);
        if (File.Exists(userConfigFile)) {
            return;
        }

        Directory.CreateDirectory(userConfigDirectory);
        File.Copy(InstallConfigFile, userConfigFile);
    }

    private static string GetLocalAppDataDirectory() {
        string? localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        return string.IsNullOrWhiteSpace(localAppData)
            ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : localAppData;
    }
}
