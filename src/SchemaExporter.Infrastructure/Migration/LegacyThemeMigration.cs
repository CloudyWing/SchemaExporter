using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CloudyWing.DesktopKit.Core;

namespace CloudyWing.SchemaExporter.Infrastructure.Migration;

/// <summary>
/// 把舊版本的主題偏好檔 <c>desktop.json</c> 轉成 <c>theme.json</c>。
/// </summary>
/// <remarks>
/// 只在 <c>theme.json</c> 不存在時讀取舊檔，舊檔保留不動，降回舊版本時仍能使用。
/// </remarks>
public static class LegacyThemeMigration {
    private const string LegacyFileName = "desktop.json";
    private const string ThemeFileName = "theme.json";
    private static readonly string[] ModeNames = ["System", "Light", "Dark"];

    /// <summary>
    /// 在指定的使用者設定目錄內轉換主題偏好。
    /// </summary>
    /// <param name="userConfigDirectory">使用者設定目錄。</param>
    /// <param name="cancellationToken">取消權杖。</param>
    /// <returns>舊檔無法讀取時的提醒；沒有提醒時為空清單。</returns>
    public static async Task<IReadOnlyList<string>> ApplyAsync(string userConfigDirectory, CancellationToken cancellationToken = default) {
        ArgumentException.ThrowIfNullOrWhiteSpace(userConfigDirectory);

        AtomicFileStore store = new(userConfigDirectory);
        FileReadResult theme = await store.ReadAsync(ThemeFileName, cancellationToken).ConfigureAwait(false);
        if (theme.Exists) {
            return [];
        }

        FileReadResult legacy = await store.ReadAsync(LegacyFileName, cancellationToken).ConfigureAwait(false);
        if (!legacy.Exists) {
            return [];
        }

        string warning = $"舊主題設定 {LegacyFileName} 無法讀取，主題改為跟隨系統。";
        JsonNode? modeNode;
        try {
            if (JsonNode.Parse(Encoding.UTF8.GetString(legacy.Content).TrimStart('\uFEFF')) is not JsonObject root) {
                return [warning];
            }

            if (!root.TryGetPropertyValue("ThemeMode", out modeNode) || modeNode is null) {
                return [];
            }
        } catch (Exception ex) when (ex is JsonException or ArgumentException) {
            return [warning];
        }

        string? modeName = ReadModeName(modeNode);
        if (modeName is null) {
            return [warning];
        }

        byte[] content = Encoding.UTF8.GetBytes(new JsonObject { ["Mode"] = modeName }.ToJsonString());
        AtomicWriteOptions options = new() { CreateOnly = true };
        await store.WriteAsync(ThemeFileName, content, options, cancellationToken).ConfigureAwait(false);
        return [];
    }

    // 舊版本以名稱寫入，讀取時不分大小寫也接受數值。
    private static string? ReadModeName(JsonNode node) {
        if (node is not JsonValue value) {
            return null;
        }

        if (value.TryGetValue(out string? name)) {
            return ModeNames.FirstOrDefault(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
        }

        return value.TryGetValue(out int index) && index >= 0 && index < ModeNames.Length
            ? ModeNames[index]
            : null;
    }
}
