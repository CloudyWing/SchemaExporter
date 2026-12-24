using System.Text.Json;
using System.Text.Json.Nodes;
using System.IO.Compression;
using System.Xml.Linq;
using ClosedXML.Excel;
using CloudyWing.SchemaExporter.Core;
using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Core.Exporting.CommentSql;
using CloudyWing.SchemaExporter.Core.Exporting.Snapshots;
using CloudyWing.SchemaExporter.Core.SchemaProviders;
using CloudyWing.SchemaExporter.Infrastructure.Configuration;
using CloudyWing.SpreadsheetExporter;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace CloudyWing.SchemaExporter.Cli.Tests;

[TestFixture]
public sealed class CliRunnerTests {
    private static readonly JsonSerializerOptions snapshotJsonOptions = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    [OneTimeSetUp]
    public void OneTimeSetUp() {
        SpreadsheetExporterBootstrapper.Configure();
    }

    [Test]
    public async Task RunAsync_WhenHelpIsRequested_ReturnsSuccessCode() {
        CliRunner sut = CreateRunner();

        int result = await RunWithConsoleCaptureAsync(sut, ["--help"]);

        Assert.That(result, Is.EqualTo((int)CliExitCode.Success));
    }

    [Test]
    public async Task RunAsync_WhenArgumentIsInvalid_ReturnsArgumentErrorCode() {
        CliRunner sut = CreateRunner();

        int result = await RunWithConsoleCaptureAsync(sut, ["export", "--unknown"]);

        Assert.That(result, Is.EqualTo((int)CliExitCode.ArgumentError));
    }

    [Test]
    public async Task RunAsync_WhenWorkflowExceptionOccurs_ReturnsWorkflowErrorCode() {
        CliRunner sut = CreateRunner();

        int result = await RunWithConsoleCaptureAsync(sut, [
            "diff",
            "--left",
            @"C:\Missing\left.snapshot.json",
            "--right",
            @"C:\Missing\right.snapshot.json"
        ]);

        Assert.That(result, Is.EqualTo((int)CliExitCode.WorkflowError));
    }

    [Test]
    public async Task RunAsync_WhenExportArtifactsAreRequested_WritesWorkbookAndArtifacts() {
        string temporaryDirectory = CreateTemporaryDirectory();
        IDatabaseSchemaProviderFactory providerFactory = Substitute.For<IDatabaseSchemaProviderFactory>();
        SchemaConnection connection = new() {
            Name = "Primary",
            DatabaseType = DatabaseType.SqlServer,
            ConnectionString = "Server=.;Database=Inline;"
        };
        DatabaseSchemaExport schemaExport = CreateSchemaExport();
        SetupProviderFactory(providerFactory, connection, schemaExport);
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        string outputDirectory = Path.Combine(temporaryDirectory, "exports");
        settingsService.LoadAsync().Returns(Task.FromResult(CreateSchemaOptions(temporaryDirectory, connection)));
        CliRunner sut = CreateRunner(settingsService, providerFactory);

        try {
            int result = await RunWithConsoleCaptureAsync(sut, [
                "export",
                "--connection",
                connection.Name,
                "--output",
                outputDirectory,
                "--manifest",
                "--json-sidecar",
                "--markdown-sidecar",
                "--schema-summary",
                "--snapshot",
                "--no-timestamp",
                "--no-open-output-folder"
            ]);

            string workbookPath = Path.Combine(
                outputDirectory,
                $"TableSchema_{connection.Name}{SpreadsheetManager.CreateDocument().FileNameExtension}"
            );
            string manifestPath = Path.Combine(outputDirectory, "TableSchema_Primary.manifest.json");
            string jsonSidecarPath = Path.Combine(outputDirectory, "TableSchema_Primary.schema.json");
            string markdownSidecarPath = Path.Combine(outputDirectory, "TableSchema_Primary.schema.md");
            string schemaSummaryPath = Path.Combine(outputDirectory, "TableSchema_Primary.schema-summary.md");
            string snapshotPath = Path.Combine(outputDirectory, "TableSchema_Primary.snapshot.json");

            Assert.That(result, Is.EqualTo((int)CliExitCode.Success));
            using (Assert.EnterMultipleScope()) {
                Assert.That(File.Exists(workbookPath), Is.True);
                Assert.That(File.Exists(manifestPath), Is.True);
                Assert.That(File.Exists(jsonSidecarPath), Is.True);
                Assert.That(File.Exists(markdownSidecarPath), Is.True);
                Assert.That(File.Exists(schemaSummaryPath), Is.True);
                Assert.That(File.Exists(snapshotPath), Is.True);
            }

            using JsonDocument manifestDocument = JsonDocument.Parse(await File.ReadAllTextAsync(manifestPath));
            using JsonDocument jsonSidecarDocument = JsonDocument.Parse(await File.ReadAllTextAsync(jsonSidecarPath));
            using JsonDocument snapshotDocument = JsonDocument.Parse(await File.ReadAllTextAsync(snapshotPath));
            JsonElement manifestResultOptions = manifestDocument.RootElement.GetProperty("resultOptions");
            JsonElement jsonSidecarRoot = jsonSidecarDocument.RootElement;
            JsonElement snapshotCounts = snapshotDocument.RootElement.GetProperty("counts");
            string markdownSidecar = await File.ReadAllTextAsync(markdownSidecarPath);
            string schemaSummary = await File.ReadAllTextAsync(schemaSummaryPath);
            using (Assert.EnterMultipleScope()) {
                Assert.That(manifestResultOptions.GetProperty("useTimestamp").GetBoolean(), Is.False);
                Assert.That(manifestResultOptions.GetProperty("openOutputFolder").GetBoolean(), Is.False);
                Assert.That(manifestResultOptions.GetProperty("generateManifest").GetBoolean(), Is.True);
                Assert.That(manifestResultOptions.GetProperty("generateJsonSidecar").GetBoolean(), Is.True);
                Assert.That(manifestResultOptions.GetProperty("generateSchemaSnapshot").GetBoolean(), Is.True);
                Assert.That(jsonSidecarRoot.TryGetProperty("snapshot", out _), Is.True);
                Assert.That(jsonSidecarRoot.GetProperty("diff").ValueKind, Is.EqualTo(JsonValueKind.Null));
                Assert.That(snapshotCounts.GetProperty("columns").GetInt32(), Is.EqualTo(2));
                Assert.That(markdownSidecar, Does.Contain("# Schema Export"));
                Assert.That(schemaSummary, Does.Contain("# Schema Summary"));
            }

            await providerFactory.Received(1).LoadObjectsAsync(
                connection.DatabaseType,
                connection.ConnectionString,
                Arg.Any<CancellationToken>()
            );
            await providerFactory.Received(1).LoadDetailsAsync(
                connection.DatabaseType,
                connection.ConnectionString,
                Arg.Any<IReadOnlyList<DatabaseObjectSchema>>(),
                Arg.Any<CancellationToken>()
            );
        } finally {
            DeleteDirectory(temporaryDirectory);
        }
    }

    [Test]
    [NonParallelizable]
    public async Task RunAsync_WhenDiffJsonOutputIsRequestedWithRelativePaths_WritesJsonArtifact() {
        string temporaryDirectory = CreateTemporaryDirectory();
        string previousCurrentDirectory = Environment.CurrentDirectory;
        CliRunner sut = CreateRunner();
        string outputPath = Path.Combine(temporaryDirectory, "reports", "schema.diff.json");

        try {
            await WriteSnapshotAsync(Path.Combine(temporaryDirectory, "left.snapshot.json"), includeNameColumn: false);
            await WriteSnapshotAsync(Path.Combine(temporaryDirectory, "right.snapshot.json"), includeNameColumn: true);
            Environment.CurrentDirectory = temporaryDirectory;

            int result = await RunWithConsoleCaptureAsync(sut, [
                "diff",
                "--left",
                "left.snapshot.json",
                "--right",
                "right.snapshot.json",
                "--output",
                Path.Combine("reports", "schema.diff.json"),
                "--format",
                "json"
            ]);

            Assert.That(result, Is.EqualTo((int)CliExitCode.Success));
            Assert.That(File.Exists(outputPath), Is.True);
            string json = await File.ReadAllTextAsync(outputPath);
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement summary = document.RootElement.GetProperty("summary");
            JsonElement firstColumnChange = document.RootElement.GetProperty("columnChanges")[0];
            using (Assert.EnterMultipleScope()) {
                Assert.That(document.RootElement.TryGetProperty("Summary", out _), Is.False);
                Assert.That(summary.GetProperty("addedColumns").GetInt32(), Is.EqualTo(1));
                Assert.That(firstColumnChange.GetProperty("changeType").GetString(), Is.EqualTo("Added"));
            }
        } finally {
            Environment.CurrentDirectory = previousCurrentDirectory;
            DeleteDirectory(temporaryDirectory);
        }
    }

    [Test]
    [NonParallelizable]
    public async Task RunAsync_WhenDiffMarkdownOutputIsRequested_WritesMarkdownArtifact() {
        string temporaryDirectory = CreateTemporaryDirectory();
        CliRunner sut = CreateRunner();
        string leftSnapshotPath = Path.Combine(temporaryDirectory, "left.snapshot.json");
        string rightSnapshotPath = Path.Combine(temporaryDirectory, "right.snapshot.json");
        string outputPath = Path.Combine(temporaryDirectory, "schema.diff.md");

        try {
            await WriteSnapshotAsync(leftSnapshotPath, includeNameColumn: false);
            await WriteSnapshotAsync(rightSnapshotPath, includeNameColumn: true);

            int result = await RunWithConsoleCaptureAsync(sut, [
                "diff",
                "--left",
                leftSnapshotPath,
                "--right",
                rightSnapshotPath,
                "--output",
                outputPath,
                "--format",
                "markdown"
            ]);

            Assert.That(result, Is.EqualTo((int)CliExitCode.Success));
            Assert.That(File.Exists(outputPath), Is.True);
            string markdown = await File.ReadAllTextAsync(outputPath);
            using (Assert.EnterMultipleScope()) {
                Assert.That(markdown, Does.Contain("# Schema Diff"));
                Assert.That(markdown, Does.Contain("## Summary"));
                Assert.That(markdown, Does.Contain("### Added: dbo.Users.Name (TABLE)"));
            }
        } finally {
            DeleteDirectory(temporaryDirectory);
        }
    }

    [Test]
    public async Task RunAsync_WhenCommentSqlInputsAreValid_WritesSqlFileAndReportsCounts() {
        string temporaryDirectory = CreateTemporaryDirectory();
        CliRunner sut = CreateRunner();
        string snapshotPath = Path.Combine(temporaryDirectory, "db.snapshot.json");
        string commentsPath = Path.Combine(temporaryDirectory, "comments.json");
        string outputPath = Path.Combine(temporaryDirectory, "sql", "comments.sql");

        try {
            await WriteSnapshotAsync(snapshotPath, includeNameColumn: true);
            await File.WriteAllTextAsync(
                commentsPath,
                """[ { "schema": "dbo", "object": "Users", "column": "Id", "comment": "識別碼" } ]"""
            );

            (int result, string output, string error) = await RunAndCaptureAsync(sut, [
                "comment-sql",
                "--snapshot",
                snapshotPath,
                "--comments",
                commentsPath,
                "--output",
                outputPath
            ]);

            using (Assert.EnterMultipleScope()) {
                Assert.That(result, Is.EqualTo((int)CliExitCode.Success));
                Assert.That(error, Is.Empty);
                Assert.That(output, Does.Contain($"Comment SQL written: {outputPath}"));
                Assert.That(output, Does.Contain("Database type: SqlServer"));
                Assert.That(output, Does.Contain("Add: 1, Update: 0, Unchanged (skipped): 0, Empty comment (skipped): 0"));
                Assert.That(await File.ReadAllTextAsync(outputPath), Does.Contain("N'識別碼'"));
            }
        } finally {
            DeleteDirectory(temporaryDirectory);
        }
    }

    [Test]
    public async Task RunAsync_WhenCommentSqlListHasUnknownObject_ReturnsWorkflowErrorAndWritesNoFile() {
        string temporaryDirectory = CreateTemporaryDirectory();
        CliRunner sut = CreateRunner();
        string snapshotPath = Path.Combine(temporaryDirectory, "db.snapshot.json");
        string commentsPath = Path.Combine(temporaryDirectory, "comments.json");
        string outputPath = Path.Combine(temporaryDirectory, "comments.sql");

        try {
            await WriteSnapshotAsync(snapshotPath, includeNameColumn: true);
            await File.WriteAllTextAsync(
                commentsPath,
                """[ { "schema": "dbo", "object": "Missing", "column": "", "comment": "x" } ]"""
            );

            (int result, string output, string error) = await RunAndCaptureAsync(sut, [
                "comment-sql",
                "--snapshot",
                snapshotPath,
                "--comments",
                commentsPath,
                "--output",
                outputPath
            ]);

            using (Assert.EnterMultipleScope()) {
                Assert.That(result, Is.EqualTo((int)CliExitCode.WorkflowError));
                Assert.That(output, Is.Empty);
                Assert.That(error, Does.Contain("Comment SQL failed:"));
                Assert.That(error, Does.Contain("找不到物件"));
                Assert.That(File.Exists(outputPath), Is.False);
            }
        } finally {
            DeleteDirectory(temporaryDirectory);
        }
    }

    [Test]
    public async Task RunAsync_WhenCommentSqlOutputIsMissing_ReturnsArgumentErrorCode() {
        CliRunner sut = CreateRunner();

        int result = await RunWithConsoleCaptureAsync(sut, ["comment-sql", "--snapshot", "a.json", "--comments", "b.json"]);

        Assert.That(result, Is.EqualTo((int)CliExitCode.ArgumentError));
    }

    [Test]
    public async Task RunAsync_WhenUnexpectedExceptionOccurs_ReturnsUnexpectedErrorCode() {
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns<Task<SchemaOptions>>(_ => throw new InvalidOperationException("boom"));
        CliRunner sut = CreateRunner(settingsService);

        int result = await RunWithConsoleCaptureAsync(sut, ["export", "--connection", "Primary"]);

        Assert.That(result, Is.EqualTo((int)CliExitCode.UnexpectedError));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task RunAsync_WhenExportSucceeds_OpensOutputFolderOnlyWhenFlagIsGiven(bool passOpenFlag) {
        string temporaryDirectory = CreateTemporaryDirectory();
        IDatabaseSchemaProviderFactory providerFactory = Substitute.For<IDatabaseSchemaProviderFactory>();
        SchemaConnection connection = new() {
            Name = "Primary",
            DatabaseType = DatabaseType.SqlServer,
            ConnectionString = "Server=.;Database=Inline;"
        };
        SetupProviderFactory(providerFactory, connection, CreateSchemaExport());
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        // 設定檔要求開啟資料夾，但 CLI 只依旗標決定，避免無人值守流程彈出視窗。
        settingsService.LoadAsync().Returns(Task.FromResult(CreateSchemaOptions(temporaryDirectory, connection)));
        IOutputFolderLauncher launcher = Substitute.For<IOutputFolderLauncher>();
        CliRunner sut = CreateRunner(settingsService, providerFactory, launcher);
        string[] args = passOpenFlag
            ? ["export", "--connection", connection.Name, "--open-output-folder"]
            : ["export", "--connection", connection.Name];

        try {
            (int result, string output, string _) = await RunAndCaptureAsync(sut, args);

            using (Assert.EnterMultipleScope()) {
                Assert.That(result, Is.EqualTo((int)CliExitCode.Success));
                // 進度在回報當下寫出，全部進度行都在完成訊息之前。
                string[] parts = output.Split("Export completed successfully.");
                Assert.That(parts[0], Does.Contain("[Completed] 匯出完成"));
                Assert.That(parts[1], Does.Not.Match(@"(?m)^\[(Validating|LoadingSchema|ApplyingFilters|GeneratingExport|Finalizing|Completed)\]"));
                launcher.Received(passOpenFlag ? 1 : 0).Open(Arg.Any<string>());
            }
        } finally {
            DeleteDirectory(temporaryDirectory);
        }
    }

    [Test]
    public async Task RunAsync_WhenCallerCancelsExport_ReturnsCanceledCode() {
        string temporaryDirectory = CreateTemporaryDirectory();
        IDatabaseSchemaProviderFactory providerFactory = Substitute.For<IDatabaseSchemaProviderFactory>();
        SchemaConnection connection = new() {
            Name = "Primary",
            DatabaseType = DatabaseType.SqlServer,
            ConnectionString = "Server=.;Database=Inline;Password=Secret123;"
        };
        using CancellationTokenSource cancellation = new();
        providerFactory.LoadObjectsAsync(
            connection.DatabaseType,
            connection.ConnectionString,
            Arg.Any<CancellationToken>()
        ).Returns(callInfo => {
            cancellation.Cancel();
            return Task.FromCanceled<IReadOnlyList<DatabaseObjectSchema>>(cancellation.Token);
        });
        ISettingsService settingsService = Substitute.For<ISettingsService>();
        settingsService.LoadAsync().Returns(Task.FromResult(CreateSchemaOptions(temporaryDirectory, connection)));
        CliRunner sut = CreateRunner(settingsService, providerFactory);

        try {
            (int exitCode, string _, string error) = await RunAndCaptureAsync(
                sut,
                ["export", "--connection", connection.Name],
                cancellation.Token
            );

            using (Assert.EnterMultipleScope()) {
                Assert.That(exitCode, Is.EqualTo((int)CliExitCode.Canceled));
                Assert.That(error, Does.Contain("Export canceled."));
                Assert.That(error, Does.Not.Contain("Secret123"));
            }
        } finally {
            DeleteDirectory(temporaryDirectory);
        }
    }

    [Test]
    [NonParallelizable]
    public async Task RunAsync_WhenSettingsHaveCustomExcelStyle_AppliesItToWorkbook() {
        using UserSettingsScope scope = new();
        scope.WriteSettings("""
            {
              "HeaderBackgroundColor": "#1F4E79",
              "FontName": "Arial",
              "FontSize": 12,
              "ZebraEnabled": true,
              "ZebraBackgroundColor": "#FCE4D6",
              "FreezeHeader": false
            }
            """);

        (int exitCode, _, _) = await RunExportAsync(scope);

        using XLWorkbook workbook = OpenWorkbook(scope.OutputDirectory);
        IXLWorksheet columnList = workbook.Worksheet("資料表欄位清單");
        using (Assert.EnterMultipleScope()) {
            Assert.That(exitCode, Is.EqualTo((int)CliExitCode.Success));
            Assert.That(FillOf(columnList.Cell("A1")), Is.EqualTo("FF1F4E79"));
            Assert.That(columnList.Cell("A1").Style.Font.FontName, Is.EqualTo("Arial"));
            Assert.That(columnList.Cell("A1").Style.Font.FontSize, Is.EqualTo(12));
            Assert.That(columnList.SheetView.SplitRow, Is.EqualTo(0));
            Assert.That(FillOf(columnList.Cell("A2")), Is.EqualTo("FFFCE4D6"));
            Assert.That(columnList.Cell("A3").Style.Fill.PatternType, Is.EqualTo(XLFillPatternValues.None));
        }
    }

    [Test]
    [NonParallelizable]
    public async Task RunAsync_WhenSettingsOmitExcelStyle_UsesDefaultStyle() {
        using UserSettingsScope scope = new();
        scope.WriteSettings(null);

        (int exitCode, _, _) = await RunExportAsync(scope);

        using XLWorkbook workbook = OpenWorkbook(scope.OutputDirectory);
        IXLWorksheet tableList = workbook.Worksheet("資料表清單");
        using (Assert.EnterMultipleScope()) {
            Assert.That(exitCode, Is.EqualTo((int)CliExitCode.Success));
            Assert.That(FillOf(tableList.Cell("A1")), Is.EqualTo("FFC00000"));
            Assert.That(tableList.SheetView.SplitRow, Is.EqualTo(1));
            Assert.That(tableList.AutoFilter.IsEnabled, Is.True);
        }
    }

    [Test]
    [NonParallelizable]
    public async Task RunAsync_WhenSameSettingsAreExportedThroughCoreRequest_ProducesSameStyleAsCli() {
        using UserSettingsScope scope = new();
        scope.WriteSettings("""
            { "HeaderBackgroundColor": "#C00000", "FontName": "Calibri", "FontSize": 11, "FreezeHeader": false }
            """);
        await RunExportAsync(scope);
        string coreOutputDirectory = Path.Combine(scope.Root, "core-exports");
        SchemaOptions options = await new JsonSettingsService().LoadAsync();
        SchemaExportRequest request = new SchemaExportRequestResolver().Resolve(
            options,
            "Primary",
            null,
            new ExportOptionOverrides { OutputPath = coreOutputDirectory, UseTimestamp = false }
        );
        SchemaExportOrchestrator orchestrator = new(
            scope.ProviderFactory,
            Substitute.For<ILogger<SchemaExportOrchestrator>>(),
            new SchemaSnapshotBuilder(),
            new SchemaSnapshotDiffService(),
            Substitute.For<IOutputFolderLauncher>()
        );

        await orchestrator.ExportAsync(request);

        using XLWorkbook cliWorkbook = OpenWorkbook(scope.OutputDirectory);
        using XLWorkbook coreWorkbook = OpenWorkbook(coreOutputDirectory);
        IXLWorksheet cliSheet = cliWorkbook.Worksheet("資料表欄位清單");
        IXLWorksheet coreSheet = coreWorkbook.Worksheet("資料表欄位清單");
        using (Assert.EnterMultipleScope()) {
            Assert.That(FillOf(coreSheet.Cell("A1")), Is.EqualTo(FillOf(cliSheet.Cell("A1"))).And.EqualTo("FFC00000"));
            Assert.That(coreSheet.Cell("A1").Style.Font.FontName, Is.EqualTo(cliSheet.Cell("A1").Style.Font.FontName));
            Assert.That(coreSheet.Cell("A1").Style.Font.FontSize, Is.EqualTo(cliSheet.Cell("A1").Style.Font.FontSize));
            Assert.That(coreSheet.SheetView.SplitRow, Is.EqualTo(cliSheet.SheetView.SplitRow));
        }

        (string cliStyles, List<string> cliLayout) = ReadLayout(Directory.GetFiles(scope.OutputDirectory, "*.xlsx").Single());
        (string coreStyles, List<string> coreLayout) = ReadLayout(Directory.GetFiles(coreOutputDirectory, "*.xlsx").Single());
        using (Assert.EnterMultipleScope()) {
            Assert.That(coreStyles, Is.EqualTo(cliStyles));
            Assert.That(coreLayout, Is.EqualTo(cliLayout));
            Assert.That(cliLayout.Count(x => x.Contains(" ht=", StringComparison.Ordinal)), Is.EqualTo(2));
        }
    }

    // 取出 styles.xml 全文，以及各工作表的欄寬與明確列高。
    private static (string Styles, List<string> Layout) ReadLayout(string path) {
        using ZipArchive archive = ZipFile.OpenRead(path);
        XNamespace main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        using Stream stylesStream = archive.GetEntry("xl/styles.xml")!.Open();
        string styles = XDocument.Load(stylesStream).ToString();
        List<string> layout = [];
        IOrderedEnumerable<ZipArchiveEntry> sheets = archive.Entries
            .Where(x => x.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal) && x.Name.EndsWith(".xml", StringComparison.Ordinal))
            .OrderBy(x => x.FullName, StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in sheets) {
            using Stream stream = entry.Open();
            XElement sheet = XDocument.Load(stream).Root!;
            layout.AddRange(sheet.Descendants(main + "col")
                .Select(x => $"{entry.Name} col={x.Attribute("min")?.Value} width={x.Attribute("width")?.Value}"));
            layout.AddRange(sheet.Descendants(main + "row")
                .Where(x => x.Attribute("ht") is not null)
                .Select(x => $"{entry.Name} row={x.Attribute("r")?.Value} ht={x.Attribute("ht")?.Value}"));
        }

        return (styles, layout);
    }

    [Test]
    [NonParallelizable]
    public async Task RunAsync_WhenSettingsHaveInvalidExcelColor_ReturnsWorkflowErrorAndWritesNoWorkbook() {
        using UserSettingsScope scope = new();
        scope.WriteSettings("""{ "HeaderBackgroundColor": "red" }""");

        (int exitCode, _, string error) = await RunExportAsync(scope);

        using (Assert.EnterMultipleScope()) {
            Assert.That(exitCode, Is.EqualTo((int)CliExitCode.WorkflowError));
            Assert.That(error, Does.Contain("Schema.ExcelStyle.HeaderBackgroundColor"));
            Assert.That(
                Directory.Exists(scope.OutputDirectory)
                    ? Directory.GetFiles(scope.OutputDirectory, "*.xlsx")
                    : [],
                Is.Empty
            );
        }
    }

    [Test]
    [NonParallelizable]
    public async Task RunAsync_WhenSettingsUseLegacyAiContextName_WritesSummaryWithoutChangingFile() {
        using UserSettingsScope scope = new();
        scope.WriteSettings(null);
        JsonNode root = JsonNode.Parse(await File.ReadAllTextAsync(AppPaths.UserConfigFile))!;
        root["Schema"]!["ExportResultOptions"]!["GenerateAiContext"] = true;
        await File.WriteAllTextAsync(AppPaths.UserConfigFile, root.ToJsonString());
        byte[] before = await File.ReadAllBytesAsync(AppPaths.UserConfigFile);

        (int exitCode, string output, string error) = await RunExportAsync(scope);

        using (Assert.EnterMultipleScope()) {
            Assert.That(exitCode, Is.EqualTo((int)CliExitCode.Success), error);
            Assert.That(Directory.GetFiles(scope.OutputDirectory, "*schema-summary.md"), Is.Not.Empty);
            Assert.That(await File.ReadAllBytesAsync(AppPaths.UserConfigFile), Is.EqualTo(before));
            Assert.That(output, Does.Not.Contain("GenerateAiContext").And.Not.Contain("SettingsVersion"));
        }
    }

    [Test]
    [NonParallelizable]
    public async Task RunAsync_WhenExportResultOptionsIsNull_ExportsWithDefaults() {
        using UserSettingsScope scope = new();
        scope.WriteSettings(null);
        JsonNode root = JsonNode.Parse(await File.ReadAllTextAsync(AppPaths.UserConfigFile))!;
        root["Schema"]!["ExportResultOptions"] = null;
        await File.WriteAllTextAsync(AppPaths.UserConfigFile, root.ToJsonString());

        (int exitCode, _, string error) = await RunExportAsync(scope);

        using (Assert.EnterMultipleScope()) {
            Assert.That(exitCode, Is.EqualTo((int)CliExitCode.Success), error);
            Assert.That(Directory.GetFiles(scope.OutputDirectory, "*.xlsx"), Is.Not.Empty);
        }
    }

    [Test]
    public async Task RunAsync_WhenHelpIsRequested_DoesNotMentionStyleOptions() {
        CliRunner sut = CreateRunner();

        (int exitCode, string output, string error) = await RunAndCaptureAsync(sut, ["--help"]);

        using (Assert.EnterMultipleScope()) {
            Assert.That(exitCode, Is.EqualTo((int)CliExitCode.Success));
            Assert.That(output + error, Does.Not.Contain("style").IgnoreCase);
        }
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunExportAsync(UserSettingsScope scope) {
        CliRunner sut = CreateRunner(new JsonSettingsService(), scope.ProviderFactory);

        return await RunAndCaptureAsync(sut, [
            "export",
            "--connection",
            "Primary",
            "--output",
            scope.OutputDirectory,
            "--no-timestamp",
            "--no-open-output-folder"
        ]);
    }

    private static XLWorkbook OpenWorkbook(string outputDirectory) {
        string path = Directory.GetFiles(outputDirectory, "*.xlsx").Single();
        // 以複本開啟，避免鎖定輸出檔而使暫存目錄無法刪除。
        return new XLWorkbook(new MemoryStream(File.ReadAllBytes(path)));
    }

    private static string FillOf(IXLCell cell) {
        return cell.Style.Fill.BackgroundColor.Color.ToArgb().ToString("X8");
    }

    private static CliRunner CreateRunner(
        ISettingsService? settingsService = null,
        IDatabaseSchemaProviderFactory? providerFactory = null,
        IOutputFolderLauncher? outputFolderLauncher = null
    ) {
        SchemaExportOrchestrator exportOrchestrator = new(
            providerFactory ?? Substitute.For<IDatabaseSchemaProviderFactory>(),
            Substitute.For<ILogger<SchemaExportOrchestrator>>(),
            new SchemaSnapshotBuilder(),
            new SchemaSnapshotDiffService(),
            outputFolderLauncher ?? Substitute.For<IOutputFolderLauncher>()
        );

        return new CliRunner(
            exportOrchestrator,
            new SchemaSnapshotDiffService(),
            new CommentSqlService(),
            settingsService ?? Substitute.For<ISettingsService>(),
            new SchemaExportRequestResolver()
        );
    }

    private static async Task<int> RunWithConsoleCaptureAsync(
        CliRunner runner,
        string[] args,
        CancellationToken cancellationToken = default
    ) {
        TextWriter originalOutput = Console.Out;
        TextWriter originalError = Console.Error;
        using StringWriter outputWriter = new();
        using StringWriter errorWriter = new();
        Console.SetOut(outputWriter);
        Console.SetError(errorWriter);

        try {
            return await runner.RunAsync(args, cancellationToken);
        } finally {
            Console.SetOut(originalOutput);
            Console.SetError(originalError);
        }
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAndCaptureAsync(
        CliRunner runner,
        string[] args,
        CancellationToken cancellationToken = default
    ) {
        TextWriter originalOutput = Console.Out;
        TextWriter originalError = Console.Error;
        using StringWriter outputWriter = new();
        using StringWriter errorWriter = new();
        Console.SetOut(outputWriter);
        Console.SetError(errorWriter);

        try {
            int exitCode = await runner.RunAsync(args, cancellationToken);
            return (exitCode, outputWriter.ToString(), errorWriter.ToString());
        } finally {
            Console.SetOut(originalOutput);
            Console.SetError(originalError);
        }
    }

    private static string CreateTemporaryDirectory() {
        string path = Path.Combine(
            Path.GetTempPath(),
            "SchemaExporter.Tests",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(path);
        return path;
    }

    private static void DeleteDirectory(string path) {
        if (Directory.Exists(path)) {
            Directory.Delete(path, recursive: true);
        }
    }

    private static void SetupProviderFactory(
        IDatabaseSchemaProviderFactory providerFactory,
        SchemaConnection connection,
        DatabaseSchemaExport schemaExport
    ) {
        providerFactory.LoadObjectsAsync(
            connection.DatabaseType,
            connection.ConnectionString,
            Arg.Any<CancellationToken>()
        )
            .Returns(Task.FromResult(schemaExport.Objects));

        providerFactory.LoadDetailsAsync(
            connection.DatabaseType,
            connection.ConnectionString,
            Arg.Any<IReadOnlyList<DatabaseObjectSchema>>(),
            Arg.Any<CancellationToken>()
        ).Returns(Task.FromResult(new DatabaseSchemaDetails {
            Columns = schemaExport.Columns,
            Indexes = schemaExport.Indexes,
            Routines = schemaExport.Routines,
            Relationships = schemaExport.Relationships
        }));
    }

    private static SchemaOptions CreateSchemaOptions(string exportPath, SchemaConnection connection) {
        return new SchemaOptions {
            ExportPath = exportPath,
            Connections = [connection],
            ExportProfiles = [
                new ExportProfile {
                    Name = "Default"
                }
            ],
            ExportResultOptions = new ExportResultOptions {
                UseTimestamp = true,
                OpenOutputFolder = true
            }
        };
    }

    private static DatabaseSchemaExport CreateSchemaExport() {
        return new DatabaseSchemaExport {
            Objects = [
                new DatabaseObjectSchema {
                    SchemaName = "dbo",
                    ObjectName = "Users",
                    ObjectType = "TABLE",
                    ObjectDescription = "User table"
                }
            ],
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
                },
                new DatabaseColumnSchema {
                    SchemaName = "dbo",
                    ObjectName = "Users",
                    ObjectType = "TABLE",
                    ColumnName = "Name",
                    ColumnType = "nvarchar(128)",
                    IsNullable = "NO",
                    ColumnDefault = "('unknown')",
                    IsPrimaryKey = "NO",
                    IsIdentity = "NO",
                    ColumnDescription = "Display name",
                    ColumnOrder = 2
                }
            ],
            Indexes = [
                new DatabaseIndexSchema {
                    SchemaName = "dbo",
                    ObjectName = "Users",
                    ObjectType = "TABLE",
                    IndexName = "PK_Users",
                    IsPrimaryKey = "YES",
                    IsClustered = "YES",
                    IsUnique = "YES",
                    Columns = "Id"
                }
            ],
            Routines = [
                new DatabaseRoutineSchema {
                    SchemaName = "dbo",
                    RoutineName = "usp_GetUsers",
                    RoutineType = "PROCEDURE",
                    ParameterSignature = "@IsActive bit",
                    RoutineDescription = "Returns users",
                    RoutineDefinition = "SELECT [Id], [Name] FROM [dbo].[Users];"
                }
            ]
        };
    }

    internal static async Task WriteSnapshotAsync(string path, bool includeNameColumn) {
        SchemaSnapshotDocument snapshot = CreateSnapshotDocument(path, includeNameColumn);
        string json = JsonSerializer.Serialize(snapshot, snapshotJsonOptions);
        await File.WriteAllTextAsync(path, json);
    }

    private static SchemaSnapshotDocument CreateSnapshotDocument(string outputFilePath, bool includeNameColumn) {
        List<SchemaSnapshotColumnDocument> columns = [
            new SchemaSnapshotColumnDocument {
                ColumnName = "Id",
                ColumnType = "int",
                IsNullable = "NO",
                ColumnDefault = "",
                IsPrimaryKey = "YES",
                IsIdentity = "YES",
                ColumnDescription = "",
                ColumnOrder = 1
            }
        ];

        if (includeNameColumn) {
            columns.Add(new SchemaSnapshotColumnDocument {
                ColumnName = "Name",
                ColumnType = "nvarchar(128)",
                IsNullable = "NO",
                ColumnDefault = "('unknown')",
                IsPrimaryKey = "NO",
                IsIdentity = "NO",
                ColumnDescription = "Display name",
                ColumnOrder = 2
            });
        }

        return new SchemaSnapshotDocument {
            SchemaVersion = 2,
            ExportedAt = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero),
            ConnectionName = "Primary",
            DatabaseType = DatabaseType.SqlServer.ToString(),
            ProfileName = "Default",
            OutputFilePath = outputFilePath,
            Counts = new SchemaSnapshotCounts {
                Objects = 1,
                Columns = columns.Count,
                Indexes = 1,
                Routines = 1
            },
            Diagnostics = [],
            Objects = [
                new SchemaSnapshotObjectDocument {
                    SchemaName = "dbo",
                    ObjectName = "Users",
                    ObjectType = "TABLE",
                    ObjectDescription = "User table",
                    Columns = columns,
                    Indexes = [
                        new SchemaSnapshotIndexDocument {
                            IndexName = "PK_Users",
                            IsPrimaryKey = "YES",
                            IsClustered = "YES",
                            IsUnique = "YES",
                            Columns = "Id",
                            IncludedColumns = ""
                        }
                    ]
                }
            ],
            Routines = [
                new SchemaSnapshotRoutineDocument {
                    SchemaName = "dbo",
                    ContainerName = "",
                    RoutineName = "usp_GetUsers",
                    RoutineType = "PROCEDURE",
                    OverloadIdentifier = "",
                    ParameterSignature = "@IsActive bit",
                    ReturnType = "",
                    RoutineDescription = "Returns users",
                    RoutineDefinition = "SELECT [Id], [Name] FROM [dbo].[Users];"
                }
            ]
        };
    }

    /// <summary>
    /// 把 LOCALAPPDATA 指向暫存目錄，寫入含指定 ExcelStyle 的使用者設定檔，結束時還原環境變數並刪除暫存目錄。
    /// </summary>
    private sealed class UserSettingsScope : IDisposable {
        private readonly string? originalLocalAppData;

        public UserSettingsScope() {
            Root = CreateTemporaryDirectory();
            OutputDirectory = Path.Combine(Root, "exports");
            originalLocalAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            Environment.SetEnvironmentVariable("LOCALAPPDATA", Path.Combine(Root, "localappdata"));

            SchemaConnection connection = new() {
                Name = "Primary",
                DatabaseType = DatabaseType.SqlServer,
                ConnectionString = "Server=.;Database=Inline;"
            };
            ProviderFactory = Substitute.For<IDatabaseSchemaProviderFactory>();
            SetupProviderFactory(ProviderFactory, connection, CreateSchemaExport());
        }

        public string Root { get; }

        public string OutputDirectory { get; }

        public IDatabaseSchemaProviderFactory ProviderFactory { get; }

        public void WriteSettings(string? excelStyleJson) {
            JsonObject schema = new() {
                ["ExportPath"] = Root,
                ["Connections"] = new JsonArray(new JsonObject {
                    ["Name"] = "Primary",
                    ["DatabaseType"] = "SqlServer",
                    ["ConnectionString"] = "Server=.;Database=Inline;"
                }),
                ["ExportProfiles"] = new JsonArray(new JsonObject { ["Name"] = "Default" }),
                ["ExportResultOptions"] = new JsonObject {
                    ["UseTimestamp"] = false,
                    ["OpenOutputFolder"] = false
                }
            };
            if (excelStyleJson is not null) {
                schema["ExcelStyle"] = JsonNode.Parse(excelStyleJson);
            }

            Directory.CreateDirectory(AppPaths.UserConfigDirectory);
            File.WriteAllText(AppPaths.UserConfigFile, new JsonObject { ["Schema"] = schema }.ToJsonString());
        }

        public void Dispose() {
            Environment.SetEnvironmentVariable("LOCALAPPDATA", originalLocalAppData);
            DeleteDirectory(Root);
        }
    }
}
