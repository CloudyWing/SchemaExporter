using CloudyWing.SchemaExporter.Core;
using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Desktop.Models;
using CloudyWing.SchemaExporter.Desktop.State;
using CloudyWing.SchemaExporter.Infrastructure.Configuration;
using CloudyWing.SchemaExporter.Infrastructure.Security;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace CloudyWing.SchemaExporter.Desktop.Tests.State;

[TestFixture]
public sealed class SettingsWorkspaceTests {
    [Test]
    public async Task SaveAsync_WhenEdited_KeepsExportDefaultsLastSelectionsAndRedaction() {
        SchemaOptions loadedOptions = CreateOptions();
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(loadedOptions));
        SchemaOptions? savedOptions = null;
        settingsService.StubUpdate(options => savedOptions = options);
        SettingsWorkspace sut = new(settingsService, CreateProtector());
        await sut.LoadAsync();

        sut.AddConnection();
        sut.SelectedConnection!.ConnectionString = "  Server=new;Database=App;  ";
        sut.RedactionReplacementText = "[HIDDEN]";
        sut.SensitiveNamePatternsText = "password\n\n  token  \nPASSWORD";

        bool result = await sut.SaveAsync();

        Assert.That(savedOptions, Is.Not.Null);
        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.True);
            Assert.That(savedOptions!.ExportPath, Is.EqualTo(@"C:\Exports"));
            Assert.That(savedOptions.ExportResultOptions.GenerateSchemaSummary, Is.True);
            Assert.That(savedOptions.LastSelectedConnectionName, Is.EqualTo("Primary"));
            Assert.That(savedOptions.LastSelectedProfileName, Is.EqualTo("Full"));
            Assert.That(savedOptions.Connections.Select(x => x.Name), Is.EqualTo(new[] { "Primary", "New Connection" }));
            Assert.That(savedOptions.Connections[1].ConnectionString, Is.EqualTo("Server=new;Database=App;"));
            Assert.That(savedOptions.Redaction.Enabled, Is.True);
            Assert.That(savedOptions.Redaction.ReplacementText, Is.EqualTo("[HIDDEN]"));
            Assert.That(savedOptions.Redaction.SensitiveNamePatterns, Is.EqualTo(new[] { "password", "token" }));
            Assert.That(savedOptions.ExcelStyle.FontName, Is.EqualTo("Arial"));
            Assert.That(savedOptions.ExcelStyle.FontSize, Is.EqualTo(12));
            Assert.That(savedOptions.ExcelStyle.HeaderBackgroundColor, Is.EqualTo("#1F4E79"));
            Assert.That(savedOptions.ExcelStyle.ZebraEnabled, Is.True);
        }
    }

    [Test]
    public async Task LoadAsync_WhenSettingsHaveExcelStyle_ExposesCopyThatDoesNotAffectSource() {
        SchemaOptions loadedOptions = CreateOptions();
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(loadedOptions));
        SettingsWorkspace sut = new(settingsService, CreateProtector());

        await sut.LoadAsync();
        sut.ExcelStyle.HeaderBackgroundColor = "#C00000";

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.ExcelStyle, Is.Not.SameAs(loadedOptions.ExcelStyle));
            Assert.That(sut.ExcelStyle.FontName, Is.EqualTo("Arial"));
            Assert.That(sut.ExcelStyle.FontSize, Is.EqualTo(12));
            Assert.That(loadedOptions.ExcelStyle.HeaderBackgroundColor, Is.EqualTo("#1F4E79"));
        }
    }

    [TestCase("connection")]
    [TestCase("connectionString")]
    [TestCase("encryption")]
    [TestCase("profile")]
    [TestCase("redaction")]
    [TestCase("excelStyle")]
    public async Task HasUnsavedChanges_WhenFieldIsEditedAndRestored_FollowsContentAsync(string field) {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(CreateOptions()));
        SettingsWorkspace sut = new(settingsService, CreateProtector());
        await sut.LoadAsync();
        sut.AddProfile();
        await sut.LoadAsync();
        bool afterLoad = sut.HasUnsavedChanges;

        Action restore = Edit(sut, field);
        bool afterEdit = sut.HasUnsavedChanges;
        restore();
        bool afterRestore = sut.HasUnsavedChanges;

        using (Assert.EnterMultipleScope()) {
            Assert.That(afterLoad, Is.False);
            Assert.That(afterEdit, Is.True);
            Assert.That(afterRestore, Is.False);
        }
    }

    [Test]
    public async Task HasUnsavedChanges_WhenNullNameIsTypedAndCleared_IsFalseAsync() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(new SchemaOptions {
            ExportPath = @"C:\Exports",
            Connections = [new SchemaConnection { Name = null!, ConnectionString = "Server=a;" }],
            ExportProfiles = [new ExportProfile { Name = null! }]
        }));
        SettingsWorkspace sut = new(settingsService, CreateProtector());
        await sut.LoadAsync();

        sut.Connections[0].Name = "Renamed";
        sut.Connections[0].Name = "";
        sut.Profiles[0].Name = "Renamed";
        sut.Profiles[0].Name = "";

        Assert.That(sut.HasUnsavedChanges, Is.False);
    }

    [Test]
    public async Task HasUnsavedChanges_AfterSuccessfulSave_IsFalseAsync() {
        SchemaOptions options = CreateOptions();
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(options));
        settingsService.StubUpdate(_ => { });
        SettingsWorkspace sut = new(settingsService, CreateProtector());
        await sut.LoadAsync();
        sut.RedactionReplacementText = "changed";

        bool saved = await sut.SaveAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(saved, Is.True, sut.ErrorMessage);
            Assert.That(sut.HasUnsavedChanges, Is.False);
        }
    }

    [Test]
    public async Task HasUnsavedChanges_WhenLoadFails_IsFalseAsync() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromException<SchemaOptions>(new InvalidOperationException("格式無效")));
        SettingsWorkspace sut = new(settingsService, CreateProtector());

        await sut.LoadAsync();

        Assert.That(sut.HasUnsavedChanges, Is.False);
    }

    private static Action Edit(SettingsWorkspace sut, string field) {
        switch (field) {
            case "connection": {
                EditableConnection connection = sut.Connections[0];
                string name = connection.Name;
                connection.Name = "Renamed";
                return () => connection.Name = name;
            }
            case "connectionString": {
                EditableConnection connection = sut.Connections[0];
                string value = connection.ConnectionString;
                connection.ConnectionString = "Server=changed;";
                return () => connection.ConnectionString = value;
            }
            case "encryption": {
                EditableConnection connection = sut.Connections[0];
                bool value = connection.IsEncrypted;
                connection.IsEncrypted = !value;
                return () => connection.IsEncrypted = value;
            }
            case "profile": {
                sut.AddProfile();
                return () => sut.RemoveSelectedProfile();
            }
            case "redaction": {
                string value = sut.SensitiveNamePatternsText;
                sut.SensitiveNamePatternsText = value + "x";
                return () => sut.SensitiveNamePatternsText = value;
            }
            default: {
                string? value = sut.ExcelStyle.HeaderBackgroundColor;
                sut.ExcelStyle.HeaderBackgroundColor = "#000001";
                return () => sut.ExcelStyle.HeaderBackgroundColor = value;
            }
        }
    }

    [TestCase(ExcelStylePresetKind.RedOrange, "#C00000", "#FFFFFF", "#FCE4D6", "#C00000", true, "#FCE4D6", "#F4B183", "#000000", false)]
    [TestCase(ExcelStylePresetKind.LightBlue, "#DDEBF7", "#000000", null, "#000000", false, null, null, "#000000", false)]
    [TestCase(ExcelStylePresetKind.DarkBlue, "#1F4E79", "#FFFFFF", "#DDEBF7", "#000000", false, null, null, "#000000", false)]
    [TestCase(ExcelStylePresetKind.Monochrome, null, "#000000", null, "#000000", false, null, null, "#000000", true)]
    public async Task ApplyExcelStylePreset_WhenKindIsApplied_FillsColorFieldsAndKeepsFontAndSheetSwitches(
        ExcelStylePresetKind kind,
        string? headerBackground,
        string? headerFont,
        string? labelBackground,
        string? labelFont,
        bool zebraEnabled,
        string? zebraBackground,
        string? primaryKeyBackground,
        string? primaryKeyFont,
        bool primaryKeyBold
    ) {
        SchemaOptions loadedOptions = CreateOptions();
        loadedOptions.ExcelStyle.BorderEnabled = false;
        loadedOptions.ExcelStyle.FreezeHeader = false;
        loadedOptions.ExcelStyle.AutoFilter = false;
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(loadedOptions));
        SettingsWorkspace sut = new(settingsService, CreateProtector());
        await sut.LoadAsync();

        sut.ApplyExcelStylePreset(kind);

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.ExcelStyle.HeaderBackgroundColor, Is.EqualTo(headerBackground));
            Assert.That(sut.ExcelStyle.HeaderFontColor, Is.EqualTo(headerFont));
            Assert.That(sut.ExcelStyle.HeaderBold, Is.True);
            Assert.That(sut.ExcelStyle.LabelBackgroundColor, Is.EqualTo(labelBackground));
            Assert.That(sut.ExcelStyle.LabelFontColor, Is.EqualTo(labelFont));
            Assert.That(sut.ExcelStyle.LabelBold, Is.True);
            Assert.That(sut.ExcelStyle.ZebraEnabled, Is.EqualTo(zebraEnabled));
            Assert.That(sut.ExcelStyle.ZebraBackgroundColor, Is.EqualTo(zebraBackground));
            Assert.That(sut.ExcelStyle.ZebraFontColor, Is.Null);
            Assert.That(sut.ExcelStyle.PrimaryKeyBackgroundColor, Is.EqualTo(primaryKeyBackground));
            Assert.That(sut.ExcelStyle.PrimaryKeyFontColor, Is.EqualTo(primaryKeyFont));
            Assert.That(sut.ExcelStyle.PrimaryKeyBold, Is.EqualTo(primaryKeyBold));
            Assert.That(sut.ExcelStyle.FontName, Is.EqualTo("Arial"));
            Assert.That(sut.ExcelStyle.FontSize, Is.EqualTo(12));
            Assert.That(sut.ExcelStyle.BorderEnabled, Is.False);
            Assert.That(sut.ExcelStyle.FreezeHeader, Is.False);
            Assert.That(sut.ExcelStyle.AutoFilter, Is.False);
        }
    }

    [Test]
    public async Task ApplyExcelStylePreset_WhenApplied_DoesNotSaveSettings() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(CreateOptions()));
        SettingsWorkspace sut = new(settingsService, CreateProtector());
        await sut.LoadAsync();

        sut.ApplyExcelStylePreset(ExcelStylePresetKind.RedOrange);

        await settingsService.DidNotReceive().UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>());
    }

    [Test]
    public async Task SaveAsync_WhenExcelStyleHasUntidyInput_NormalizesColorsAndFontName() {
        SchemaOptions loadedOptions = CreateOptions();
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(loadedOptions));
        SchemaOptions? savedOptions = null;
        settingsService.StubUpdate(options => savedOptions = options);
        SettingsWorkspace sut = new(settingsService, CreateProtector());
        await sut.LoadAsync();
        sut.ExcelStyle.HeaderBackgroundColor = "  #ddebf7 ";
        sut.ExcelStyle.HeaderFontColor = "";
        sut.ExcelStyle.LabelBackgroundColor = "   ";
        sut.ExcelStyle.PrimaryKeyBackgroundColor = "#f4b183";
        sut.ExcelStyle.FontName = "  Calibri  ";

        bool result = await sut.SaveAsync();

        Assert.That(savedOptions, Is.Not.Null);
        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.True);
            Assert.That(savedOptions!.ExcelStyle.HeaderBackgroundColor, Is.EqualTo("#DDEBF7"));
            Assert.That(savedOptions.ExcelStyle.HeaderFontColor, Is.Null);
            Assert.That(savedOptions.ExcelStyle.LabelBackgroundColor, Is.Null);
            Assert.That(savedOptions.ExcelStyle.PrimaryKeyBackgroundColor, Is.EqualTo("#F4B183"));
            Assert.That(savedOptions.ExcelStyle.FontName, Is.EqualTo("Calibri"));
        }
    }

    [Test]
    public async Task SaveAsync_WhenExcelStyleValidationFails_ReturnsFalseAndKeepsEditedStyle() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(CreateOptions()));
        SettingsWorkspace sut = new(settingsService, CreateProtector());
        await sut.LoadAsync();
        sut.ExcelStyle.HeaderBackgroundColor = "red";

        bool result = await sut.SaveAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.False);
            Assert.That(sut.ErrorMessage, Is.EqualTo("「標題列底色」請輸入 #RRGGBB 色碼，或留空。"));
            Assert.That(sut.ExcelStyle.HeaderBackgroundColor, Is.EqualTo("red"));
        }
    }

    [Test]
    public async Task RenameProfile_WhenConnectionsReferenceOldName_UpdatesReferences() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(CreateOptions()));
        SettingsWorkspace sut = new(settingsService, CreateProtector());
        await sut.LoadAsync();
        EditableExportProfile profile = sut.Profiles.Single(x => x.Name == "Full");

        sut.RenameProfile(profile, "Everything");

        using (Assert.EnterMultipleScope()) {
            Assert.That(profile.Name, Is.EqualTo("Everything"));
            Assert.That(sut.Connections.Single().ExportProfileName, Is.EqualTo("Everything"));
        }
    }

    [Test]
    public async Task RemoveSelectedProfile_WhenConnectionsReferenceIt_ClearsReferencesAndSelectsNeighbor() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(CreateOptions()));
        SettingsWorkspace sut = new(settingsService, CreateProtector());
        await sut.LoadAsync();
        sut.SelectedProfile = sut.Profiles.Single(x => x.Name == "Full");

        sut.RemoveSelectedProfile();

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.Connections.Single().ExportProfileName, Is.Null);
            Assert.That(sut.SelectedProfile?.Name, Is.EqualTo("TablesOnly"));
        }
    }

    [Test]
    public async Task AddConnection_WhenDefaultNameExists_CreatesUniqueName() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(CreateOptions()));
        SettingsWorkspace sut = new(settingsService, CreateProtector());
        await sut.LoadAsync();

        sut.AddConnection();
        sut.AddConnection();

        Assert.That(sut.Connections.Select(x => x.Name), Is.EqualTo(new[] { "Primary", "New Connection", "New Connection 1" }));
    }

    [Test]
    public async Task SaveAsync_WhenValidationFails_ReturnsFalseWithMessage() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(CreateOptions()));
        settingsService.UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>()).Returns(Task.FromException<SchemaOptions>(new ExportValidationException("連線名稱不可重複。")));
        SettingsWorkspace sut = new(settingsService, CreateProtector());
        await sut.LoadAsync();

        bool result = await sut.SaveAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.False);
            Assert.That(sut.ErrorMessage, Is.EqualTo("連線名稱不可重複。"));
        }
    }

    [Test]
    public async Task LoadAsync_WhenSettingsAreCorrupt_ReportsErrorAndBlocksSave() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromException<SchemaOptions>(new InvalidOperationException("格式無效")));
        SettingsWorkspace sut = new(settingsService, CreateProtector());

        await sut.LoadAsync();
        bool saved = await sut.SaveAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.IsLoaded, Is.False);
            Assert.That(sut.ErrorMessage, Does.Contain("格式無效"));
            Assert.That(saved, Is.False);
            await settingsService.DidNotReceive().UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>());
        }
    }

    [Test]
    public async Task LoadAsync_WhenSettingsFailValidation_StillLoadsForRepair() {
        SchemaOptions invalidOptions = CreateOptions();
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(invalidOptions));
        settingsService.LoadAsync().Returns(Task.FromException<SchemaOptions>(new ExportValidationException("連線名稱不可重複。")));
        settingsService.StubUpdate(_ => { });
        SettingsWorkspace sut = new(settingsService, CreateProtector());

        await sut.LoadAsync();
        bool saved = await sut.SaveAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.IsLoaded, Is.True);
            Assert.That(saved, Is.True);
            await settingsService.DidNotReceive().LoadAsync();
        }
    }

    [Test]
    public async Task LoadAsync_WhenConnectionIsEncrypted_DecryptsForEditingAndReencryptsOnSave() {
        SchemaOptions options = CreateOptions();
        options = WithConnectionString(options, "dpapi:OLD");
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(options));
        SchemaOptions? savedOptions = null;
        settingsService.StubUpdate(saved => savedOptions = saved);
        SettingsWorkspace sut = new(settingsService, CreateProtector());
        await sut.LoadAsync();
        EditableConnection connection = sut.Connections.Single();

        bool result = await sut.SaveAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(connection.IsEncrypted, Is.True);
            Assert.That(connection.ConnectionString, Is.EqualTo("plain:OLD"));
            Assert.That(result, Is.True);
            Assert.That(savedOptions?.Connections.Single().ConnectionString, Is.EqualTo("dpapi:plain:OLD"));
        }
    }

    [Test]
    public async Task SaveAsync_WhenEncryptionIsTurnedOff_SavesPlainText() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(WithConnectionString(CreateOptions(), "dpapi:OLD")));
        SchemaOptions? savedOptions = null;
        settingsService.StubUpdate(saved => savedOptions = saved);
        SettingsWorkspace sut = new(settingsService, CreateProtector());
        await sut.LoadAsync();
        sut.Connections.Single().IsEncrypted = false;

        await sut.SaveAsync();

        Assert.That(savedOptions?.Connections.Single().ConnectionString, Is.EqualTo("plain:OLD"));
    }

    [Test]
    public async Task SaveAsync_WhenConnectionIsEnvironmentReference_DoesNotEncrypt() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(WithConnectionString(CreateOptions(), "${env:PROD_DB}")));
        SchemaOptions? savedOptions = null;
        settingsService.StubUpdate(saved => savedOptions = saved);
        SettingsWorkspace sut = new(settingsService, CreateProtector());
        await sut.LoadAsync();
        EditableConnection connection = sut.Connections.Single();
        connection.IsEncrypted = true;

        await sut.SaveAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(connection.IsEnvironmentReference, Is.True);
            Assert.That(savedOptions?.Connections.Single().ConnectionString, Is.EqualTo("${env:PROD_DB}"));
        }
    }

    [Test]
    public async Task SaveAsync_WhenEncryptedValueCannotBeDecryptedAndIsNotReentered_KeepsOriginalValue() {
        IConnectionStringProtector protector = CreateProtector();
        protector.Unprotect("dpapi:FOREIGN").Throws(new System.Security.Cryptography.CryptographicException("key not valid"));
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(WithConnectionString(CreateOptions(), "dpapi:FOREIGN")));
        SchemaOptions? savedOptions = null;
        settingsService.StubUpdate(saved => savedOptions = saved);
        SettingsWorkspace sut = new(settingsService, protector);
        await sut.LoadAsync();
        EditableConnection connection = sut.Connections.Single();

        await sut.SaveAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(connection.UnreadableProtectedValue, Is.EqualTo("dpapi:FOREIGN"));
            Assert.That(connection.ConnectionString, Is.Empty);
            Assert.That(savedOptions?.Connections.Single().ConnectionString, Is.EqualTo("dpapi:FOREIGN"));
        }
    }

    [Test]
    public async Task SaveAsync_WhenEncryptedConnectionStringIsBlank_ReportsRequiredMessage() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "appsettings.json"), """
            { "Schema": { "ExportPath": "C:\\Exports", "Connections": [ { "Name": "Primary", "ConnectionString": "a" } ] } }
            """);
        SettingsWorkspace sut = new(new JsonSettingsService(directory.Path), new DpapiConnectionStringProtector());
        await sut.LoadAsync();
        sut.SelectedConnection!.ConnectionString = "   ";
        sut.SelectedConnection.IsEncrypted = true;

        bool result = await sut.SaveAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.False);
            Assert.That(sut.ErrorMessage, Does.Contain("ConnectionString 不可為空白"));
        }
    }

    [Test]
    public void EditableExportProfile_WhenTextIsAssigned_NormalizesLines() {
        EditableExportProfile sut = new();

        sut.IncludeSchemasText = " dbo \r\n\r\nsales\nDBO";

        Assert.That(sut.IncludeSchemas, Is.EqualTo(new[] { "dbo", "sales" }));
    }

    private static IConnectionStringProtector CreateProtector() {
        // 以可預測的假加密模擬 DPAPI，讓測試可在非 Windows 平台執行。
        IConnectionStringProtector protector = Substitute.For<IConnectionStringProtector>();
        protector.Protect(Arg.Any<string>()).Returns(callInfo => "dpapi:" + callInfo.Arg<string>());
        protector.Unprotect(Arg.Any<string>()).Returns(callInfo => "plain:" + callInfo.Arg<string>()["dpapi:".Length..]);
        return protector;
    }

    private static SchemaOptions WithConnectionString(SchemaOptions options, string connectionString) {
        return new SchemaOptions {
            ExportPath = options.ExportPath,
            Connections = [
                new SchemaConnection {
                    Name = "Primary",
                    ConnectionString = connectionString,
                    ExportProfileName = "Full"
                }
            ],
            ExportProfiles = options.ExportProfiles,
            ExportResultOptions = options.ExportResultOptions,
            Redaction = options.Redaction
        };
    }

    private static SchemaOptions CreateOptions() {
        return new SchemaOptions {
            ExportPath = @"C:\Exports",
            Connections = [
                new SchemaConnection {
                    Name = "Primary",
                    ConnectionString = "Server=.;Database=App;",
                    ExportProfileName = "Full"
                }
            ],
            ExportProfiles = [
                new ExportProfile { Name = "Full" },
                new ExportProfile { Name = "TablesOnly", IncludeViews = false }
            ],
            ExportResultOptions = new ExportResultOptions { GenerateSchemaSummary = true },
            Redaction = new SchemaRedactionOptions { Enabled = true },
            ExcelStyle = new ExcelStyleOptions {
                FontName = "Arial",
                FontSize = 12,
                HeaderBackgroundColor = "#1F4E79",
                ZebraEnabled = true
            },
            LastSelectedConnectionName = "Primary",
            LastSelectedProfileName = "Full"
        };
    }
}
