using System.Text.Json;
using System.Text.Json.Nodes;
using CloudyWing.SchemaExporter.Core;
using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Infrastructure.Configuration;

namespace CloudyWing.SchemaExporter.Infrastructure.Migration;

/// <summary>
/// 把舊版本寫入的設定欄位轉成目前的欄位。
/// </summary>
/// <remarks>
/// 轉換只在讀取時於記憶體內進行，不改寫設定檔：命令列工具只讀設定，讀取不得改動使用者的檔案，
/// 轉換失敗時原檔也須保持不變。提醒以回傳值交給呼叫端決定是否記錄，本類別不寫 log，
/// 因為命令列工具的一般記錄會進入 stdout。
/// </remarks>
public static class LegacySettingsMigration {
    private const string LegacyAiContextName = "GenerateAiContext";

    /// <summary>
    /// 就地轉換已解析的設定內容。
    /// </summary>
    /// <param name="root">設定檔的根節點。</param>
    /// <returns>無法照舊值轉換時的提醒；沒有提醒時為空清單。</returns>
    public static IReadOnlyList<string> Apply(JsonObject root) {
        ArgumentNullException.ThrowIfNull(root);

        List<string> warnings = [];
        if (root.TryGetPropertyValue(JsonSettingsService.SettingsVersionName, out JsonNode? version)
            && !(version is JsonValue versionValue && versionValue.TryGetValue(out long _))
        ) {
            warnings.Add($"{JsonSettingsService.SettingsVersionName} 不是整數，視為 0。");
        }

        if (root[SchemaOptions.OptionsName] is not JsonObject schema
            || schema[nameof(SchemaOptions.ExportResultOptions)] is not JsonObject exportResultOptions
            || exportResultOptions.ContainsKey(nameof(ExportResultOptions.GenerateSchemaSummary))
            || !exportResultOptions.TryGetPropertyValue(LegacyAiContextName, out JsonNode? legacy)
        ) {
            return warnings;
        }

        if (legacy is JsonValue legacyValue && legacyValue.TryGetValue(out bool generateSchemaSummary)) {
            exportResultOptions[nameof(ExportResultOptions.GenerateSchemaSummary)] = generateSchemaSummary;
        } else {
            warnings.Add(
                $"舊設定 {LegacyAiContextName} 不是布林值，{nameof(ExportResultOptions.GenerateSchemaSummary)} 採用預設值 false。"
            );
        }

        return warnings;
    }

    /// <summary>
    /// 讀取指定目錄的使用者設定檔並取得轉換提醒，不改寫檔案。
    /// </summary>
    /// <param name="userConfigDirectory">使用者設定目錄。</param>
    /// <returns>無法照舊值轉換時的提醒；設定檔不存在、根節點不是物件或沒有提醒時為空清單。</returns>
    /// <exception cref="JsonException">設定檔不是合法的 JSON。</exception>
    public static IReadOnlyList<string> FindWarnings(string userConfigDirectory) {
        ArgumentException.ThrowIfNullOrWhiteSpace(userConfigDirectory);

        string settingsFile = AppPaths.GetUserConfigFile(userConfigDirectory);
        return File.Exists(settingsFile) && Parse(settingsFile) is JsonObject root ? Apply(root) : [];
    }

    /// <summary>
    /// 產生供 <c>IConfiguration</c> 覆疊在設定檔之上的值。
    /// </summary>
    /// <param name="settingsFile">設定檔完整路徑。</param>
    /// <returns>轉換後需要覆疊的組態鍵值；不需要轉換或設定檔無法解析時為空集合。</returns>
    /// <remarks>
    /// 解析失敗時回傳空集合，錯誤由讀取同一檔案的 JSON 組態來源回報。
    /// </remarks>
    public static IReadOnlyDictionary<string, string?> CreateOverlay(string settingsFile) {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsFile);

        Dictionary<string, string?> overlay = [];
        try {
            if (Parse(settingsFile) is not JsonObject root) {
                return overlay;
            }

            string summaryName = nameof(ExportResultOptions.GenerateSchemaSummary);
            bool hadSummary = HasSchemaSummary(root);
            Apply(root);
            if (!hadSummary && HasSchemaSummary(root)) {
                JsonNode value = root[SchemaOptions.OptionsName]![nameof(SchemaOptions.ExportResultOptions)]![summaryName]!;
                string key = $"{SchemaOptions.OptionsName}:{nameof(SchemaOptions.ExportResultOptions)}:{summaryName}";
                overlay[key] = value.GetValue<bool>().ToString();
            }
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException) {
            // ArgumentException 來自重複的屬性名稱。
            overlay.Clear();
        }

        return overlay;
    }

    // 註解與尾端逗號的接受範圍與 JSON 組態來源相同，否則含註解的舊設定檔不會被轉換。
    private static JsonNode? Parse(string settingsFile) {
        JsonDocumentOptions documentOptions = new() {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };
        return JsonNode.Parse(File.ReadAllText(settingsFile), documentOptions: documentOptions);
    }

    private static bool HasSchemaSummary(JsonObject root) {
        return root[SchemaOptions.OptionsName] is JsonObject schema
            && schema[nameof(SchemaOptions.ExportResultOptions)] is JsonObject exportResultOptions
            && exportResultOptions.ContainsKey(nameof(ExportResultOptions.GenerateSchemaSummary));
    }
}
