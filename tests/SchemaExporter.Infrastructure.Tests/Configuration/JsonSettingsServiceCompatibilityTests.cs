using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CloudyWing.SchemaExporter.Core;
using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Infrastructure.Configuration;
using CloudyWing.SchemaExporter.Infrastructure.Migration;
using CloudyWing.SchemaExporter.Infrastructure.Security;
using Microsoft.Extensions.Configuration;

namespace CloudyWing.SchemaExporter.Infrastructure.Tests.Configuration;

[TestFixture]
[NonParallelizable]
public sealed class JsonSettingsServiceCompatibilityTests {
    [Test]
    public async Task LoadAsync_WhenLegacySettingsOmitR4Fields_LoadsSuccessfully() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateLegacyAppSettingsJson());
        JsonSettingsService sut = new(scope.UserConfigDirectory);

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
        JsonSettingsService sut = new(scope.UserConfigDirectory);

        SchemaOptions result = await sut.ReadAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(result.Connections, Has.Count.EqualTo(2));
            Assert.ThrowsAsync<ExportValidationException>(async () => await sut.LoadAsync());
        }
    }

    [Test]
    public async Task UpdateAsync_WhenUserConfigExists_WritesToLocalAppDataWithoutChangingInstallTemplate() {
        using AppSettingsTestScope scope = new();
        string installTemplateJson = CreateLegacyAppSettingsJson();
        await File.WriteAllTextAsync(scope.InstallConfigPath, installTemplateJson);
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateLegacyAppSettingsJson());

        JsonSettingsService settingsService = new(scope.UserConfigDirectory);
        SchemaOptions options = await settingsService.LoadAsync();
        options.ExportPath = @"C:\User\Exports";

        await settingsService.UpdateAsync(_ => options);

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

        JsonSettingsService settingsService = new(scope.UserConfigDirectory);

        SchemaOptions options = await settingsService.LoadAsync();

        Assert.That(options.ExportResultOptions.GenerateSchemaSummary, Is.True);
    }

    [Test]
    public async Task LoadAsync_WhenLegacySettingsOmitRedaction_UsesRedactionDefaults() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateLegacyAppSettingsJson());

        JsonSettingsService settingsService = new(scope.UserConfigDirectory);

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
        JsonSettingsService sut = new(scope.UserConfigDirectory);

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
        JsonSettingsService sut = new(scope.UserConfigDirectory);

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
        JsonSettingsService sut = new(scope.UserConfigDirectory);

        SchemaOptions result = await sut.LoadAsync();

        Assert.That(result.ExcelStyle.HeaderBackgroundColor, Is.Null);
    }

    [Test]
    public async Task LoadAsync_WhenExcelStyleIsNull_UsesDefaultStyle() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateAppSettingsJson("null"));
        JsonSettingsService sut = new(scope.UserConfigDirectory);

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
        AppPaths.EnsureUserConfigExists(scope.UserConfigDirectory);
        JsonSettingsService sut = new(scope.UserConfigDirectory);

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
        JsonSettingsService sut = new(scope.UserConfigDirectory);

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
        JsonSettingsService sut = new(scope.UserConfigDirectory);

        SchemaOptions result = await sut.LoadAsync();

        Assert.That(result.ExcelStyle.FontSize, Is.EqualTo(10));
    }

    [Test]
    public async Task UpdateAsync_WhenExcelStyleIsCustomized_RoundTripsEveryProperty() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateLegacyAppSettingsJson());
        JsonSettingsService sut = new(scope.UserConfigDirectory);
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

        await sut.UpdateAsync(_ => options);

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
        JsonSettingsService sut = new(scope.UserConfigDirectory);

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
    public async Task UpdateAsync_WhenExcelStyleColorIsInvalid_ThrowsAndLeavesFileUnchanged() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateLegacyAppSettingsJson());
        byte[] before = await File.ReadAllBytesAsync(scope.UserConfigPath);
        JsonSettingsService sut = new(scope.UserConfigDirectory);
        SchemaOptions options = await sut.ReadAsync();
        options.ExcelStyle.HeaderBackgroundColor = "red";

        Assert.ThrowsAsync<ExportValidationException>(async () => await sut.UpdateAsync(_ => options));

        byte[] after = await File.ReadAllBytesAsync(scope.UserConfigPath);
        Assert.That(after, Is.EqualTo(before));
    }

    [Test]
    [Platform(Include = "Win")]
    public async Task UpdateAsync_WhenFileWasWrittenByPreviousVersion_KeepsProtectedConnectionReadable() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        const string connectionString = "Server=資料庫;Database=業務;Password=密碼";
        DpapiConnectionStringProtector protector = new();
        JsonNode root = JsonNode.Parse(CreateLegacyAppSettingsJson())!;
        root["Schema"]!["Connections"]![0]!["Name"] = "中文連線名稱";
        root["Schema"]!["Connections"]![0]!["ConnectionString"] = CreateLegacyProtectedValue(connectionString);
        await File.WriteAllTextAsync(scope.UserConfigPath, root.ToJsonString());
        JsonSettingsService sut = new(scope.UserConfigDirectory);
        SchemaOptions loaded = await sut.LoadAsync();

        await sut.UpdateAsync(_ => loaded);

        SchemaOptions result = await sut.LoadAsync();
        using (Assert.EnterMultipleScope()) {
            Assert.That(result.Connections.Single().Name, Is.EqualTo("中文連線名稱"));
            Assert.That(protector.Unprotect(result.Connections.Single().ConnectionString), Is.EqualTo(connectionString));
            Assert.That(result.ExportPath, Is.EqualTo(loaded.ExportPath));
        }
    }

    [Test]
    public async Task UpdateAsync_WhenFileHasOtherRootNodes_KeepsThemAndBacksUpPreviousContent() {
        using AppSettingsTestScope scope = new();
        JsonNode root = JsonNode.Parse(CreateLegacyAppSettingsJson())!;
        root["Logging"] = new JsonObject { ["Level"] = "偵錯" };
        await WriteUserConfigAsync(scope, root.ToJsonString());
        byte[] before = await File.ReadAllBytesAsync(scope.UserConfigPath);
        JsonSettingsService sut = new(scope.UserConfigDirectory);
        SchemaOptions options = await sut.ReadAsync();
        options.ExportPath = @"C:\Changed";

        await sut.UpdateAsync(_ => options);

        byte[] backup = await File.ReadAllBytesAsync(Path.Combine(scope.UserConfigDirectory, "appsettings.backup.json"));
        byte[] saved = await File.ReadAllBytesAsync(scope.UserConfigPath);
        JsonNode savedRoot = JsonNode.Parse(saved)!;
        using (Assert.EnterMultipleScope()) {
            Assert.That(savedRoot["Logging"]?["Level"]?.GetValue<string>(), Is.EqualTo("偵錯"));
            Assert.That(savedRoot["Schema"]?["ExportPath"]?.GetValue<string>(), Is.EqualTo(@"C:\Changed"));
            Assert.That(backup, Is.EqualTo(before));
            Assert.That(saved[0], Is.EqualTo((byte)'{'));
            Assert.That(saved[^1], Is.EqualTo((byte)'\n'));
            Assert.That(Directory.GetFiles(scope.UserConfigDirectory, "*.tmp"), Is.Empty);
        }
    }

    [Test]
    public async Task UpdateAsync_WhenFileHasByteOrderMark_ReadsItAndSavesWithoutIt() {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, CreateLegacyAppSettingsJson(), new UTF8Encoding(true));
        JsonSettingsService sut = new(scope.UserConfigDirectory);
        SchemaOptions options = await sut.ReadAsync();

        await sut.UpdateAsync(_ => options);

        byte[] saved = await File.ReadAllBytesAsync(scope.UserConfigPath);
        Assert.That(saved[0], Is.EqualTo((byte)'{'));
    }

    [TestCase("utf-8")]
    [TestCase("utf-16")]
    [TestCase("utf-16BE")]
    [Platform(Include = "Win")]
    public async Task UpdateAsync_WhenFileHasUnicodeByteOrderMark_KeepsContentAndBacksUpOriginalBytes(string encodingName) {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        const string connectionString = "Server=資料庫;Database=業務;Password=密碼";
        DpapiConnectionStringProtector protector = new();
        JsonNode root = JsonNode.Parse(CreateLegacyAppSettingsJson())!;
        root["Schema"]!["Connections"]![0]!["Name"] = "中文連線名稱";
        root["Schema"]!["Connections"]![0]!["ConnectionString"] = CreateLegacyProtectedValue(connectionString);
        await File.WriteAllTextAsync(scope.UserConfigPath, root.ToJsonString(), Encoding.GetEncoding(encodingName));
        byte[] original = await File.ReadAllBytesAsync(scope.UserConfigPath);
        JsonSettingsService sut = new(scope.UserConfigDirectory);
        SchemaOptions loaded = await sut.LoadAsync();
        // 命令列工具與舊版欄位轉換各自讀取同一檔案，需一併接受相同的編碼。
        IConfiguration configuration = SchemaExporterConfiguration.Build(true, scope.UserConfigDirectory);
        IReadOnlyList<string> warnings = LegacySettingsMigration.FindWarnings(scope.UserConfigDirectory);
        Assert.That(configuration["Schema:Connections:0:Name"], Is.EqualTo("中文連線名稱"));
        Assert.That(warnings, Is.Empty);

        await sut.UpdateAsync(_ => loaded);

        SchemaOptions result = await sut.LoadAsync();
        byte[] saved = await File.ReadAllBytesAsync(scope.UserConfigPath);
        byte[] backup = await File.ReadAllBytesAsync(Path.Combine(scope.UserConfigDirectory, "appsettings.backup.json"));
        using (Assert.EnterMultipleScope()) {
            Assert.That(original.Take(2), Is.Not.EqualTo("{\""u8.ToArray()), "測試檔案應帶有 BOM。");
            Assert.That(result.Connections.Single().Name, Is.EqualTo("中文連線名稱"));
            Assert.That(protector.Unprotect(result.Connections.Single().ConnectionString), Is.EqualTo(connectionString));
            Assert.That(saved[0], Is.EqualTo((byte)'{'));
            Assert.That(backup, Is.EqualTo(original));
        }
    }

    [TestCase("// note\n")]
    [TestCase("/* note */")]
    public async Task UpdateAsync_WhenFileHasComments_ThrowsAndLeavesFileUnchanged(string comment) {
        using AppSettingsTestScope scope = new();
        await WriteUserConfigAsync(scope, comment + CreateLegacyAppSettingsJson());
        byte[] before = await File.ReadAllBytesAsync(scope.UserConfigPath);
        JsonSettingsService sut = new(scope.UserConfigDirectory);
        SchemaOptions options = new() { ExportPath = @"C:\Exports" };

        Assert.CatchAsync<JsonException>(async () => await sut.UpdateAsync(_ => options));

        byte[] after = await File.ReadAllBytesAsync(scope.UserConfigPath);
        Assert.That(after, Is.EqualTo(before));
    }

    [Test]
    public async Task UpdateAsync_WhenFileChangesBeforeFirstWrite_RetriesAndKeepsBothChanges() {
        using AppSettingsTestScope scope = new();
        await WriteUserConfigAsync(scope, CreateLegacyAppSettingsJson());
        int writeAttempts = 0;
        JsonSettingsService sut = new(scope.UserConfigDirectory) {
            BeforeWrite = () => {
                if (writeAttempts++ > 0) {
                    return;
                }

                JsonNode root = JsonNode.Parse(File.ReadAllText(scope.UserConfigPath))!;
                root["External"] = "kept";
                File.WriteAllText(scope.UserConfigPath, root.ToJsonString());
            }
        };
        SchemaOptions options = await sut.ReadAsync();
        options.ExportPath = @"C:\Changed";

        await sut.UpdateAsync(_ => options);

        JsonNode saved = JsonNode.Parse(await File.ReadAllTextAsync(scope.UserConfigPath))!;
        using (Assert.EnterMultipleScope()) {
            Assert.That(writeAttempts, Is.EqualTo(2));
            Assert.That(saved["External"]?.GetValue<string>(), Is.EqualTo("kept"));
            Assert.That(saved["Schema"]?["ExportPath"]?.GetValue<string>(), Is.EqualTo(@"C:\Changed"));
        }
    }

    [TestCase("ExportPath")]
    [TestCase("LastSelectedConnectionName")]
    public async Task UpdateAsync_WhenSchemaChangesBeforeWrite_AppliesUpdateToLatestContent(string externalField) {
        using AppSettingsTestScope scope = new();
        await WriteUserConfigAsync(scope, CreateLegacyAppSettingsJson());
        int writeAttempts = 0;
        JsonSettingsService sut = new(scope.UserConfigDirectory) {
            BeforeWrite = () => {
                if (writeAttempts++ > 0) {
                    return;
                }

                JsonNode root = JsonNode.Parse(File.ReadAllText(scope.UserConfigPath))!;
                root["Schema"]![externalField] = "external";
                File.WriteAllText(scope.UserConfigPath, root.ToJsonString());
            }
        };
        List<string?> seen = [];

        await sut.UpdateAsync(latest => {
            seen.Add(externalField == "ExportPath" ? latest.ExportPath : latest.LastSelectedConnectionName);
            latest.ExportPath = @"C:\Changed";
            return latest;
        });

        JsonNode saved = JsonNode.Parse(await File.ReadAllTextAsync(scope.UserConfigPath))!;
        using (Assert.EnterMultipleScope()) {
            Assert.That(seen, Has.Count.EqualTo(2));
            Assert.That(seen[1], Is.EqualTo("external"));
            Assert.That(saved["Schema"]?["ExportPath"]?.GetValue<string>(), Is.EqualTo(@"C:\Changed"));
            Assert.That(
                saved["Schema"]?["LastSelectedConnectionName"]?.GetValue<string>(),
                externalField == "ExportPath" ? Is.Not.EqualTo("external") : Is.EqualTo("external")
            );
        }
    }

    [Test]
    public async Task UpdateAsync_WhenUpdateThrows_LeavesFileUnchanged() {
        using AppSettingsTestScope scope = new();
        await WriteUserConfigAsync(scope, CreateLegacyAppSettingsJson());
        byte[] before = await File.ReadAllBytesAsync(scope.UserConfigPath);
        JsonSettingsService sut = new(scope.UserConfigDirectory);

        Assert.ThrowsAsync<NotSupportedException>(
            async () => await sut.UpdateAsync(_ => throw new NotSupportedException())
        );

        byte[] after = await File.ReadAllBytesAsync(scope.UserConfigPath);
        Assert.That(after, Is.EqualTo(before));
    }

    [Test]
    public async Task UpdateAsync_WhenFileKeepsChanging_ThrowsAfterThreeAttempts() {
        using AppSettingsTestScope scope = new();
        await WriteUserConfigAsync(scope, CreateLegacyAppSettingsJson());
        int writeAttempts = 0;
        string externalContent = "";
        JsonSettingsService sut = new(scope.UserConfigDirectory) {
            BeforeWrite = () => {
                File.AppendAllText(scope.UserConfigPath, new string(' ', ++writeAttempts));
                externalContent = File.ReadAllText(scope.UserConfigPath);
            }
        };

        IOException? exception = Assert.ThrowsAsync<IOException>(async () => await sut.UpdateAsync(latest => latest));

        string after = await File.ReadAllTextAsync(scope.UserConfigPath);
        using (Assert.EnterMultipleScope()) {
            Assert.That(after, Is.EqualTo(externalContent));
            Assert.That(exception?.Message, Is.EqualTo("設定檔正被其他程式修改，請稍後再試一次。"));
            Assert.That(writeAttempts, Is.EqualTo(3));
        }
    }

    [Test]
    public async Task UpdateAsync_WhenFileIsRemovedBeforeWrite_ThrowsFileNotFound() {
        using AppSettingsTestScope scope = new();
        await WriteUserConfigAsync(scope, CreateLegacyAppSettingsJson());
        JsonSettingsService sut = new(scope.UserConfigDirectory) {
            BeforeWrite = () => File.Delete(scope.UserConfigPath)
        };
        SchemaOptions options = await sut.ReadAsync();

        FileNotFoundException? exception = Assert.ThrowsAsync<FileNotFoundException>(async () => await sut.UpdateAsync(_ => options));

        using (Assert.EnterMultipleScope()) {
            Assert.That(exception?.Message, Is.EqualTo("找不到 appsettings.json。"));
            Assert.That(File.Exists(scope.UserConfigPath), Is.False);
        }
    }

    [TestCase(null, 1)]
    [TestCase("7", 7)]
    [TestCase("\"abc\"", 1)]
    public async Task UpdateAsync_WhenSettingsVersionVaries_WritesExpectedVersion(string? versionJson, int expected) {
        using AppSettingsTestScope scope = new();
        JsonNode root = JsonNode.Parse(CreateLegacyAppSettingsJson())!;
        if (versionJson is not null) {
            root["SettingsVersion"] = JsonNode.Parse(versionJson);
        }

        await WriteUserConfigAsync(scope, root.ToJsonString());
        JsonSettingsService sut = new(scope.UserConfigDirectory);
        SchemaOptions options = await sut.ReadAsync();

        await sut.UpdateAsync(_ => options);

        JsonNode saved = JsonNode.Parse(await File.ReadAllTextAsync(scope.UserConfigPath))!;
        Assert.That(saved["SettingsVersion"]?.GetValue<int>(), Is.EqualTo(expected));
    }

    [TestCase("Connections")]
    [TestCase("ExportProfiles")]
    [TestCase("ExportResultOptions")]
    [TestCase("Redaction")]
    [TestCase("ExcelStyle")]
    public async Task UpdateAsync_WhenSectionIsNull_ReadsDefaultAndWritesIt(string sectionName) {
        using AppSettingsTestScope scope = new();
        JsonObject schema = new() {
            ["ExportPath"] = @"C:\Exports",
            [sectionName] = null
        };
        await WriteUserConfigAsync(scope, new JsonObject { ["Schema"] = schema }.ToJsonString());
        JsonSettingsService sut = new(scope.UserConfigDirectory);

        SchemaOptions loaded = await sut.LoadAsync();
        await sut.UpdateAsync(latest => latest);

        JsonNode saved = JsonNode.Parse(await File.ReadAllTextAsync(scope.UserConfigPath))!;
        using (Assert.EnterMultipleScope()) {
            Assert.That(loaded.Connections, Is.Empty);
            Assert.That(loaded.ExportProfiles, Is.Empty);
            Assert.That(loaded.ExportResultOptions, Is.Not.Null);
            Assert.That(loaded.Redaction, Is.Not.Null);
            Assert.That(loaded.ExcelStyle, Is.Not.Null);
            Assert.That(saved["Schema"]?[sectionName], Is.Not.Null);
        }
    }

    private static async Task WriteUserConfigAsync(AppSettingsTestScope scope, string json) {
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, json);
    }

    private static string CreateLegacyProtectedValue(string connectionString) {
        if (!OperatingSystem.IsWindows()) {
            throw new PlatformNotSupportedException();
        }

        byte[] protectedBytes = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(connectionString),
            Encoding.UTF8.GetBytes("CloudyWing.SchemaExporter.ConnectionString.v1"),
            DataProtectionScope.CurrentUser
        );
        return "dpapi:" + Convert.ToBase64String(protectedBytes);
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
