using System.Collections.Concurrent;
using System.Diagnostics;
using ClosedXML.Excel;
using CloudyWing.DesktopKit.Core;
using CloudyWing.DesktopKit.Wpf;
using CloudyWing.SchemaExporter.Core;
using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Core.Exporting.Snapshots;
using CloudyWing.SchemaExporter.Core.SchemaProviders;
using CloudyWing.SchemaExporter.Desktop.Hosting;
using CloudyWing.SchemaExporter.Desktop.State;
using CloudyWing.SchemaExporter.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace CloudyWing.SchemaExporter.Desktop.Tests.State;

[TestFixture]
public sealed class ExportWorkspaceTests {
    [OneTimeSetUp]
    public void OneTimeSetUp() {
        SpreadsheetExporterBootstrapper.Configure();
    }

    [Test]
    public async Task SaveDefaultsAsync_WhenExecuted_PersistsCurrentUiStateAndKeepsOtherSections() {
        SchemaOptions loadedOptions = CreateSchemaOptions(
            exportPath: @"C:\Existing",
            lastSelectedConnectionName: "Primary",
            lastSelectedProfileName: "Default",
            exportResultOptions: new ExportResultOptions {
                UseTimestamp = false,
                TimestampFormat = "yyyy-MM",
                OverwriteStrategy = OverwriteStrategy.AppendSuffix,
                GenerateMarkdownSidecar = true,
                DiffSourceSnapshotPath = @"C:\baseline.snapshot.json"
            }
        );
        loadedOptions.Redaction = new SchemaRedactionOptions {
            Enabled = true,
            ReplacementText = "[MASKED]"
        };
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(loadedOptions));
        settingsService.ReadAsync().Returns(Task.FromResult(loadedOptions));
        SchemaOptions? savedOptions = null;
        settingsService.StubUpdate(options => savedOptions = options);
        IPromptService promptService = Substitute.For<IPromptService>();
        ExportWorkspace sut = CreateWorkspace(settingsService, promptService: promptService);
        await sut.ReloadSettingsAsync();
        string statusMessageBeforeSave = sut.StatusMessage;
        StatusKind statusKindBeforeSave = sut.StatusKind;

        sut.OutputPath = "  C:\\Exports\\Today  ";
        sut.GenerateManifest = true;
        sut.GenerateJsonSidecar = true;
        sut.GenerateMarkdownSidecar = false;
        sut.GenerateSchemaSummary = true;
        sut.GenerateSchemaSnapshot = true;
        sut.UseTimestamp = true;
        sut.TimestampFormat = "yyyyMMdd";
        sut.OverwriteStrategy = OverwriteStrategy.Fail;
        sut.OpenOutputFolderAfterExport = true;
        sut.DiffSourceSnapshotPath = @"C:\ignore.snapshot.json";
        sut.SelectConnection("Analytics");
        sut.SelectProfile("Compact");

        bool result = await sut.SaveDefaultsAsync();

        Assert.That(savedOptions, Is.Not.Null);
        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.True);
            Assert.That(savedOptions!.ExportPath, Is.EqualTo(@"C:\Exports\Today"));
            Assert.That(savedOptions.ExportResultOptions.GenerateManifest, Is.True);
            Assert.That(savedOptions.ExportResultOptions.GenerateJsonSidecar, Is.True);
            Assert.That(savedOptions.ExportResultOptions.GenerateMarkdownSidecar, Is.False);
            Assert.That(savedOptions.ExportResultOptions.GenerateSchemaSummary, Is.True);
            Assert.That(savedOptions.ExportResultOptions.GenerateSchemaSnapshot, Is.True);
            Assert.That(savedOptions.ExportResultOptions.UseTimestamp, Is.True);
            Assert.That(savedOptions.ExportResultOptions.TimestampFormat, Is.EqualTo("yyyyMMdd"));
            Assert.That(savedOptions.ExportResultOptions.OverwriteStrategy, Is.EqualTo(OverwriteStrategy.Fail));
            Assert.That(savedOptions.ExportResultOptions.OpenOutputFolder, Is.True);
            Assert.That(savedOptions.ExportResultOptions.DiffSourceSnapshotPath, Is.EqualTo(@"C:\baseline.snapshot.json"));
            Assert.That(savedOptions.LastSelectedConnectionName, Is.EqualTo("Analytics"));
            Assert.That(savedOptions.LastSelectedProfileName, Is.EqualTo("Compact"));
            Assert.That(savedOptions.Redaction.Enabled, Is.True);
            Assert.That(savedOptions.Redaction.ReplacementText, Is.EqualTo("[MASKED]"));
            Assert.That(sut.StatusMessage, Is.EqualTo(statusMessageBeforeSave));
            Assert.That(sut.StatusKind, Is.EqualTo(statusKindBeforeSave));
            promptService.Received(1).Notify(StatusKind.Success, "已將目前選項儲存為預設值。");
            promptService.Received(1).Notify(Arg.Any<StatusKind>(), Arg.Any<string>());
        }
    }

    [Test]
    public async Task SaveDefaultsAsync_WhenUpdateIsRetried_AppliesSameUiValuesToLatestContent() {
        SchemaOptions loadedOptions = CreateSchemaOptions(@"C:\Exports", null, null, new ExportResultOptions());
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(loadedOptions));
        ExportWorkspace sut = CreateWorkspace(settingsService);
        SchemaOptions? savedOptions = null;
        settingsService.UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>()).Returns(call => {
            Func<SchemaOptions, SchemaOptions> update = call.Arg<Func<SchemaOptions, SchemaOptions>>();
            update(SettingsServiceStub.Clone(loadedOptions));
            sut.OutputPath = @"C:\ChangedWhileSaving";
            SchemaOptions latest = SettingsServiceStub.Clone(loadedOptions);
            latest.ExportResultOptions.DiffSourceSnapshotPath = @"C:\external.snapshot.json";
            savedOptions = update(latest);
            return Task.FromResult(savedOptions);
        });
        await sut.ReloadSettingsAsync();
        sut.OutputPath = @"C:\FromPage";

        await sut.SaveDefaultsAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(savedOptions?.ExportPath, Is.EqualTo(@"C:\FromPage"));
            Assert.That(savedOptions?.ExportResultOptions.DiffSourceSnapshotPath, Is.EqualTo(@"C:\external.snapshot.json"));
        }
    }

    [Test]
    public async Task SaveDefaultsAsync_WhenFileSetsExportResultOptionsToNull_Saves() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        string path = Path.Combine(directory.Path, "appsettings.json");
        await File.WriteAllTextAsync(path, """{ "Schema": { "ExportPath": "C:\\Exports" } }""");
        ExportWorkspace sut = CreateWorkspace(new JsonSettingsService(directory.Path));
        await sut.ReloadSettingsAsync();
        await File.WriteAllTextAsync(path, """{ "Schema": { "ExportPath": "C:\\Exports", "ExportResultOptions": null } }""");
        sut.GenerateManifest = true;

        bool result = await sut.SaveDefaultsAsync();

        SchemaOptions saved = await new JsonSettingsService(directory.Path).ReadAsync();
        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.True);
            Assert.That(saved.ExportResultOptions.GenerateManifest, Is.True);
        }
    }

    [Test]
    public async Task SaveDefaultsAsync_WhenLatestSettingsHaveExcelStyle_KeepsItInsteadOfResettingToDefault() {
        SchemaOptions initialOptions = CreateSchemaOptions(@"C:\Exports", null, null, new ExportResultOptions());
        SchemaOptions latestOptions = CreateSchemaOptions(@"C:\Exports", null, null, new ExportResultOptions());
        latestOptions.ExcelStyle = new ExcelStyleOptions {
            FontName = "Arial",
            FontSize = 12,
            HeaderBackgroundColor = "#1F4E79",
            ZebraEnabled = true,
            ZebraBackgroundColor = "#FCE4D6",
            PrimaryKeyBold = true
        };
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(initialOptions));
        settingsService.ReadAsync().Returns(Task.FromResult(latestOptions));
        SchemaOptions? savedOptions = null;
        settingsService.StubUpdate(options => savedOptions = options);
        ExportWorkspace sut = CreateWorkspace(settingsService);
        await sut.ReloadSettingsAsync();

        await sut.SaveDefaultsAsync();

        Assert.That(savedOptions, Is.Not.Null);
        using (Assert.EnterMultipleScope()) {
            Assert.That(savedOptions!.ExcelStyle.FontName, Is.EqualTo("Arial"));
            Assert.That(savedOptions.ExcelStyle.FontSize, Is.EqualTo(12));
            Assert.That(savedOptions.ExcelStyle.HeaderBackgroundColor, Is.EqualTo("#1F4E79"));
            Assert.That(savedOptions.ExcelStyle.ZebraEnabled, Is.True);
            Assert.That(savedOptions.ExcelStyle.ZebraBackgroundColor, Is.EqualTo("#FCE4D6"));
            Assert.That(savedOptions.ExcelStyle.PrimaryKeyBold, Is.True);
            Assert.That(savedOptions.ExcelStyle.HeaderBackgroundColor, Is.Not.EqualTo(new ExcelStyleOptions().HeaderBackgroundColor));
        }
    }

    [Test]
    public async Task ExportAsync_AfterSettingsReload_UsesLatestExcelStyleWithoutRestart() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        SchemaConnection connection = CreateConnection("Primary", null);
        SchemaOptions firstOptions = CreateSchemaOptions(
            directory.Path, null, null, new ExportResultOptions { UseTimestamp = false, OverwriteStrategy = OverwriteStrategy.Overwrite },
            connections: [connection]
        );
        firstOptions.ExcelStyle.HeaderBackgroundColor = "#1F4E79";
        SchemaOptions secondOptions = CreateSchemaOptions(
            directory.Path, null, null, new ExportResultOptions { UseTimestamp = false, OverwriteStrategy = OverwriteStrategy.Overwrite },
            connections: [connection]
        );
        secondOptions.ExcelStyle.HeaderBackgroundColor = "#C00000";
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(firstOptions));
        ExportWorkspace sut = CreateWorkspace(settingsService, CreateProviderFactory(connection));
        await sut.ReloadSettingsAsync();

        await sut.ExportAsync();
        string firstFill = ReadFirstSheetHeaderFill(sut.LastResult!.OutputFilePath);
        settingsService.LoadAsync().Returns(Task.FromResult(secondOptions));
        await sut.ReloadSettingsAsync();
        await sut.ExportAsync();
        string secondFill = ReadFirstSheetHeaderFill(sut.LastResult!.OutputFilePath);

        using (Assert.EnterMultipleScope()) {
            Assert.That(firstFill, Is.EqualTo("FF1F4E79"));
            Assert.That(secondFill, Is.EqualTo("FFC00000"));
        }
    }

    [Test]
    public async Task SaveDefaultsAsync_WhenSettingsChangedAfterLoad_KeepsLatestConnections() {
        SchemaOptions initialOptions = CreateSchemaOptions(@"C:\Exports", null, null, new ExportResultOptions());
        SchemaOptions latestOptions = CreateSchemaOptions(
            @"C:\Exports",
            null,
            null,
            new ExportResultOptions(),
            connections: [CreateConnection("Primary", null), CreateConnection("Added Later", null)]
        );
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(initialOptions));
        settingsService.ReadAsync().Returns(Task.FromResult(latestOptions));
        SchemaOptions? savedOptions = null;
        settingsService.StubUpdate(options => savedOptions = options);
        ExportWorkspace sut = CreateWorkspace(settingsService);
        await sut.ReloadSettingsAsync();

        await sut.SaveDefaultsAsync();

        Assert.That(savedOptions?.Connections.Select(x => x.Name), Is.EqualTo(new[] { "Primary", "Added Later" }));
    }

    [Test]
    public async Task SaveDefaultsAsync_WhenOutputPathIsWhitespace_DoesNotSaveAndWarns() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(CreateSchemaOptions(@"C:\Exports", null, null, new ExportResultOptions())));
        IPromptService promptService = Substitute.For<IPromptService>();
        ExportWorkspace sut = CreateWorkspace(settingsService, promptService: promptService);
        await sut.ReloadSettingsAsync();
        sut.OutputPath = "   ";

        bool result = await sut.SaveDefaultsAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.False);
            await settingsService.DidNotReceive().UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>());
            promptService.Received(1).Notify(StatusKind.Warning, "請先輸入匯出資料夾路徑。");
            await promptService.DidNotReceive().ShowMessageAsync(Arg.Any<string>(), Arg.Any<string>());
        }
    }

    [Test]
    public async Task SaveDefaultsAsync_WhenSaveFailsValidation_NotifiesWarning() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        SchemaOptions options = CreateSchemaOptions(@"C:\Exports", null, null, new ExportResultOptions());
        settingsService.LoadAsync().Returns(Task.FromResult(options));
        settingsService.ReadAsync().Returns(Task.FromResult(options));
        settingsService.UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>()).Returns(Task.FromException<SchemaOptions>(new ExportValidationException("設定檔格式無效")));
        IPromptService promptService = Substitute.For<IPromptService>();
        ExportWorkspace sut = CreateWorkspace(settingsService, promptService: promptService);
        await sut.ReloadSettingsAsync();

        bool result = await sut.SaveDefaultsAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.False);
            promptService.Received(1).Notify(StatusKind.Warning, "設定檔格式無效");
            promptService.Received(1).Notify(Arg.Any<StatusKind>(), Arg.Any<string>());
            await promptService.DidNotReceive().ShowMessageAsync(Arg.Any<string>(), Arg.Any<string>());
        }
    }

    [Test]
    public async Task SaveDefaultsAsync_WhenSaveFailsWithIOException_NotifiesError() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        SchemaOptions options = CreateSchemaOptions(@"C:\Exports", null, null, new ExportResultOptions());
        settingsService.LoadAsync().Returns(Task.FromResult(options));
        settingsService.ReadAsync().Returns(Task.FromResult(options));
        settingsService.UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>()).Returns(Task.FromException<SchemaOptions>(new IOException("磁碟已滿")));
        IPromptService promptService = Substitute.For<IPromptService>();
        ExportWorkspace sut = CreateWorkspace(settingsService, promptService: promptService);
        await sut.ReloadSettingsAsync();

        bool result = await sut.SaveDefaultsAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.False);
            promptService.Received(1).Notify(StatusKind.Error, "無法儲存設定：磁碟已滿");
            promptService.Received(1).Notify(Arg.Any<StatusKind>(), Arg.Any<string>());
        }
    }

    [Test]
    public async Task OpenOutputFolder_WhenOutputPathIsBlank_NotifiesWarning() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(CreateSchemaOptions(@"C:\Exports", null, null, new ExportResultOptions())));
        IOutputFolderLauncher launcher = Substitute.For<IOutputFolderLauncher>();
        IPromptService promptService = Substitute.For<IPromptService>();
        ExportWorkspace sut = CreateWorkspace(settingsService, launcher: launcher, promptService: promptService);
        await sut.ReloadSettingsAsync();
        sut.OutputPath = " ";

        sut.OpenOutputFolder();

        using (Assert.EnterMultipleScope()) {
            promptService.Received(1).Notify(StatusKind.Warning, "請先輸入匯出資料夾路徑。");
            launcher.DidNotReceive().Open(Arg.Any<string>());
        }
    }

    [Test]
    public async Task OpenOutputFolder_WhenLauncherFails_NotifiesError() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(CreateSchemaOptions(directory.Path, null, null, new ExportResultOptions())));
        IOutputFolderLauncher launcher = Substitute.For<IOutputFolderLauncher>();
        launcher.When(x => x.Open(Arg.Any<string>())).Do(_ => throw new InvalidOperationException("找不到檔案總管"));
        IPromptService promptService = Substitute.For<IPromptService>();
        ExportWorkspace sut = CreateWorkspace(settingsService, launcher: launcher, promptService: promptService);
        await sut.ReloadSettingsAsync();

        sut.OpenOutputFolder();

        promptService.Received(1).Notify(StatusKind.Error, "無法開啟輸出資料夾：找不到檔案總管");
    }

    [Test]
    public async Task OpenLastResultFolder_WhenLauncherFails_NotifiesError() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        SchemaConnection connection = CreateConnection("Primary", null);
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(CreateSchemaOptions(directory.Path, null, null, new ExportResultOptions(), connections: [connection])));
        IOutputFolderLauncher launcher = Substitute.For<IOutputFolderLauncher>();
        IPromptService promptService = Substitute.For<IPromptService>();
        ExportWorkspace sut = CreateWorkspace(settingsService, CreateProviderFactory(connection), launcher: launcher, promptService: promptService);
        await sut.ReloadSettingsAsync();
        await sut.ExportAsync();
        launcher.When(x => x.Open(Arg.Any<string>())).Do(_ => throw new InvalidOperationException("找不到檔案總管"));

        sut.OpenLastResultFolder();

        promptService.Received(1).Notify(StatusKind.Error, "無法開啟輸出資料夾：找不到檔案總管");
    }

    [Test]
    public async Task ReloadSettingsAsync_WhenLastSelectedNamesExist_RestoresMatchingSelections() {
        SchemaOptions loadedOptions = CreateSchemaOptions(
            exportPath: @"C:\Exports",
            lastSelectedConnectionName: "Analytics",
            lastSelectedProfileName: "Compact",
            exportResultOptions: new ExportResultOptions(),
            exportProfiles: [CreateProfile("Default"), CreateProfile("Full"), CreateProfile("Compact")]
        );
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(loadedOptions));
        ExportWorkspace sut = CreateWorkspace(settingsService);

        await sut.ReloadSettingsAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.SelectedConnection?.Name, Is.EqualTo("Analytics"));
            Assert.That(sut.SelectedProfile?.Name, Is.EqualTo("Compact"));
        }
    }

    [Test]
    public async Task ReloadSettingsAsync_DiffSourceSnapshotPathInSettings_IsClearedOnLoad() {
        SchemaOptions loadedOptions = CreateSchemaOptions(
            @"C:\Exports",
            null,
            null,
            new ExportResultOptions { DiffSourceSnapshotPath = @"C:\baseline.snapshot.json" }
        );
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(loadedOptions));
        ExportWorkspace sut = CreateWorkspace(settingsService);

        await sut.ReloadSettingsAsync();

        Assert.That(sut.DiffSourceSnapshotPath, Is.Null);
    }

    [Test]
    public async Task ReloadSettingsAsync_WhenSettingsCannotBeLoaded_ExposesLoadErrorAndBlocksExport() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromException<SchemaOptions>(new InvalidOperationException("appsettings.json 格式無效")));
        ExportWorkspace sut = CreateWorkspace(settingsService);

        await sut.ReloadSettingsAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.LoadError, Does.Contain("appsettings.json 格式無效"));
            Assert.That(sut.StatusKind, Is.EqualTo(StatusKind.Error));
            Assert.That(sut.CanExport, Is.False);
        }
    }

    [Test]
    public async Task SelectConnection_WhenConnectionProfileIsMissing_FallsBackToFirstProfileWithWarning() {
        SchemaOptions loadedOptions = CreateSchemaOptions(
            @"C:\Exports",
            null,
            null,
            new ExportResultOptions(),
            connections: [CreateConnection("Primary", "Default"), CreateConnection("Broken", "Removed")]
        );
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(loadedOptions));
        ExportWorkspace sut = CreateWorkspace(settingsService);
        await sut.ReloadSettingsAsync();

        sut.SelectConnection("Broken");

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.SelectedProfile?.Name, Is.EqualTo("Default"));
            Assert.That(sut.StatusKind, Is.EqualTo(StatusKind.Warning));
            Assert.That(sut.StatusMessage, Does.Contain("Removed"));
        }
    }

    [Test]
    public async Task ExportAsync_WhenExportSucceeds_ExposesResultAndRequestedOverrides() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        SchemaConnection connection = CreateConnection("Primary", null);
        SchemaOptions loadedOptions = CreateSchemaOptions(directory.Path, null, null, new ExportResultOptions(), connections: [connection]);
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(loadedOptions));
        IDatabaseSchemaProviderFactory providerFactory = CreateProviderFactory(connection);
        IOutputFolderLauncher launcher = Substitute.For<IOutputFolderLauncher>();
        ExportWorkspace sut = CreateWorkspace(settingsService, providerFactory, launcher: launcher);
        await sut.ReloadSettingsAsync();
        sut.GenerateSchemaSummary = true;
        sut.UseTimestamp = false;
        sut.OpenOutputFolderAfterExport = true;

        await sut.ExportAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.LastResult, Is.Not.Null);
            Assert.That(File.Exists(sut.LastResult!.OutputFilePath), Is.True);
            Assert.That(sut.LastResult.SchemaSummaryFilePath, Is.Not.Null);
            Assert.That(sut.ProgressPercent, Is.EqualTo(100));
            Assert.That(sut.IsExporting, Is.False);
            Assert.That(sut.StatusMessage, Does.StartWith("匯出完成"));
            launcher.Received(1).Open(sut.LastResult.OutputDirectoryPath);
        }
    }

    [Test]
    public async Task ExportAsync_WhenConnectionFails_ShowsRedactedErrorDialogAfterExportEnds() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        SchemaConnection connection = new() {
            Name = "Primary",
            ConnectionString = "Server=db;Database=App;Password=Secret123;"
        };
        SchemaOptions loadedOptions = CreateSchemaOptions(directory.Path, null, null, new ExportResultOptions(), connections: [connection]);
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(loadedOptions));
        IDatabaseSchemaProviderFactory providerFactory = Substitute.For<IDatabaseSchemaProviderFactory>();
        providerFactory.LoadObjectsAsync(connection.DatabaseType, connection.ConnectionString, Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<DatabaseObjectSchema>>>(_ => throw new TimeoutException($"timeout for {connection.ConnectionString}"));
        IPromptService promptService = Substitute.For<IPromptService>();
        ExportWorkspace sut = CreateWorkspace(settingsService, providerFactory, promptService);
        string? shownMessage = null;
        bool isExportingWhenShown = true;
        StatusKind? statusKindWhenShown = null;
        promptService.ShowMessageAsync("連線錯誤", Arg.Any<string>()).Returns(callInfo => {
            shownMessage = callInfo.ArgAt<string>(1);
            isExportingWhenShown = sut.IsExporting;
            statusKindWhenShown = sut.StatusKind;
            return Task.FromResult(true);
        });
        await sut.ReloadSettingsAsync();

        await sut.ExportAsync();

        using (Assert.EnterMultipleScope()) {
            await promptService.Received(1).ShowMessageAsync("連線錯誤", Arg.Any<string>());
            Assert.That(shownMessage, Is.Not.Null);
            Assert.That(shownMessage, Does.Not.Contain("Secret123"));
            Assert.That(isExportingWhenShown, Is.False);
            Assert.That(statusKindWhenShown, Is.EqualTo(StatusKind.Error));
            Assert.That(sut.StatusMessage, Does.Not.Contain("Secret123"));
            Assert.That(sut.StatusKind, Is.EqualTo(StatusKind.Error));
            Assert.That(sut.IsExporting, Is.False);
            Assert.That(sut.LastResult, Is.Null);
        }
    }

    [Test]
    public async Task ExportAsync_WhenOutputFileAlreadyExistsAndOverwriteFails_ShowsOutputErrorDialog() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        SchemaConnection connection = CreateConnection("Primary", null);
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(CreateSchemaOptions(directory.Path, null, null, new ExportResultOptions(), connections: [connection])));
        IPromptService promptService = Substitute.For<IPromptService>();
        ExportWorkspace sut = CreateWorkspace(settingsService, CreateProviderFactory(connection), promptService);
        await sut.ReloadSettingsAsync();
        sut.UseTimestamp = false;
        await sut.ExportAsync();
        promptService.ClearReceivedCalls();
        sut.OverwriteStrategy = OverwriteStrategy.Fail;

        await sut.ExportAsync();

        using (Assert.EnterMultipleScope()) {
            await promptService.Received(1).ShowMessageAsync("輸出錯誤", Arg.Is<string>(message => message.Contains("輸出檔案已存在", StringComparison.Ordinal)));
            Assert.That(sut.StatusKind, Is.EqualTo(StatusKind.Error));
            Assert.That(sut.IsExporting, Is.False);
        }
    }

    [Test]
    public async Task ExportAsync_WhenUnexpectedExceptionOccurs_ShowsUnexpectedErrorDialog() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        SchemaConnection connection = new() {
            Name = "Primary",
            ConnectionString = "Server=db;Database=App;Password=Secret123;"
        };
        SchemaOptions loadedOptions = CreateSchemaOptions(directory.Path, null, null, new ExportResultOptions(), connections: [connection]);
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(loadedOptions));
        IDatabaseSchemaProviderFactory providerFactory = Substitute.For<IDatabaseSchemaProviderFactory>();
        providerFactory.LoadObjectsAsync(connection.DatabaseType, connection.ConnectionString, Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<DatabaseObjectSchema>>>(_ => throw new FormatException($"unexpected {connection.ConnectionString}"));
        IPromptService promptService = Substitute.For<IPromptService>();
        ExportWorkspace sut = CreateWorkspace(settingsService, providerFactory, promptService);
        await sut.ReloadSettingsAsync();

        await sut.ExportAsync();

        using (Assert.EnterMultipleScope()) {
            await promptService.Received(1).ShowMessageAsync(
                "未預期錯誤",
                Arg.Is<string>(message => message.StartsWith("匯出時發生未預期的錯誤：", StringComparison.Ordinal) && !message.Contains("Secret123"))
            );
            Assert.That(sut.StatusKind, Is.EqualTo(StatusKind.Error));
            Assert.That(sut.StatusMessage, Is.EqualTo("匯出時發生未預期的錯誤。"));
            Assert.That(sut.IsExporting, Is.False);
        }
    }

    [Test]
    public async Task ExportAsync_WhenOutputPathIsBlank_NotifiesWarningWithoutDialog() {
        SchemaConnection connection = CreateConnection("Primary", null);
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(CreateSchemaOptions("", null, null, new ExportResultOptions(), connections: [connection])));
        IPromptService promptService = Substitute.For<IPromptService>();
        ExportWorkspace sut = CreateWorkspace(settingsService, CreateProviderFactory(connection), promptService);
        await sut.ReloadSettingsAsync();
        sut.OutputPath = " ";

        await sut.ExportAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.StatusKind, Is.EqualTo(StatusKind.Warning));
            Assert.That(sut.StatusMessage, Is.EqualTo("請輸入匯出資料夾路徑。"));
            promptService.Received(1).Notify(StatusKind.Warning, "請輸入匯出資料夾路徑。");
            await promptService.DidNotReceive().ShowMessageAsync(Arg.Any<string>(), Arg.Any<string>());
        }
    }

    [Test]
    public async Task ExportAsync_WhenNoConnectionIsSelected_NotifiesWarningWithoutDialog() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        SchemaOptions options = CreateSchemaOptions(@"C:\Exports", null, null, new ExportResultOptions(), connections: []);
        settingsService.LoadAsync().Returns(Task.FromResult(options));
        IPromptService promptService = Substitute.For<IPromptService>();
        ExportWorkspace sut = CreateWorkspace(settingsService, promptService: promptService);
        await sut.ReloadSettingsAsync();

        await sut.ExportAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.StatusKind, Is.EqualTo(StatusKind.Warning));
            promptService.Received(1).Notify(StatusKind.Warning, "請先選擇連線設定。");
            await promptService.DidNotReceive().ShowMessageAsync(Arg.Any<string>(), Arg.Any<string>());
        }
    }

    [Test]
    public async Task CancelExport_WhileProviderIsLoading_EndsWithCanceledStatus() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        SchemaConnection connection = CreateConnection("Primary", null);
        SchemaOptions loadedOptions = CreateSchemaOptions(directory.Path, null, null, new ExportResultOptions(), connections: [connection]);
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(loadedOptions));
        IDatabaseSchemaProviderFactory providerFactory = Substitute.For<IDatabaseSchemaProviderFactory>();
        TaskCompletionSource loadingStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        providerFactory.LoadObjectsAsync(connection.DatabaseType, connection.ConnectionString, Arg.Any<CancellationToken>())
            .Returns(async callInfo => {
                loadingStarted.SetResult();
                await Task.Delay(Timeout.Infinite, callInfo.Arg<CancellationToken>());
                return (IReadOnlyList<DatabaseObjectSchema>)[];
            });
        ExportWorkspace sut = CreateWorkspace(settingsService, providerFactory);
        await sut.ReloadSettingsAsync();

        Task exportTask = sut.ExportAsync();
        await loadingStarted.Task;
        sut.CancelExport();
        await exportTask;

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.IsExporting, Is.False);
            Assert.That(sut.StatusKind, Is.EqualTo(StatusKind.Warning));
            Assert.That(sut.StatusMessage, Does.StartWith("匯出已取消"));
        }
    }

    [Test]
    public async Task SaveDefaultsAsync_WhenFileOnDiskFailsValidation_StillSavesMergedOptions() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(CreateSchemaOptions(@"C:\Exports", null, null, new ExportResultOptions())));
        settingsService.ReadAsync().Returns(Task.FromResult(CreateSchemaOptions(@"C:\Exports", null, null, new ExportResultOptions())));
        settingsService.StubUpdate(_ => { });
        ExportWorkspace sut = CreateWorkspace(settingsService);
        await sut.ReloadSettingsAsync();

        bool result = await sut.SaveDefaultsAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.True);
            await settingsService.Received(1).LoadAsync();
            await settingsService.Received(1).UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>());
        }
    }

    [Test]
    public async Task CancelExport_AfterExportCompleted_DoesNothing() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        SchemaConnection connection = CreateConnection("Primary", null);
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(CreateSchemaOptions(directory.Path, null, null, new ExportResultOptions(), connections: [connection])));
        ExportWorkspace sut = CreateWorkspace(settingsService, CreateProviderFactory(connection));
        await sut.ReloadSettingsAsync();
        await sut.ExportAsync();
        string statusAfterExport = sut.StatusMessage;

        sut.CancelExport();

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.IsCancellationRequested, Is.False);
            Assert.That(sut.StatusMessage, Is.EqualTo(statusAfterExport));
        }
    }

    [Test]
    public async Task CanExport_WhenOutputPathIsBlank_ReturnsFalse() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(CreateSchemaOptions(@"C:\Exports", null, null, new ExportResultOptions())));
        ExportWorkspace sut = CreateWorkspace(settingsService);
        await sut.ReloadSettingsAsync();

        sut.OutputPath = " ";

        Assert.That(sut.CanExport, Is.False);
    }

    private static string ReadFirstSheetHeaderFill(string workbookPath) {
        // 以複本開啟，避免鎖定輸出檔而使暫存目錄無法刪除。
        using MemoryStream copy = new(File.ReadAllBytes(workbookPath));
        using XLWorkbook workbook = new(copy);

        return workbook.Worksheet("資料表清單").Cell("A1").Style.Fill.BackgroundColor.Color.ToArgb().ToString("X8");
    }

    [Test]
    public async Task BrowseOutputPathAsync_WhenFolderIsPicked_UpdatesOutputPath() {
        IFileDialogService fileDialogService = Substitute.For<IFileDialogService>();
        FolderPickerOptions? received = null;
        fileDialogService.PickFolderAsync(Arg.Do<FolderPickerOptions>(x => received = x), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<string?>(@"C:\Picked"));
        ExportWorkspace sut = CreateWorkspace(Substitute.For<ISettingsService>(), fileDialogService: fileDialogService);
        sut.OutputPath = @"C:\Current";

        await sut.BrowseOutputPathAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.OutputPath, Is.EqualTo(@"C:\Picked"));
            Assert.That(received?.InitialDirectory, Is.EqualTo(@"C:\Current"));
        }
    }

    [TestCase(@"C:\Snapshots\old.snapshot.json", @"C:\Snapshots")]
    [TestCase(null, @"C:\Current")]
    public async Task BrowseDiffSourceSnapshotAsync_Always_PassesSnapshotFilterAndContainingFolderAsync(
        string? currentSnapshot,
        string expectedDirectory
    ) {
        IFileDialogService fileDialogService = Substitute.For<IFileDialogService>();
        FilePickerOptions? received = null;
        fileDialogService.PickFileAsync(Arg.Do<FilePickerOptions>(x => received = x), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<string?>(null));
        ExportWorkspace sut = CreateWorkspace(Substitute.For<ISettingsService>(), fileDialogService: fileDialogService);
        sut.OutputPath = @"C:\Current";
        sut.DiffSourceSnapshotPath = currentSnapshot;

        await sut.BrowseDiffSourceSnapshotAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.DiffSourceSnapshotPath, Is.EqualTo(currentSnapshot));
            Assert.That(received?.InitialDirectory, Is.EqualTo(expectedDirectory));
            Assert.That(
                received?.Filters.Select(x => $"{x.Description}|{string.Join(';', x.Extensions)}"),
                Is.EqualTo(new[] { "Schema Snapshot (*.snapshot.json)|.snapshot.json", "All Files (*.*)|" })
            );
        }
    }

    [TestCase("success")]
    [TestCase("failure")]
    [TestCase("cancel")]
    public async Task ExportAsync_WhenExportEnds_ReleasesExportLeaseAsync(string outcome) {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        BusyCoordinator coordinator = new();
        int activeDuringExport = 0;
        ExportWorkspace? sut = null;
        IDatabaseSchemaProviderFactory providerFactory = CreateLeaseProviderFactory(async token => {
            activeDuringExport = coordinator.ActiveOperationCount;
            if (outcome == "failure") {
                throw new TimeoutException("timeout");
            }

            if (outcome == "cancel") {
                sut!.CancelExport();
                await Task.Delay(Timeout.Infinite, token);
            }
        });
        sut = await CreateInitializedWorkspaceAsync(directory.Path, providerFactory, coordinator);

        await sut.ExportAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(activeDuringExport, Is.EqualTo(1));
            Assert.That(coordinator.ActiveOperationCount, Is.Zero);
            Assert.That(sut.IsExporting, Is.False);
        }
    }

    [Test]
    public async Task ExportAsync_WhenLeaseIsCanceled_CancelsExportAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        BusyCoordinator coordinator = new();
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        IDatabaseSchemaProviderFactory providerFactory = CreateLeaseProviderFactory(async token => {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
        });
        ExportWorkspace sut = await CreateInitializedWorkspaceAsync(directory.Path, providerFactory, coordinator);

        Task export = sut.ExportAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        coordinator.StopAccepting();
        await export.WaitAsync(TimeSpan.FromSeconds(10));

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.StatusMessage, Is.EqualTo("匯出已取消，輸出資料夾中可能留有未完成的檔案。"));
            Assert.That(coordinator.ActiveOperationCount, Is.Zero);
        }
    }

    [Test]
    public async Task ExportAsync_WhenCoordinatorStoppedAccepting_ShowsCanceledWithoutStartingAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        BusyCoordinator coordinator = new();
        bool isStarted = false;
        IDatabaseSchemaProviderFactory providerFactory = CreateLeaseProviderFactory(_ => {
            isStarted = true;
            return Task.CompletedTask;
        });
        ExportWorkspace sut = await CreateInitializedWorkspaceAsync(directory.Path, providerFactory, coordinator);
        coordinator.StopAccepting();

        await sut.ExportAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(isStarted, Is.False);
            Assert.That(sut.StatusMessage, Is.EqualTo("匯出已取消，輸出資料夾中可能留有未完成的檔案。"));
            Assert.That(sut.IsExporting, Is.False);
        }
    }

    [TestCase("success")]
    [TestCase("failure")]
    [TestCase("cancel")]
    public async Task ExportAsync_WhileExporting_TracksNamedOperationAndPreventsSleepAsync(string outcome) {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        BusyCoordinator coordinator = new();
        using ExportSleepPreventionService sleepPrevention = new(coordinator, NullLogger<SleepPreventionGuard>.Instance);
        await sleepPrevention.StartAsync(CancellationToken.None);
        IReadOnlyList<string> namesDuringExport = [];
        bool isKeyActiveDuringExport = false;
        bool isPreventingSleepDuringExport = false;
        ExportWorkspace? sut = null;
        IDatabaseSchemaProviderFactory providerFactory = CreateLeaseProviderFactory(async token => {
            namesDuringExport = [.. coordinator.GetActivity().TrackedOperations.Select(x => x.DisplayName)];
            isKeyActiveDuringExport = coordinator.IsKeyActive("export");
            isPreventingSleepDuringExport = sleepPrevention.IsPreventingSleep;
            if (outcome == "failure") {
                throw new TimeoutException("timeout");
            }

            if (outcome == "cancel") {
                sut!.CancelExport();
                await Task.Delay(Timeout.Infinite, token);
            }
        });
        sut = await CreateInitializedWorkspaceAsync(directory.Path, providerFactory, coordinator);

        await sut.ExportAsync();

        using (Assert.EnterMultipleScope()) {
            Assert.That(namesDuringExport, Is.EqualTo(new[] { "匯出資料庫結構" }));
            Assert.That(isKeyActiveDuringExport, Is.True);
            Assert.That(isPreventingSleepDuringExport, Is.True);
            Assert.That(coordinator.GetActivity().TrackedOperations, Is.Empty);
            Assert.That(sleepPrevention.IsPreventingSleep, Is.False);
        }
    }

    [Test]
    public async Task ExportAsync_WhileExporting_ReportsProgressToTrackedOperationAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        BusyCoordinator coordinator = new();
        TrackedOperationSnapshot? snapshot = null;
        IDatabaseSchemaProviderFactory providerFactory = CreateLeaseProviderFactory(_ => {
            snapshot = coordinator.GetActivity().TrackedOperations.Single();
            return Task.CompletedTask;
        });
        ExportWorkspace sut = await CreateInitializedWorkspaceAsync(directory.Path, providerFactory, coordinator);
        SynchronizationContext? previous = SynchronizationContext.Current;
        // Progress<T> 投遞到建立當下的同步內容；就地執行使讀取物件清單時的進度確定已送達。
        SynchronizationContext.SetSynchronizationContext(new InlineSynchronizationContext());
        Task export;
        try {
            export = sut.ExportAsync();
        } finally {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        await export;

        using (Assert.EnterMultipleScope()) {
            Assert.That(snapshot?.Percent, Is.EqualTo(10));
            Assert.That(snapshot?.Detail, Is.EqualTo("正在連線資料庫並載入物件清單..."));
        }
    }

    [Test]
    public async Task ExportAsync_WhenProgressArrivesAfterExportEnded_KeepsStatusAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        BusyCoordinator coordinator = new();
        ExportWorkspace sut = await CreateInitializedWorkspaceAsync(
            directory.Path,
            CreateLeaseProviderFactory(_ => Task.CompletedTask),
            coordinator
        );
        QueuedSynchronizationContext context = new();
        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        Task export;
        try {
            // Progress<T> 把回報投遞到建立當下的同步內容；先佇列起來，匯出結束後才送達。
            export = sut.ExportAsync();
            context.RunUntilCompleted(export);
        } finally {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        string statusAtEnd = sut.StatusMessage;

        Assert.That(context.DeferredCount, Is.Positive);
        Assert.DoesNotThrow(context.RunDeferred);
        Assert.That(sut.StatusMessage, Is.EqualTo(statusAtEnd));
    }

    private static async Task<ExportWorkspace> CreateInitializedWorkspaceAsync(
        string exportPath,
        IDatabaseSchemaProviderFactory providerFactory,
        IBusyCoordinator busyCoordinator
    ) {
        SchemaOptions options = CreateSchemaOptions(
            exportPath,
            null,
            null,
            new ExportResultOptions(),
            connections: [CreateConnection("Primary", null)]
        );
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(options));
        ExportWorkspace workspace = CreateWorkspace(settingsService, providerFactory, busyCoordinator: busyCoordinator);
        await workspace.ReloadSettingsAsync();

        return workspace;
    }

    private static IDatabaseSchemaProviderFactory CreateLeaseProviderFactory(Func<CancellationToken, Task> onLoad) {
        IDatabaseSchemaProviderFactory providerFactory = Substitute.For<IDatabaseSchemaProviderFactory>();
        providerFactory.LoadObjectsAsync(Arg.Any<DatabaseType>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(async callInfo => {
                await onLoad(callInfo.Arg<CancellationToken>());
                return (IReadOnlyList<DatabaseObjectSchema>)[];
            });
        providerFactory.LoadDetailsAsync(
            Arg.Any<DatabaseType>(),
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<DatabaseObjectSchema>>(),
            Arg.Any<CancellationToken>()
        ).Returns(Task.FromResult(new DatabaseSchemaDetails { Columns = [], Indexes = [], Routines = [], Diagnostics = [] }));

        return providerFactory;
    }

    private static ExportWorkspace CreateWorkspace(
        ISettingsService settingsService,
        IDatabaseSchemaProviderFactory? providerFactory = null,
        IPromptService? promptService = null,
        IOutputFolderLauncher? launcher = null,
        IFileDialogService? fileDialogService = null,
        IBusyCoordinator? busyCoordinator = null
    ) {
        IOutputFolderLauncher resolvedLauncher = launcher ?? Substitute.For<IOutputFolderLauncher>();
        SchemaExportOrchestrator exportOrchestrator = new(
            providerFactory ?? Substitute.For<IDatabaseSchemaProviderFactory>(),
            Substitute.For<ILogger<SchemaExportOrchestrator>>(),
            new SchemaSnapshotBuilder(),
            new SchemaSnapshotDiffService(),
            resolvedLauncher
        );
        IBusyCoordinator resolvedCoordinator = busyCoordinator ?? new BusyCoordinator();
        return new ExportWorkspace(
            settingsService,
            exportOrchestrator,
            new SchemaExportRequestResolver(),
            promptService ?? Substitute.For<IPromptService>(),
            fileDialogService ?? Substitute.For<IFileDialogService>(),
            resolvedLauncher,
            resolvedCoordinator,
            (IOperationTracker)resolvedCoordinator
        );
    }

    private static IDatabaseSchemaProviderFactory CreateProviderFactory(SchemaConnection connection) {
        IDatabaseSchemaProviderFactory providerFactory = Substitute.For<IDatabaseSchemaProviderFactory>();
        IReadOnlyList<DatabaseObjectSchema> objects = [
            new DatabaseObjectSchema {
                SchemaName = "dbo",
                ObjectName = "Users",
                ObjectType = "TABLE",
                ObjectDescription = "User table"
            }
        ];
        providerFactory.LoadObjectsAsync(connection.DatabaseType, connection.ConnectionString, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(objects));
        providerFactory.LoadDetailsAsync(
            connection.DatabaseType,
            connection.ConnectionString,
            Arg.Any<IReadOnlyList<DatabaseObjectSchema>>(),
            Arg.Any<CancellationToken>()
        ).Returns(Task.FromResult(new DatabaseSchemaDetails {
            Columns = [
                new DatabaseColumnSchema {
                    SchemaName = "dbo",
                    ObjectName = "Users",
                    ObjectType = "TABLE",
                    ColumnName = "Id",
                    ColumnType = "int",
                    IsNullable = "NO",
                    IsPrimaryKey = "YES",
                    IsIdentity = "YES",
                    ColumnOrder = 1
                }
            ],
            Indexes = [],
            Routines = [],
            Relationships = []
        }));
        return providerFactory;
    }

    private static SchemaOptions CreateSchemaOptions(
        string exportPath,
        string? lastSelectedConnectionName,
        string? lastSelectedProfileName,
        ExportResultOptions exportResultOptions,
        IReadOnlyList<SchemaConnection>? connections = null,
        IReadOnlyList<ExportProfile>? exportProfiles = null
    ) {
        return new SchemaOptions {
            ExportPath = exportPath,
            Connections = connections ?? [
                CreateConnection("Primary", "Default"),
                CreateConnection("Analytics", "Compact")
            ],
            LastSelectedConnectionName = lastSelectedConnectionName,
            ExportProfiles = exportProfiles ?? [
                CreateProfile("Default"),
                CreateProfile("Compact")
            ],
            LastSelectedProfileName = lastSelectedProfileName,
            ExportResultOptions = exportResultOptions
        };
    }

    private static SchemaConnection CreateConnection(string name, string? exportProfileName) {
        return new SchemaConnection {
            Name = name,
            ConnectionString = $"Server={name};Database=SchemaExporter;",
            ExportProfileName = exportProfileName
        };
    }

    private static ExportProfile CreateProfile(string name) {
        return new ExportProfile {
            Name = name
        };
    }

    private sealed class InlineSynchronizationContext : SynchronizationContext {
        public override void Post(SendOrPostCallback d, object? state) {
            SynchronizationContext? previous = Current;
            SetSynchronizationContext(this);
            try {
                d(state);
            } finally {
                SetSynchronizationContext(previous);
            }
        }
    }

    // 進度回報另外佇列、其餘延續立即依序執行，使進度確定在匯出結束後才送達。
    private sealed class QueuedSynchronizationContext : SynchronizationContext {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> continuations = [];
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> deferred = new();

        public int DeferredCount => deferred.Count;

        public override void Post(SendOrPostCallback d, object? state) {
            if (d.Target is IProgress<ExportProgress>) {
                deferred.Enqueue((d, state));
            } else {
                continuations.Add((d, state));
            }
        }

        public void RunUntilCompleted(Task task) {
            Stopwatch elapsed = Stopwatch.StartNew();
            while (!task.IsCompleted && elapsed.Elapsed < TimeSpan.FromSeconds(10)) {
                if (continuations.TryTake(out (SendOrPostCallback Callback, object? State) item, 50)) {
                    item.Callback(item.State);
                }
            }

            Assert.That(task.IsCompleted, Is.True);
        }

        public void RunDeferred() {
            while (deferred.TryDequeue(out (SendOrPostCallback Callback, object? State) item)) {
                item.Callback(item.State);
            }
        }
    }
}
