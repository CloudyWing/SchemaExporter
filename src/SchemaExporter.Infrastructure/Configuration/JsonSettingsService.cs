using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CloudyWing.DesktopKit.Core;
using CloudyWing.SchemaExporter.Core;
using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Infrastructure.Migration;

namespace CloudyWing.SchemaExporter.Infrastructure.Configuration;

/// <summary>
/// 以 JSON 格式（appsettings.json）實作 <see cref="ISettingsService"/> 的設定存取服務。
/// </summary>
public sealed class JsonSettingsService : ISettingsService {
    private static readonly JsonSerializerOptions SerializerOptions = new() {
        PropertyNamingPolicy = null,
        WriteIndented = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    internal const string SettingsVersionName = "SettingsVersion";
    private const string SettingsFileName = "appsettings.json";
    private const string BackupFileName = "appsettings.backup.json";
    private const long CurrentSettingsVersion = 1;
    private const int MaxSaveAttempts = 3;

    private readonly AtomicFileStore store;
    private readonly string appsettingsPath;

    /// <summary>
    /// 初始化 <see cref="JsonSettingsService"/> 類別的新執行個體，並設定 appsettings.json 與備份檔案路徑。
    /// </summary>
    public JsonSettingsService()
        : this(AppPaths.UserConfigDirectory) {
    }

    /// <summary>
    /// 初始化 <see cref="JsonSettingsService"/> 類別的新執行個體，設定檔與備份檔案位於指定目錄。
    /// </summary>
    /// <param name="userConfigDirectory">使用者設定目錄。</param>
    public JsonSettingsService(string userConfigDirectory) {
        ArgumentException.ThrowIfNullOrWhiteSpace(userConfigDirectory);
        store = new AtomicFileStore(userConfigDirectory);
        appsettingsPath = AppPaths.GetUserConfigFile(userConfigDirectory);
    }

    // 只供測試在讀取與寫入之間模擬其他程式改動設定檔。
    internal Action? BeforeWrite { get; init; }

    /// <inheritdoc/>
    public async Task<SchemaOptions> LoadAsync() {
        SchemaOptions options = await ReadAsync().ConfigureAwait(false);
        await ValidateAsync(options).ConfigureAwait(false);
        return options;
    }

    /// <inheritdoc/>
    public async Task<SchemaOptions> ReadAsync() {
        (JsonObject root, _) = await ReadRootObjectAsync().ConfigureAwait(false);
        return ReadSchemaOptions(root);
    }

    /// <inheritdoc/>
    public async Task<SchemaOptions> UpdateAsync(Func<SchemaOptions, SchemaOptions> update) {
        ArgumentNullException.ThrowIfNull(update);

        for (int attempt = 0; attempt < MaxSaveAttempts; attempt++) {
            (JsonObject root, string? sha256) = await ReadRootObjectAsync().ConfigureAwait(false);
            // 傳給呼叫端的內容與寫入條件的雜湊來自同一次讀取，期間的外部改動會使寫入衝突。
            SchemaOptions options = update(ReadSchemaOptions(root))
                ?? throw new InvalidOperationException("沒有可儲存的 Schema 設定。");
            await ValidateAsync(options).ConfigureAwait(false);
            root[SchemaOptions.OptionsName] = JsonSerializer.SerializeToNode(options, SerializerOptions)
                ?? throw new InvalidOperationException("無法序列化 Schema 設定。");
            root[SettingsVersionName] = Math.Max(ReadSettingsVersion(root), CurrentSettingsVersion);

            string json = root.ToJsonString(SerializerOptions) + Environment.NewLine;
            BeforeWrite?.Invoke();
            AtomicWriteOptions writeOptions = new() {
                ExpectedSha256 = sha256,
                BackupRelativePath = BackupFileName
            };
            AtomicWriteResult result = await store
                .WriteAsync(SettingsFileName, new UTF8Encoding(false).GetBytes(json), writeOptions)
                .ConfigureAwait(false);

            if (result.Status == AtomicWriteStatus.Saved) {
                return options;
            }

            if (result.Status == AtomicWriteStatus.ValidationFailed) {
                throw new InvalidOperationException("無法序列化 Schema 設定。");
            }

            if (result.Sha256 is null) {
                throw new FileNotFoundException("找不到 appsettings.json。", appsettingsPath);
            }
        }

        throw new IOException("設定檔正被其他程式修改，請稍後再試一次。");
    }

    /// <inheritdoc/>
    public Task<bool> ValidateAsync(SchemaOptions options) {
        SchemaOptionsValidator.Validate(options);
        return Task.FromResult(true);
    }

    private async Task<(JsonObject Root, string? Sha256)> ReadRootObjectAsync() {
        FileReadResult file = await store.ReadAsync(SettingsFileName).ConfigureAwait(false);
        if (!file.Exists) {
            throw new FileNotFoundException("找不到 appsettings.json。", appsettingsPath);
        }

        JsonObject root = JsonNode.Parse(ToUtf8(file.Content)) as JsonObject
            ?? throw new InvalidOperationException("appsettings.json 格式無效，根節點必須為 JSON 物件。");
        return (root, file.Sha256);
    }

    private static SchemaOptions ReadSchemaOptions(JsonObject root) {
        // 舊版本欄位的轉換見 Migration 資料夾。
        LegacySettingsMigration.Apply(root);
        JsonNode? schemaNode = root[SchemaOptions.OptionsName]
            ?? throw new InvalidOperationException("appsettings.json 缺少 Schema 設定區段。");
        ApplyCompatibilityDefaults(schemaNode);

        return schemaNode.Deserialize<SchemaOptions>(SerializerOptions)
            ?? throw new InvalidOperationException("無法讀取 Schema 設定區段。");
    }

    // 使用者可能以文字編輯器把設定檔另存為 UTF-16，依 BOM 辨識後轉為剖析器接受的 UTF-8。
    private static ReadOnlySpan<byte> ToUtf8(ReadOnlySpan<byte> content) {
        if (content.StartsWith(Encoding.UTF8.Preamble)) {
            return content[Encoding.UTF8.Preamble.Length..];
        }

        foreach (Encoding utf16 in (Encoding[])[Encoding.Unicode, Encoding.BigEndianUnicode]) {
            if (content.StartsWith(utf16.Preamble)) {
                return Encoding.UTF8.GetBytes(utf16.GetString(content[utf16.Preamble.Length..]));
            }
        }

        return content;
    }

    private static long ReadSettingsVersion(JsonObject root) {
        return root[SettingsVersionName] is JsonValue value && value.TryGetValue(out long version) ? version : 0;
    }

    // 明設為 null 的區段視同未設定：移除後由 SchemaOptions 建構式提供預設值。
    private static void ApplyCompatibilityDefaults(JsonNode schemaNode) {
        if (schemaNode is not JsonObject schema) {
            return;
        }

        string[] sectionNames = [
            nameof(SchemaOptions.Connections),
            nameof(SchemaOptions.ExportProfiles),
            nameof(SchemaOptions.ExportResultOptions),
            nameof(SchemaOptions.Redaction),
            nameof(SchemaOptions.ExcelStyle)
        ];
        foreach (string name in sectionNames) {
            if (schema[name] is null) {
                schema.Remove(name);
            }
        }
    }
}
