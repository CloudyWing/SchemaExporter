using CloudyWing.SchemaExporter.Core;
using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Desktop.State;
using CloudyWing.SchemaExporter.Infrastructure.Configuration;
using CloudyWing.SchemaExporter.Infrastructure.Security;
using NSubstitute;

namespace CloudyWing.SchemaExporter.Desktop.Tests.State;

[TestFixture]
public sealed class SettingsSaveConflictTests {
    private const string ConflictMessage = "設定檔在開啟此頁後已被修改，為避免覆蓋該修改，這次沒有儲存。請按「取消」後重新開啟設定頁，再修改一次。";

    private const string CurrentSettings = """
        {
          "Schema": {
            "ExportPath": "C:\\Exports",
            "Connections": [ { "Name": "Primary", "ConnectionString": "Server=a;" } ],
            "ExportProfiles": [ { "Name": "Default" } ],
            "Redaction": { "Enabled": false },
            "ExcelStyle": { "FontSize": 11 }
          }
        }
        """;

    [TestCase("\"Server=a;\"", "\"Server=external;\"")]
    [TestCase("\"Name\": \"Default\"", "\"Name\": \"External\"")]
    [TestCase("\"Enabled\": false", "\"Enabled\": true")]
    [TestCase("\"FontSize\": 11", "\"FontSize\": 14")]
    public async Task SaveAsync_WhenOwnedSectionChangesAfterLoad_DoesNotWriteAndKeepsEdits(
        string original,
        string external
    ) {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        string path = await WriteSettingsAsync(directory, CurrentSettings);
        SettingsWorkspace sut = CreateWorkspace(directory);
        await sut.LoadAsync();
        sut.RedactionReplacementText = "[EDITED]";
        await File.WriteAllTextAsync(path, CurrentSettings.Replace(original, external));
        byte[] before = await File.ReadAllBytesAsync(path);

        bool result = await sut.SaveAsync();

        byte[] after = await File.ReadAllBytesAsync(path);
        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.False);
            Assert.That(sut.ErrorMessage, Is.EqualTo(ConflictMessage));
            Assert.That(sut.RedactionReplacementText, Is.EqualTo("[EDITED]"));
            Assert.That(after, Is.EqualTo(before));
        }
    }

    [Test]
    public async Task SaveAsync_WhenExportPageFieldsChangeAfterLoad_SavesAndKeepsThem() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        await WriteSettingsAsync(directory, CurrentSettings);
        SettingsWorkspace sut = CreateWorkspace(directory);
        await sut.LoadAsync();
        await new JsonSettingsService(directory.Path).UpdateAsync(latest => {
            latest.ExportPath = @"C:\Other";
            latest.ExportResultOptions.GenerateManifest = true;
            latest.LastSelectedConnectionName = "Primary";
            latest.LastSelectedProfileName = "Default";
            return latest;
        });
        sut.RedactionReplacementText = "[EDITED]";

        bool result = await sut.SaveAsync();

        SchemaOptions saved = await new JsonSettingsService(directory.Path).ReadAsync();
        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.True);
            Assert.That(saved.ExportPath, Is.EqualTo(@"C:\Other"));
            Assert.That(saved.ExportResultOptions.GenerateManifest, Is.True);
            Assert.That(saved.LastSelectedConnectionName, Is.EqualTo("Primary"));
            Assert.That(saved.LastSelectedProfileName, Is.EqualTo("Default"));
            Assert.That(saved.Redaction.ReplacementText, Is.EqualTo("[EDITED]"));
        }
    }

    [Test]
    public async Task SaveAsync_WhenSavedTwiceWithEncryption_SucceedsBothTimes() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        await WriteSettingsAsync(directory, CurrentSettings);
        SettingsWorkspace sut = CreateWorkspace(directory);
        await sut.LoadAsync();
        sut.SelectedConnection!.IsEncrypted = true;

        bool first = await sut.SaveAsync();
        bool second = await sut.SaveAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(first, Is.True);
            Assert.That(second, Is.True, sut.ErrorMessage);
        }
    }

    [Test]
    public async Task SaveAsync_WhenFileUsesLegacyFormat_SucceedsOnFirstSave() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        await WriteSettingsAsync(directory, """
            {
              "Schema": {
                "ExportPath": "C:\\Exports",
                "Connections": [ { "Name": "Primary", "ConnectionString": "Server=a;" } ],
                "ExportResultOptions": { "GenerateAiContext": true }
              }
            }
            """);
        SettingsWorkspace sut = CreateWorkspace(directory);
        await sut.LoadAsync();

        bool result = await sut.SaveAsync();

        SchemaOptions saved = await new JsonSettingsService(directory.Path).ReadAsync();
        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.True, sut.ErrorMessage);
            Assert.That(saved.ExportResultOptions.GenerateSchemaSummary, Is.True);
        }
    }

    [Test]
    public async Task SaveAsync_WhenUpdateIsRetried_UsesLatestContentAndEncryptsOnce() {
        SchemaOptions loaded = new() {
            ExportPath = @"C:\Exports",
            Connections = [new SchemaConnection { Name = "Primary", ConnectionString = "Server=a;" }],
            ExportProfiles = [new ExportProfile { Name = "Default" }]
        };
        SchemaOptions changed = SettingsServiceStub.Clone(loaded);
        changed.ExportPath = @"C:\Other";
        SchemaOptions? saved = null;
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.ReadAsync().Returns(Task.FromResult(loaded));
        settingsService.UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>()).Returns(call => {
            Func<SchemaOptions, SchemaOptions> update = call.Arg<Func<SchemaOptions, SchemaOptions>>();
            update(SettingsServiceStub.Clone(loaded));
            saved = update(SettingsServiceStub.Clone(changed));
            return Task.FromResult(saved);
        });
        IConnectionStringProtector protector = Substitute.For<IConnectionStringProtector>();
        protector.Protect(Arg.Any<string>()).Returns("dpapi:cipher");
        SettingsWorkspace sut = new(settingsService, protector);
        await sut.LoadAsync();
        sut.SelectedConnection!.IsEncrypted = true;

        bool result = await sut.SaveAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.True);
            Assert.That(saved?.ExportPath, Is.EqualTo(@"C:\Other"));
            protector.Received(1).Protect(Arg.Any<string>());
        }
    }

    private static SettingsWorkspace CreateWorkspace(TemporaryDirectory directory) {
        return new SettingsWorkspace(new JsonSettingsService(directory.Path), new DpapiConnectionStringProtector());
    }

    private static async Task<string> WriteSettingsAsync(TemporaryDirectory directory, string content) {
        string path = Path.Combine(directory.Path, "appsettings.json");
        await File.WriteAllTextAsync(path, content);
        return path;
    }
}
