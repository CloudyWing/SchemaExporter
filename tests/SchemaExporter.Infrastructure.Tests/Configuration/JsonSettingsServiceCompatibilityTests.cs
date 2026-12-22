using System.Text.Json.Nodes;
using CloudyWing.SchemaExporter.Core;
using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Infrastructure.Configuration;

namespace CloudyWing.SchemaExporter.Infrastructure.Tests.Configuration;

[TestFixture]
[NonParallelizable]
public sealed class JsonSettingsServiceCompatibilityTests {
    [Test]
    public async Task LoadAsync_WhenLegacySettingsOmitR4Fields_LoadsSuccessfully() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateLegacyAppSettingsJson());
        JsonSettingsService sut = new();

        SchemaOptions result = await sut.LoadAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(result.Connections.Select(x => x.Name), Is.EqualTo(new[] { "Primary" }));
            Assert.That(result.ExportProfiles.Select(x => x.Name), Is.EqualTo(new[] { "Default" }));
            Assert.That(result.ExportPath, Is.EqualTo(@"C:\Legacy\Exports"));
            Assert.That(result.ExportResultOptions.GenerateSchemaSummary, Is.False);
            Assert.That(result.ExportResultOptions.GenerateSchemaSnapshot, Is.True);
        }
    }

    [Test]
    public async Task ReadAsync_WhenSettingsFailValidation_ReturnsOptionsWhileLoadAsyncThrows() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, """
            {
              "Schema": {
                "ExportPath": "C:\\Exports",
                "Connections": [
                  { "Name": "Dup", "DatabaseType": "SqlServer", "ConnectionString": "Server=a;" },
                  { "Name": "dup", "DatabaseType": "SqlServer", "ConnectionString": "Server=b;" }
                ]
              }
            }
            """);
        JsonSettingsService sut = new();

        SchemaOptions result = await sut.ReadAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(result.Connections, Has.Count.EqualTo(2));
            Assert.ThrowsAsync<ExportValidationException>(async () => await sut.LoadAsync());
        }
    }

    [Test]
    public async Task SaveAsync_WhenUserConfigExists_WritesToLocalAppDataWithoutChangingInstallTemplate() {
        using AppSettingsTestScope scope = new();
        string installTemplateJson = CreateLegacyAppSettingsJson();
        await File.WriteAllTextAsync(scope.InstallConfigPath, installTemplateJson);
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateLegacyAppSettingsJson());

        JsonSettingsService settingsService = new();
        SchemaOptions options = await settingsService.LoadAsync();
        options.ExportPath = @"C:\User\Exports";

        await settingsService.SaveAsync(options);

        SchemaOptions reloadedOptions = await settingsService.LoadAsync();
        string installTemplateAfterSave = await File.ReadAllTextAsync(scope.InstallConfigPath);
        using (Assert.EnterMultipleScope()) {
            Assert.That(reloadedOptions.ExportPath, Is.EqualTo(@"C:\User\Exports"));
            Assert.That(File.Exists(scope.UserConfigPath), Is.True);
            Assert.That(installTemplateAfterSave, Is.EqualTo(installTemplateJson));
        }
    }

    [Test]
    public async Task LoadAsync_WhenLegacyGenerateAiContextIsTrue_MapsToSchemaSummary() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateLegacyAiContextAppSettingsJson());

        JsonSettingsService settingsService = new();

        SchemaOptions options = await settingsService.LoadAsync();

        Assert.That(options.ExportResultOptions.GenerateSchemaSummary, Is.True);
    }

    [Test]
    public async Task LoadAsync_WhenLegacySettingsOmitRedaction_UsesRedactionDefaults() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateLegacyAppSettingsJson());

        JsonSettingsService settingsService = new();

        SchemaOptions options = await settingsService.LoadAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(options.Redaction.Enabled, Is.False);
            Assert.That(options.Redaction.ReplacementText, Is.EqualTo("[REDACTED]"));
            Assert.That(options.Redaction.SensitiveNamePatterns, Contains.Item("password"));
            Assert.That(options.Redaction.SensitiveTextPatterns, Is.Empty);
        }
    }

    [Test]
    public async Task LoadAsync_WhenExcelStyleSectionIsMissing_UsesDefaultStyle() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateLegacyAppSettingsJson());
        JsonSettingsService sut = new();

        SchemaOptions readResult = await sut.ReadAsync();
        SchemaOptions loadResult = await sut.LoadAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(readResult.ExcelStyle.HeaderBackgroundColor, Is.EqualTo("#C00000"));
            Assert.That(loadResult.ExcelStyle.HeaderBackgroundColor, Is.EqualTo("#C00000"));
            Assert.That(loadResult.ExcelStyle.FontName, Is.EqualTo("微軟正黑體"));
        }
    }

    [Test]
    public async Task LoadAsync_WhenExcelStyleHasPartialProperties_KeepsDefaultsForOthers() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateAppSettingsJson("""{ "FontSize": 12 }"""));
        JsonSettingsService sut = new();

        SchemaOptions result = await sut.LoadAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(result.ExcelStyle.FontSize, Is.EqualTo(12));
            Assert.That(result.ExcelStyle.FontName, Is.EqualTo("微軟正黑體"));
            Assert.That(result.ExcelStyle.HeaderBackgroundColor, Is.EqualTo("#C00000"));
        }
    }

    [Test]
    public async Task LoadAsync_WhenColorIsExplicitNull_KeepsNullInsteadOfDefault() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(
            scope.UserConfigPath,
            CreateAppSettingsJson("""{ "HeaderBackgroundColor": null }""")
        );
        JsonSettingsService sut = new();

        SchemaOptions result = await sut.LoadAsync();

        Assert.That(result.ExcelStyle.HeaderBackgroundColor, Is.Null);
    }

    [Test]
    public async Task LoadAsync_WhenExcelStyleIsNull_UsesDefaultStyle() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateAppSettingsJson("null"));
        JsonSettingsService sut = new();

        SchemaOptions result = await sut.LoadAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(result.ExcelStyle, Is.Not.Null);
            Assert.That(result.ExcelStyle.HeaderBackgroundColor, Is.EqualTo("#C00000"));
            Assert.That(result.ExcelStyle.FontSize, Is.EqualTo(11));
        }
    }

    [Test]
    public async Task LoadAsync_WhenUserConfigIsCreatedFromInstallTemplateWithoutExcelStyle_UsesDefaultFontSize() {
        using AppSettingsTestScope scope = new();
        await File.WriteAllTextAsync(scope.InstallConfigPath, CreateLegacyAppSettingsJson());
        AppPaths.EnsureUserConfigExists();
        JsonSettingsService sut = new();

        SchemaOptions result = await sut.LoadAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(File.Exists(scope.UserConfigPath), Is.True);
            Assert.That(result.ExcelStyle.FontSize, Is.EqualTo(11));
        }
    }

    [Test]
    public async Task LoadAsync_WhenExcelStyleOmitsFontSize_UsesDefaultFontSize() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateAppSettingsJson("""{ "FontName": "Arial" }"""));
        JsonSettingsService sut = new();

        SchemaOptions result = await sut.LoadAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(result.ExcelStyle.FontName, Is.EqualTo("Arial"));
            Assert.That(result.ExcelStyle.FontSize, Is.EqualTo(11));
        }
    }

    [Test]
    public async Task LoadAsync_WhenExcelStyleHasFontSizeTen_KeepsStoredFontSize() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateAppSettingsJson("""{ "FontSize": 10 }"""));
        JsonSettingsService sut = new();

        SchemaOptions result = await sut.LoadAsync();

        Assert.That(result.ExcelStyle.FontSize, Is.EqualTo(10));
    }

    [Test]
    public async Task SaveAsync_WhenExcelStyleIsCustomized_RoundTripsEveryProperty() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateLegacyAppSettingsJson());
        JsonSettingsService sut = new();
        SchemaOptions options = await sut.ReadAsync();
        options.ExcelStyle = new ExcelStyleOptions {
            FontName = "Arial",
            FontSize = 12,
            BorderEnabled = false,
            FreezeHeader = false,
            AutoFilter = false,
            HeaderBackgroundColor = "#1F4E79",
            HeaderFontColor = "#FFFFFF",
            HeaderBold = false,
            LabelBackgroundColor = "#FCE4D6",
            LabelFontColor = "#C00000",
            LabelBold = false,
            ZebraEnabled = true,
            ZebraBackgroundColor = "#FCE4D6",
            ZebraFontColor = "#111111",
            PrimaryKeyBackgroundColor = "#F4B183",
            PrimaryKeyFontColor = "#222222",
            PrimaryKeyBold = true
        };

        await sut.SaveAsync(options);

        SchemaOptions result = await sut.ReadAsync();
        JsonNode? root = JsonNode.Parse(await File.ReadAllTextAsync(scope.UserConfigPath));
        using (Assert.EnterMultipleScope()) {
            Assert.That(root?["Schema"]?["ExcelStyle"], Is.Not.Null);
            Assert.That(result.ExcelStyle.FontName, Is.EqualTo("Arial"));
            Assert.That(result.ExcelStyle.FontSize, Is.EqualTo(12));
            Assert.That(result.ExcelStyle.BorderEnabled, Is.False);
            Assert.That(result.ExcelStyle.FreezeHeader, Is.False);
            Assert.That(result.ExcelStyle.AutoFilter, Is.False);
            Assert.That(result.ExcelStyle.HeaderBackgroundColor, Is.EqualTo("#1F4E79"));
            Assert.That(result.ExcelStyle.HeaderFontColor, Is.EqualTo("#FFFFFF"));
            Assert.That(result.ExcelStyle.HeaderBold, Is.False);
            Assert.That(result.ExcelStyle.LabelBackgroundColor, Is.EqualTo("#FCE4D6"));
            Assert.That(result.ExcelStyle.LabelFontColor, Is.EqualTo("#C00000"));
            Assert.That(result.ExcelStyle.LabelBold, Is.False);
            Assert.That(result.ExcelStyle.ZebraEnabled, Is.True);
            Assert.That(result.ExcelStyle.ZebraBackgroundColor, Is.EqualTo("#FCE4D6"));
            Assert.That(result.ExcelStyle.ZebraFontColor, Is.EqualTo("#111111"));
            Assert.That(result.ExcelStyle.PrimaryKeyBackgroundColor, Is.EqualTo("#F4B183"));
            Assert.That(result.ExcelStyle.PrimaryKeyFontColor, Is.EqualTo("#222222"));
            Assert.That(result.ExcelStyle.PrimaryKeyBold, Is.True);
        }
    }

    [Test]
    public async Task LoadAsync_WhenExcelStyleColorIsInvalid_ThrowsWhileReadAsyncDoesNot() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(
            scope.UserConfigPath,
            CreateAppSettingsJson("""{ "HeaderBackgroundColor": "red" }""")
        );
        JsonSettingsService sut = new();

        SchemaOptions readResult = await sut.ReadAsync();
        ExportValidationException? exception = Assert.ThrowsAsync<ExportValidationException>(
            async () => await sut.LoadAsync()
        );

        using (Assert.EnterMultipleScope()) {
            Assert.That(readResult.ExcelStyle.HeaderBackgroundColor, Is.EqualTo("red"));
            Assert.That(exception?.Message, Does.Contain("Schema.ExcelStyle.HeaderBackgroundColor"));
        }
    }

    [Test]
    public async Task SaveAsync_WhenExcelStyleColorIsInvalid_ThrowsAndLeavesFileUnchanged() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateLegacyAppSettingsJson());
        byte[] before = await File.ReadAllBytesAsync(scope.UserConfigPath);
        JsonSettingsService sut = new();
        SchemaOptions options = await sut.ReadAsync();
        options.ExcelStyle.HeaderBackgroundColor = "red";

        Assert.ThrowsAsync<ExportValidationException>(async () => await sut.SaveAsync(options));

        byte[] after = await File.ReadAllBytesAsync(scope.UserConfigPath);
        Assert.That(after, Is.EqualTo(before));
    }

    private static string CreateAppSettingsJson(string excelStyleJson) {
        JsonNode root = JsonNode.Parse(CreateLegacyAppSettingsJson())!;
        root["Schema"]!["ExcelStyle"] = JsonNode.Parse(excelStyleJson);
        return root.ToJsonString();
    }

    private static string CreateLegacyAppSettingsJson() {
        return """
            {
              "Schema": {
                "ExportPath": "C:\\Legacy\\Exports",
                "Connections": [
                  {
                    "Name": "Primary",
                    "DatabaseType": "SqlServer",
                    "ConnectionString": "Server=Primary;Database=SchemaExporter;",
                    "ExportProfileName": "Default"
                  }
                ],
                "ExportProfiles": [
                  {
                    "Name": "Default",
                    "IncludeSchemas": [],
                    "ExcludeSchemas": [],
                    "IncludeObjects": [],
                    "ExcludeObjects": [],
                    "IncludeViews": true
                  }
                ],
                "ExportResultOptions": {
                  "UseTimestamp": true,
                  "TimestampFormat": "yyyyMMdd",
                  "OverwriteStrategy": "Overwrite",
                  "OpenOutputFolder": false,
                  "GenerateManifest": true,
                  "GenerateJsonSidecar": false,
                  "GenerateMarkdownSidecar": true,
                  "GenerateSchemaSnapshot": true,
                  "DiffSourceSnapshotPath": null
                }
              }
            }
            """;
    }

    private static string CreateLegacyAiContextAppSettingsJson() {
        return """
            {
              "Schema": {
                "ExportPath": "C:\\Legacy\\Exports",
                "Connections": [
                  {
                    "Name": "Primary",
                    "DatabaseType": "SqlServer",
                    "ConnectionString": "Server=Primary;Database=SchemaExporter;",
                    "ExportProfileName": "Default"
                  }
                ],
                "ExportProfiles": [
                  {
                    "Name": "Default",
                    "IncludeSchemas": [],
                    "ExcludeSchemas": [],
                    "IncludeObjects": [],
                    "ExcludeObjects": [],
                    "IncludeViews": true
                  }
                ],
                "ExportResultOptions": {
                  "UseTimestamp": true,
                  "TimestampFormat": "yyyyMMdd",
                  "OverwriteStrategy": "Overwrite",
                  "OpenOutputFolder": false,
                  "GenerateManifest": true,
                  "GenerateJsonSidecar": false,
                  "GenerateMarkdownSidecar": true,
                  "GenerateAiContext": true,
                  "GenerateSchemaSnapshot": true,
                  "DiffSourceSnapshotPath": null
                }
              }
            }
            """;
    }

}
