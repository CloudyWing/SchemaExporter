using System.Text.Json;
using System.Text.Json.Nodes;

namespace CloudyWing.SchemaExporter.Desktop.UITests;

/// <summary>
/// 啟動受測程式前的隔離檢查；任一項不成立就拋出例外，受測程式不會被啟動。
/// </summary>
/// <remarks>
/// 只比對路徑與環境變數名稱，不讀取使用者資料目錄的任何內容；路徑上的 junction 與 symbolic link 會先解析到實際位置。
/// </remarks>
internal static class DesktopTestIsolation {
    /// <summary>
    /// 全部測試暫存目錄的上層目錄名稱，位於系統暫存目錄之下。
    /// </summary>
    public const string TemporaryRootName = "SchemaExporter.Desktop.UITests";

    /// <summary>
    /// 安裝預設的匯出位置。
    /// </summary>
    public const string DefaultExportDirectory = @"D:\SchemaExports";

    private static readonly string[] UserDataDirectoryNames = [
        "SchemaExporter",
        "CloudyWing.SchemaExporter",
        "CloudyWing.SchemaExporter.WebView2"
    ];

    /// <summary>
    /// 檢查測試使用的目錄都位於該測試自己的暫存根目錄，且不落在真實的使用者資料位置。
    /// </summary>
    public static void ValidateDirectories(
        string testRoot,
        string localAppData,
        string dataDirectory,
        string exportDirectory,
        string temporaryDirectory,
        string realLocalAppData,
        string defaultExportDirectory = DefaultExportDirectory
    ) {
        string[] testPaths = [testRoot, localAppData, dataDirectory, exportDirectory];
        foreach (string path in testPaths.Append(temporaryDirectory).Append(realLocalAppData)) {
            Require(Path.IsPathFullyQualified(path), $"路徑必須是完整路徑：'{path}'");
        }

        string temporary = Normalize(temporaryDirectory);
        string real = Normalize(realLocalAppData);
        // 暫存目錄若包住真實的使用者資料目錄，「位於暫存目錄下」就不再代表安全。
        Require(!IsSameOrUnder(real, temporary), $"系統暫存目錄包含使用者資料目錄：'{temporary}'");
        string[] protectedDirectories = [.. UserDataDirectoryNames.Select(x => Path.Combine(real, x)), defaultExportDirectory];
        foreach (string protectedDirectory in protectedDirectories) {
            Require(!IsSameOrUnder(temporary, protectedDirectory), $"系統暫存目錄位於使用者資料或匯出目錄內：'{temporary}'");
        }

        Require(IsUnder(testRoot, Path.Combine(temporary, TemporaryRootName)), $"測試根目錄不在暫存目錄下：'{testRoot}'");
        Require(IsSameOrUnder(localAppData, testRoot), $"LOCALAPPDATA 不在測試根目錄下：'{localAppData}'");
        Require(IsUnder(dataDirectory, testRoot), $"資料目錄不在測試根目錄下：'{dataDirectory}'");
        Require(IsUnder(exportDirectory, testRoot), $"匯出目錄不在測試根目錄下：'{exportDirectory}'");

        foreach (string path in testPaths) {
            bool isReal = string.Equals(Normalize(path), real, StringComparison.OrdinalIgnoreCase)
                || IsUnder(path, real) && !IsUnder(path, temporary);
            Require(!isReal, $"路徑位於真實的使用者資料目錄：'{path}'");
            // 暫存目錄下的子目錄可能是指向受保護目錄的連結，因此解析後的每個測試路徑也要比對。
            Require(
                !protectedDirectories.Any(x => IsSameOrUnder(path, x)),
                $"路徑位於使用者資料或匯出目錄內：'{path}'"
            );
        }
    }

    /// <summary>
    /// 檢查會被受測程式繼承、且能改變資料位置或匯出位置的環境變數沒有設定。
    /// </summary>
    public static void ValidateInheritedEnvironment(IEnumerable<string> variableNames) {
        foreach (string name in variableNames) {
            bool isOverride = name.StartsWith("Schema__", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Schema:", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("WEBVIEW2_", StringComparison.OrdinalIgnoreCase);
            Require(!isOverride, $"環境變數 '{name}' 會覆寫受測程式的設定，請先移除。");
        }
    }

    /// <summary>
    /// 檢查受測執行檔是指定工作樹建置的輸出。
    /// </summary>
    public static void ValidateExecutablePath(string executablePath, string repositoryRoot) {
        Require(Path.IsPathFullyQualified(executablePath), $"執行檔路徑必須是完整路徑：'{executablePath}'");
        string outputRoot = Path.Combine(repositoryRoot, "src", "SchemaExporter.Desktop", "bin");
        Require(IsUnder(executablePath, outputRoot), $"受測執行檔不是本工作樹的建置輸出：'{executablePath}'");
    }

    /// <summary>
    /// 檢查使用者設定檔存在，且匯出位置在測試根目錄下。
    /// </summary>
    /// <remarks>
    /// 設定檔不存在時受測程式會複製安裝預設值，預設的匯出位置在暫存目錄之外，因此必須先寫好。
    /// 內容無法解析時受測程式啟動即失敗，不會匯出。
    /// </remarks>
    public static void ValidateUserConfig(string configFile, string testRoot) {
        Require(File.Exists(configFile), $"尚未建立測試用設定檔：'{configFile}'");

        JsonNode? root;
        try {
            // 與受測程式的組態讀取一樣接受註解與尾端逗號，否則它讀得到的檔案在這裡會被當成無法解析而放行。
            root = JsonNode.Parse(
                File.ReadAllText(configFile),
                documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }
            );
        } catch (JsonException) {
            return;
        }

        string? exportPath = root?["Schema"]?["ExportPath"]?.GetValue<string>();
        Require(
            exportPath is not null && Path.IsPathFullyQualified(exportPath) && IsUnder(exportPath, testRoot),
            $"ExportPath 不在測試根目錄下：'{exportPath}'"
        );
    }

    private static string Normalize(string path) {
        return Path.TrimEndingDirectorySeparator(ResolveLinks(Path.GetFullPath(path)));
    }

    /// <summary>
    /// 由根目錄往下逐層解析連結；尚未建立的部分沒有連結可解析，原樣接在實際位置之後。
    /// </summary>
    private static string ResolveLinks(string fullPath) {
        string? parent = Path.GetDirectoryName(fullPath);
        if (parent is null) {
            return fullPath;
        }

        string current = Path.Combine(ResolveLinks(parent), Path.GetFileName(fullPath));
        FileSystemInfo? target = new DirectoryInfo(current).LinkTarget is null
            ? null
            : Directory.ResolveLinkTarget(current, returnFinalTarget: true);
        return target is null ? current : ResolveLinks(target.FullName);
    }

    private static bool IsSameOrUnder(string path, string parent) {
        return string.Equals(Normalize(path), Normalize(parent), StringComparison.OrdinalIgnoreCase) || IsUnder(path, parent);
    }

    private static bool IsUnder(string path, string parent) {
        return Normalize(path).StartsWith(Normalize(parent) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static void Require(bool condition, string message) {
        if (!condition) {
            throw new InvalidOperationException($"隔離檢查失敗，未啟動受測程式。{message}");
        }
    }
}
