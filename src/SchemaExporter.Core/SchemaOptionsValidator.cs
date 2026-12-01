using System.Text.RegularExpressions;
using CloudyWing.SchemaExporter.Core.Exporting;

namespace CloudyWing.SchemaExporter.Core;

/// <summary>
/// 驗證 schema 匯出設定內容是否可供 Desktop、CLI 與 Core 共用流程使用。
/// </summary>
public static class SchemaOptionsValidator {
    /// <summary>
    /// 驗證指定的 schema 匯出設定。
    /// </summary>
    /// <param name="options">要驗證的 schema 匯出設定。</param>
    public static void Validate(SchemaOptions options) {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.ExportPath)) {
            throw new ExportValidationException("Schema.ExportPath 不可為空白。");
        }

        ValidateTimestampFormat(options.ExportResultOptions);
        ValidateDiffSourceSnapshotPath(options.ExportResultOptions);
        ValidateConnections(options.Connections);
        ValidateProfiles(options.ExportProfiles);
        ValidateConnectionProfileReferences(options.Connections, options.ExportProfiles);
        ValidateRedaction(options.Redaction);
        ValidateExcelStyle(options.ExcelStyle);
    }

    /// <summary>
    /// 驗證 Excel 樣式設定：字型名稱不可空白、字級須介於 1 到 409、顏色須為 <c>#RRGGBB</c> 或留空；隔行底色與隔行字色只在啟用隔行底色時驗證。
    /// </summary>
    /// <param name="excelStyle">要驗證的 Excel 樣式設定。</param>
    /// <exception cref="ExportValidationException">任一項設定無效；一次只回報第一個錯誤。</exception>
    public static void ValidateExcelStyle(ExcelStyleOptions excelStyle) {
        if (excelStyle is null) {
            throw new ExportValidationException("Schema.ExcelStyle 不可為 null。");
        }

        if (string.IsNullOrWhiteSpace(excelStyle.FontName)) {
            throw new ExportValidationException("Schema.ExcelStyle.FontName 不可為空白。");
        }

        if (excelStyle.FontSize is < 1 or > 409) {
            throw new ExportValidationException($"Schema.ExcelStyle.FontSize 必須介於 1 到 409：{excelStyle.FontSize}");
        }

        ValidateColor(excelStyle.HeaderBackgroundColor, nameof(ExcelStyleOptions.HeaderBackgroundColor));
        ValidateColor(excelStyle.HeaderFontColor, nameof(ExcelStyleOptions.HeaderFontColor));
        ValidateColor(excelStyle.LabelBackgroundColor, nameof(ExcelStyleOptions.LabelBackgroundColor));
        ValidateColor(excelStyle.LabelFontColor, nameof(ExcelStyleOptions.LabelFontColor));
        if (excelStyle.ZebraEnabled) {
            ValidateColor(excelStyle.ZebraBackgroundColor, nameof(ExcelStyleOptions.ZebraBackgroundColor));
            ValidateColor(excelStyle.ZebraFontColor, nameof(ExcelStyleOptions.ZebraFontColor));
        }

        ValidateColor(excelStyle.PrimaryKeyBackgroundColor, nameof(ExcelStyleOptions.PrimaryKeyBackgroundColor));
        ValidateColor(excelStyle.PrimaryKeyFontColor, nameof(ExcelStyleOptions.PrimaryKeyFontColor));
    }

    private static void ValidateColor(string? value, string propertyName) {
        if (!ExcelStyleOptions.IsValidColor(value)) {
            throw new ExportValidationException(
                $"Schema.ExcelStyle.{propertyName} 必須是 #RRGGBB 格式的色碼，或留空表示無色：{value}"
            );
        }
    }

    private static void ValidateTimestampFormat(ExportResultOptions resultOptions) {
        ArgumentNullException.ThrowIfNull(resultOptions);

        if (!resultOptions.UseTimestamp) {
            return;
        }

        if (string.IsNullOrWhiteSpace(resultOptions.TimestampFormat)) {
            throw new ExportValidationException("Schema.ExportResultOptions.TimestampFormat 不可為空白。");
        }

        try {
            _ = DateTimeOffset.Now.ToString(resultOptions.TimestampFormat);
        } catch (FormatException ex) {
            throw new ExportValidationException($"Schema.ExportResultOptions.TimestampFormat 無效：{resultOptions.TimestampFormat}", ex);
        }
    }

    private static void ValidateDiffSourceSnapshotPath(ExportResultOptions resultOptions) {
        if (string.IsNullOrWhiteSpace(resultOptions.DiffSourceSnapshotPath)) {
            return;
        }

        string trimmedPath = resultOptions.DiffSourceSnapshotPath.Trim();
        if (!Path.IsPathFullyQualified(trimmedPath)) {
            throw new ExportValidationException($"Schema.ExportResultOptions.DiffSourceSnapshotPath 必須使用絕對路徑：{trimmedPath}");
        }
    }

    private static void ValidateConnections(IReadOnlyList<SchemaConnection> connections) {
        HashSet<string> connectionNames = new(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < connections.Count; index++) {
            SchemaConnection connection = connections[index];
            string path = $"Schema.Connections[{index}]";

            if (string.IsNullOrWhiteSpace(connection.Name)) {
                throw new ExportValidationException($"{path}.Name 不可為空白。");
            }

            if (string.IsNullOrWhiteSpace(connection.ConnectionString)) {
                throw new ExportValidationException($"{path}.ConnectionString 不可為空白。");
            }

            if (!connectionNames.Add(connection.Name.Trim())) {
                throw new ExportValidationException($"連線名稱不可重複：{connection.Name}");
            }
        }
    }

    private static void ValidateProfiles(IReadOnlyList<ExportProfile> profiles) {
        HashSet<string> profileNames = new(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < profiles.Count; index++) {
            ExportProfile profile = profiles[index];
            string path = $"Schema.ExportProfiles[{index}]";

            if (string.IsNullOrWhiteSpace(profile.Name)) {
                throw new ExportValidationException($"{path}.Name 不可為空白。");
            }

            if (!profileNames.Add(profile.Name.Trim())) {
                throw new ExportValidationException($"匯出設定檔名稱不可重複：{profile.Name}");
            }
        }
    }

    private static void ValidateConnectionProfileReferences(
        IReadOnlyList<SchemaConnection> connections,
        IReadOnlyList<ExportProfile> profiles
    ) {
        HashSet<string> profileNames = profiles
            .Select(x => x.Name.Trim())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index < connections.Count; index++) {
            SchemaConnection connection = connections[index];
            if (string.IsNullOrWhiteSpace(connection.ExportProfileName)) {
                continue;
            }

            if (!profileNames.Contains(connection.ExportProfileName.Trim())) {
                throw new ExportValidationException(
                    $"Schema.Connections[{index}].ExportProfileName 指定的匯出設定檔不存在：{connection.ExportProfileName}"
                );
            }
        }
    }

    private static void ValidateRedaction(SchemaRedactionOptions redaction) {
        ArgumentNullException.ThrowIfNull(redaction);

        if (!redaction.Enabled) {
            return;
        }

        if (string.IsNullOrWhiteSpace(redaction.ReplacementText)) {
            throw new ExportValidationException("Schema.Redaction.ReplacementText 不可為空白。");
        }

        ValidateRegexPatterns(redaction.SensitiveNamePatterns, "Schema.Redaction.SensitiveNamePatterns");
        ValidateRegexPatterns(redaction.SensitiveTextPatterns, "Schema.Redaction.SensitiveTextPatterns");
    }

    private static void ValidateRegexPatterns(IReadOnlyList<string>? patterns, string path) {
        if (patterns is null) {
            throw new ExportValidationException($"{path} 不可為 null。");
        }

        for (int index = 0; index < patterns.Count; index++) {
            string? pattern = patterns[index];
            if (string.IsNullOrWhiteSpace(pattern)) {
                continue;
            }

            try {
                _ = new Regex(
                    pattern.Trim(),
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                    TimeSpan.FromMilliseconds(250)
                );
            } catch (ArgumentException ex) {
                throw new ExportValidationException($"{path}[{index}] 不是有效的規則運算式：{pattern}", ex);
            }
        }
    }
}
