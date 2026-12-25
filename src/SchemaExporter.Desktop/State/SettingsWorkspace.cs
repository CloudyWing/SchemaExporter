using System.IO;
using System.Text.Json;
using CloudyWing.SchemaExporter.Core;
using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Desktop.Models;
using CloudyWing.SchemaExporter.Infrastructure.Configuration;
using CloudyWing.SchemaExporter.Infrastructure.Security;

namespace CloudyWing.SchemaExporter.Desktop.State;

/// <summary>
/// 保存設定頁的編輯狀態，負責連線、匯出設定檔、Redaction 規則與 Excel 樣式的讀取、編輯與儲存。
/// </summary>
internal sealed class SettingsWorkspace {
    private readonly ISettingsService settingsService;
    private readonly IConnectionStringProtector protector;

    /// <summary>
    /// 本頁寫入的區段在載入或上次儲存時的內容，儲存時用來判斷設定檔是否被其他程式改過。
    /// </summary>
    private string loadedSections = "";

    /// <summary>
    /// 載入或上次儲存時的編輯內容，用來判斷是否有未儲存的修改。含明文連線字串，只保存在記憶體。
    /// </summary>
    private string savedSnapshot = "";

    /// <summary>
    /// 初始化 <see cref="SettingsWorkspace"/> 類別的新執行個體。
    /// </summary>
    /// <param name="settingsService">設定檔存取服務。</param>
    /// <param name="protector">加密與解密連線字串的加密器。</param>
    public SettingsWorkspace(ISettingsService settingsService, IConnectionStringProtector protector) {
        ArgumentNullException.ThrowIfNull(settingsService);
        ArgumentNullException.ThrowIfNull(protector);

        this.settingsService = settingsService;
        this.protector = protector;
    }

    /// <summary>
    /// 取得可供編輯的連線設定。
    /// </summary>
    public List<EditableConnection> Connections { get; } = [];

    /// <summary>
    /// 取得可供編輯的匯出設定檔。
    /// </summary>
    public List<EditableExportProfile> Profiles { get; } = [];

    /// <summary>
    /// 取得系統支援的資料庫類型。
    /// </summary>
    public IReadOnlyList<DatabaseType> DatabaseTypes { get; } = Enum.GetValues<DatabaseType>();

    /// <summary>
    /// 取得或設定目前選取的連線設定。
    /// </summary>
    public EditableConnection? SelectedConnection { get; set; }

    /// <summary>
    /// 取得或設定目前選取的匯出設定檔。
    /// </summary>
    public EditableExportProfile? SelectedProfile { get; set; }

    /// <summary>
    /// 取得或設定一個值，用以指出是否在匯出前遮罩敏感 metadata。
    /// </summary>
    public bool RedactionEnabled { get; set; }

    /// <summary>
    /// 取得或設定遮罩後的替代文字。
    /// </summary>
    public string RedactionReplacementText { get; set; } = "[REDACTED]";

    /// <summary>
    /// 取得或設定敏感名稱 pattern，每行一筆。
    /// </summary>
    public string SensitiveNamePatternsText { get; set; } = "";

    /// <summary>
    /// 取得或設定敏感內容 pattern，每行一筆。
    /// </summary>
    public string SensitiveTextPatternsText { get; set; } = "";

    /// <summary>
    /// 取得目前編輯中的 Excel 樣式；載入時為設定檔內容的複本，修改不會影響設定檔，直到儲存為止。
    /// </summary>
    public ExcelStyleOptions ExcelStyle { get; private set; } = new();

    /// <summary>
    /// 取得最近一次載入或儲存失敗的訊息；<see langword="null"/> 表示沒有錯誤。
    /// </summary>
    public string? ErrorMessage { get; private set; }

    /// <summary>
    /// 取得一個值，用以指出設定是否已成功載入，可以編輯與儲存。
    /// </summary>
    public bool IsLoaded { get; private set; }

    /// <summary>
    /// 取得一個值，用以指出編輯中的內容是否與載入或上次儲存時不同。尚未成功載入時為 <see langword="false"/>。
    /// </summary>
    public bool HasUnsavedChanges => IsLoaded && !string.Equals(CreateSnapshot(), savedSnapshot, StringComparison.Ordinal);

    /// <summary>
    /// 從設定檔載入設定，捨棄尚未儲存的編輯。不驗證內容，驗證在儲存時進行。
    /// </summary>
    /// <returns>代表非同步作業的工作。</returns>
    public async Task LoadAsync() {
        SchemaOptions options;
        try {
            // 不在載入時驗證，設定檔內容不合規則時仍可在此頁修正後儲存。
            options = await settingsService.ReadAsync();
        } catch (Exception ex) when (SettingsErrors.IsRecoverable(ex)) {
            IsLoaded = false;
            ErrorMessage = $"無法載入設定：{ex.Message}";
            return;
        }

        Connections.Clear();
        Connections.AddRange(options.Connections.Select(x => EditableConnection.FromSchemaConnection(x, protector)));
        Profiles.Clear();
        Profiles.AddRange(options.ExportProfiles.Select(EditableExportProfile.FromExportProfile));
        SelectedConnection = Connections.FirstOrDefault();
        SelectedProfile = Profiles.FirstOrDefault();

        SchemaRedactionOptions redaction = options.Redaction;
        RedactionEnabled = redaction.Enabled;
        RedactionReplacementText = redaction.ReplacementText;
        SensitiveNamePatternsText = MultilineText.Join(redaction.SensitiveNamePatterns);
        SensitiveTextPatternsText = MultilineText.Join(redaction.SensitiveTextPatterns);
        ExcelStyle = options.ExcelStyle.Clone();
        loadedSections = SerializeOwnedSections(options);

        ErrorMessage = null;
        IsLoaded = true;
        savedSnapshot = CreateSnapshot();
    }

    /// <summary>
    /// 把指定內建樣式的顏色、粗體與隔行開關填入目前編輯中的 Excel 樣式。不改動字型、字級、框線、凍結與篩選，也不儲存。
    /// </summary>
    /// <param name="kind">內建樣式種類。</param>
    public void ApplyExcelStylePreset(ExcelStylePresetKind kind) {
        ExcelStylePresets.Apply(ExcelStyle, kind);
    }

    /// <summary>
    /// 驗證並儲存連線、設定檔、Redaction 規則與 Excel 樣式。匯出資料夾、輸出選項與上次選取項目以設定檔最新內容為準。
    /// </summary>
    /// <remarks>
    /// 上述四個區段在載入後被其他程式改過時不寫入，保留編輯中的內容。
    /// </remarks>
    /// <returns>儲存成功時回傳 <see langword="true"/>；驗證或寫入失敗時回傳 <see langword="false"/>，原因見 <see cref="ErrorMessage"/>。</returns>
    public async Task<bool> SaveAsync() {
        if (!IsLoaded) {
            return false;
        }

        // 寫入期間畫面仍可能被編輯，比對基準取自開始儲存時的內容。
        string savingSnapshot = CreateSnapshot();

        // 共用驗證器的訊息以設定鍵名指出欄位，供命令列使用者對照設定檔；設定頁改用欄位的提示文字。
        ExcelStyleOptions excelStyle = BuildExcelStyleOptions();
        string? excelStyleError = FindExcelStyleError(excelStyle);
        if (excelStyleError is not null) {
            ErrorMessage = excelStyleError;
            return false;
        }

        try {
            // 頁面內容在委派外建立一次：委派可能重複執行，加密每次產生不同的密文。
            SchemaConnection[] connections = [.. Connections.Select(x => x.ToSchemaConnection(protector))];
            ExportProfile[] profiles = [.. Profiles.Select(x => x.ToExportProfile())];
            SchemaRedactionOptions redaction = BuildRedactionOptions();
            string expectedSections = loadedSections;

            SchemaOptions saved = await settingsService.UpdateAsync(latest => {
                if (!string.Equals(SerializeOwnedSections(latest), expectedSections, StringComparison.Ordinal)) {
                    throw new SettingsChangedException();
                }

                return new SchemaOptions {
                    ExportPath = latest.ExportPath,
                    Connections = connections,
                    ExportProfiles = profiles,
                    ExportResultOptions = latest.ExportResultOptions,
                    Redaction = redaction,
                    ExcelStyle = excelStyle,
                    LastSelectedConnectionName = latest.LastSelectedConnectionName,
                    LastSelectedProfileName = latest.LastSelectedProfileName
                };
            });

            loadedSections = SerializeOwnedSections(saved);
            savedSnapshot = savingSnapshot;
            ErrorMessage = null;
            return true;
        } catch (SettingsChangedException) {
            ErrorMessage = "設定檔在開啟此頁後已被修改，為避免覆蓋該修改，這次沒有儲存。"
                + "請按「取消」後重新開啟設定頁，再修改一次。";
            return false;
        } catch (PlatformNotSupportedException ex) {
            ErrorMessage = $"無法加密連線字串：{ex.Message}";
            return false;
        } catch (Exception ex) when (SettingsErrors.IsRecoverable(ex) || ex is System.Security.Cryptography.CryptographicException) {
            ErrorMessage = ex is ExportValidationException ? ex.Message : $"無法儲存設定：{ex.Message}";
            return false;
        }
    }

    /// <summary>
    /// 新增一個具有唯一名稱的連線設定，並將其設為目前選取項目。
    /// </summary>
    public void AddConnection() {
        EditableConnection connection = new() {
            Name = CreateUniqueName("New Connection", Connections.Select(x => x.Name))
        };
        Connections.Add(connection);
        SelectedConnection = connection;
    }

    /// <summary>
    /// 移除目前選取的連線設定，並自動選取相鄰項目。
    /// </summary>
    public void RemoveSelectedConnection() {
        if (SelectedConnection is null) {
            return;
        }

        int removedIndex = Connections.IndexOf(SelectedConnection);
        Connections.Remove(SelectedConnection);
        SelectedConnection = Connections.Count == 0
            ? null
            : Connections[Math.Min(removedIndex, Connections.Count - 1)];
    }

    /// <summary>
    /// 新增一個具有唯一名稱的匯出設定檔，並將其設為目前選取項目。
    /// </summary>
    public void AddProfile() {
        EditableExportProfile profile = new() {
            Name = CreateUniqueName("New Profile", Profiles.Select(x => x.Name)),
            IncludeViews = true
        };
        Profiles.Add(profile);
        SelectedProfile = profile;
    }

    /// <summary>
    /// 移除目前選取的匯出設定檔，並清除所有連線對此設定檔的參照。
    /// </summary>
    public void RemoveSelectedProfile() {
        if (SelectedProfile is null) {
            return;
        }

        string removedProfileName = SelectedProfile.Name;
        int removedIndex = Profiles.IndexOf(SelectedProfile);
        Profiles.Remove(SelectedProfile);

        foreach (EditableConnection connection in Connections.Where(x =>
            string.Equals(x.ExportProfileName, removedProfileName, StringComparison.OrdinalIgnoreCase)
        )) {
            connection.ExportProfileName = null;
        }

        SelectedProfile = Profiles.Count == 0
            ? null
            : Profiles[Math.Min(removedIndex, Profiles.Count - 1)];
    }

    /// <summary>
    /// 變更匯出設定檔名稱，並同步更新參照舊名稱的連線。
    /// </summary>
    /// <param name="profile">要變更名稱的設定檔。</param>
    /// <param name="newName">新名稱。</param>
    public void RenameProfile(EditableExportProfile profile, string? newName) {
        ArgumentNullException.ThrowIfNull(profile);

        string previousName = profile.Name;
        string name = newName ?? "";
        if (string.Equals(previousName, name, StringComparison.Ordinal)) {
            return;
        }

        profile.Name = name;
        foreach (EditableConnection connection in Connections.Where(x =>
            string.Equals(x.ExportProfileName, previousName, StringComparison.OrdinalIgnoreCase)
        )) {
            connection.ExportProfileName = name;
        }
    }

    // 加密結果每次不同，因此比對明文與是否加密，不比對實際寫入的值。
    private string CreateSnapshot() {
        return JsonSerializer.Serialize(new {
            Connections = Connections.Select(x => new {
                Name = NormalizeText(x.Name),
                x.DatabaseType,
                ConnectionString = NormalizeText(x.ConnectionString),
                ExportProfileName = NormalizeText(x.ExportProfileName),
                x.IsEncrypted
            }),
            Profiles = Profiles.Select(x => new {
                Name = NormalizeText(x.Name),
                x.IncludeViews,
                IncludeSchemas = NormalizeText(x.IncludeSchemasText),
                ExcludeSchemas = NormalizeText(x.ExcludeSchemasText),
                IncludeObjects = NormalizeText(x.IncludeObjectsText),
                ExcludeObjects = NormalizeText(x.ExcludeObjectsText)
            }),
            RedactionEnabled,
            RedactionReplacementText = NormalizeText(RedactionReplacementText),
            SensitiveNamePatterns = NormalizeText(SensitiveNamePatternsText),
            SensitiveTextPatterns = NormalizeText(SensitiveTextPatternsText),
            ExcelStyle = BuildExcelStyleOptions()
        });
    }

    private static string NormalizeText(string? value) {
        return value?.ReplaceLineEndings("\n") ?? "";
    }

    private static string SerializeOwnedSections(SchemaOptions options) {
        return JsonSerializer.Serialize(new {
            options.Connections,
            options.ExportProfiles,
            options.Redaction,
            options.ExcelStyle
        });
    }

    private static string? FindExcelStyleError(ExcelStyleOptions style) {
        if (string.IsNullOrWhiteSpace(style.FontName)) {
            return "請輸入字型名稱。";
        }

        List<(string Label, string? Color)> colors = [
            ("標題列底色", style.HeaderBackgroundColor),
            ("標題列字色", style.HeaderFontColor),
            ("標籤格底色", style.LabelBackgroundColor),
            ("標籤格字色", style.LabelFontColor)
        ];
        if (style.ZebraEnabled) {
            colors.Add(("隔行底色", style.ZebraBackgroundColor));
            colors.Add(("隔行字色", style.ZebraFontColor));
        }

        colors.Add(("主鍵列底色", style.PrimaryKeyBackgroundColor));
        colors.Add(("主鍵列字色", style.PrimaryKeyFontColor));

        string? invalidLabel = colors.FirstOrDefault(x => !ExcelStyleOptions.IsValidColor(x.Color)).Label;
        return invalidLabel is null ? null : $"「{invalidLabel}」請輸入 #RRGGBB 色碼，或留空。";
    }

    private ExcelStyleOptions BuildExcelStyleOptions() {
        ExcelStyleOptions style = ExcelStyle.Clone();
        style.FontName = style.FontName?.Trim() ?? "";
        style.HeaderBackgroundColor = ExcelStyleOptions.NormalizeColor(style.HeaderBackgroundColor);
        style.HeaderFontColor = ExcelStyleOptions.NormalizeColor(style.HeaderFontColor);
        style.LabelBackgroundColor = ExcelStyleOptions.NormalizeColor(style.LabelBackgroundColor);
        style.LabelFontColor = ExcelStyleOptions.NormalizeColor(style.LabelFontColor);
        style.ZebraBackgroundColor = ExcelStyleOptions.NormalizeColor(style.ZebraBackgroundColor);
        style.ZebraFontColor = ExcelStyleOptions.NormalizeColor(style.ZebraFontColor);
        style.PrimaryKeyBackgroundColor = ExcelStyleOptions.NormalizeColor(style.PrimaryKeyBackgroundColor);
        style.PrimaryKeyFontColor = ExcelStyleOptions.NormalizeColor(style.PrimaryKeyFontColor);

        return style;
    }

    private SchemaRedactionOptions BuildRedactionOptions() {
        List<string> namePatterns = [];
        MultilineText.ReplaceWith(namePatterns, SensitiveNamePatternsText);
        List<string> textPatterns = [];
        MultilineText.ReplaceWith(textPatterns, SensitiveTextPatternsText);

        return new SchemaRedactionOptions {
            Enabled = RedactionEnabled,
            ReplacementText = RedactionReplacementText,
            SensitiveNamePatterns = namePatterns,
            SensitiveTextPatterns = textPatterns
        };
    }

    private static string CreateUniqueName(string prefix, IEnumerable<string> existingNames) {
        HashSet<string> usedNames = existingNames
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (usedNames.Add(prefix)) {
            return prefix;
        }

        for (int index = 1; ; index++) {
            string candidateName = $"{prefix} {index}";
            if (usedNames.Add(candidateName)) {
                return candidateName;
            }
        }
    }

    private sealed class SettingsChangedException : Exception;
}
