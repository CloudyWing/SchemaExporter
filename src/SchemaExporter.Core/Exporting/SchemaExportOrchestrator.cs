using System.ComponentModel;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CloudyWing.SchemaExporter.Core.Exporting.Snapshots;
using CloudyWing.SchemaExporter.Core.SchemaProviders;
using CloudyWing.SpreadsheetExporter;
using CloudyWing.SpreadsheetExporter.Templates.Grid;
using CloudyWing.SpreadsheetExporter.Templates.RecordSet;
using Microsoft.Extensions.Logging;

namespace CloudyWing.SchemaExporter.Core.Exporting;

/// <summary>
/// 協調結構描述匯出工作流程，涵蓋驗證、篩選、診斷與進度回報。
/// </summary>
public sealed partial class SchemaExportOrchestrator {
    private const string RedactedSecretText = "[REDACTED]";
    private const int MaxSheetNameLength = 31;
    private const string TableListSheetName = "資料表清單";
    private const string BackToTableListText = "回到資料表清單";
    private const string HyperlinkTargetCell = "A1";
    private static readonly char[] InvalidSheetNameCharacters = [':', '\\', '/', '?', '*', '[', ']'];
    // 明細頁各欄寬度，設定欄寬與估算合併資訊列的列高共用同一份。
    private static readonly double[] TableDetailColumnWidths = [40D, 15D, 15D, 15D, 25D, 50D, 18D];
    private static readonly Regex ConnectionStringPasswordPattern = new(
        @"(?<key>\b(?:password|pwd)\b)\s*=\s*(?<value>""(?:[^""]|"""")*""|'(?:[^']|'')*'|[^;]*)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase
    );

    private readonly IDatabaseSchemaProviderFactory providerFactory;
    private readonly ILogger<SchemaExportOrchestrator> logger;
    private readonly SchemaSnapshotBuilder snapshotBuilder;
    private readonly SchemaSnapshotDiffService diffService;
    private readonly IOutputFolderLauncher? outputFolderLauncher;

    /// <summary>
    /// 初始化 <see cref="SchemaExportOrchestrator"/> 類別的新執行個體。
    /// </summary>
    /// <param name="providerFactory">用於建立資料庫結構描述提供者的工廠。</param>
    /// <param name="logger">用於記錄匯出過程事件的記錄器。</param>
    public SchemaExportOrchestrator(
        IDatabaseSchemaProviderFactory providerFactory,
        ILogger<SchemaExportOrchestrator> logger
    ) : this(providerFactory, logger, new SchemaSnapshotBuilder(), new SchemaSnapshotDiffService()) {
    }

    /// <summary>
    /// 初始化 <see cref="SchemaExportOrchestrator"/> 類別的新執行個體。
    /// </summary>
    /// <param name="providerFactory">用於建立資料庫結構描述提供者的工廠。</param>
    /// <param name="logger">用於記錄匯出過程事件的記錄器。</param>
    /// <param name="snapshotBuilder">用於建立 snapshot 文件的服務。</param>
    /// <param name="diffService">用於載入與比較 snapshot 的服務。</param>
    public SchemaExportOrchestrator(
        IDatabaseSchemaProviderFactory providerFactory,
        ILogger<SchemaExportOrchestrator> logger,
        SchemaSnapshotBuilder snapshotBuilder,
        SchemaSnapshotDiffService diffService
    ) : this(providerFactory, logger, snapshotBuilder, diffService, null) {
    }

    /// <summary>
    /// 初始化 <see cref="SchemaExportOrchestrator"/> 類別的新執行個體，並指定開啟輸出資料夾的 Host 行為。
    /// </summary>
    /// <param name="providerFactory">資料庫 schema provider 工廠。</param>
    /// <param name="logger">記錄器。</param>
    /// <param name="snapshotBuilder">Schema snapshot 建立器。</param>
    /// <param name="diffService">Schema snapshot 差異比對服務。</param>
    /// <param name="outputFolderLauncher">開啟輸出資料夾的 Host 實作；<see langword="null"/> 表示目前 Host 不支援，要求開啟時只記錄警告。</param>
    public SchemaExportOrchestrator(
        IDatabaseSchemaProviderFactory providerFactory,
        ILogger<SchemaExportOrchestrator> logger,
        SchemaSnapshotBuilder snapshotBuilder,
        SchemaSnapshotDiffService diffService,
        IOutputFolderLauncher? outputFolderLauncher
    ) {
        ArgumentNullException.ThrowIfNull(providerFactory);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(snapshotBuilder);
        ArgumentNullException.ThrowIfNull(diffService);

        this.providerFactory = providerFactory;
        this.logger = logger;
        this.snapshotBuilder = snapshotBuilder;
        this.diffService = diffService;
        this.outputFolderLauncher = outputFolderLauncher;
    }

    /// <summary>
    /// 建立外層與內部訊息均已遮罩連線秘密的例外副本。
    /// </summary>
    /// <param name="exception">要遮罩的例外。</param>
    /// <param name="connectionString">本次執行使用的連線字串；可為 <see langword="null"/>。</param>
    /// <returns>訊息與內部例外訊息均已遮罩的例外副本。</returns>
    public static Exception RedactException(Exception exception, string? connectionString) {
        ArgumentNullException.ThrowIfNull(exception);

        List<string> sensitiveValues = BuildSensitiveValues(connectionString);
        return RedactExceptionCore(exception, sensitiveValues);
    }

    private static List<string> BuildSensitiveValues(string? connectionString) {
        List<string> sensitiveValues = [];
        if (string.IsNullOrWhiteSpace(connectionString)) {
            return sensitiveValues;
        }

        AddSensitiveValue(sensitiveValues, connectionString);
        AddSensitiveValue(sensitiveValues, connectionString.Trim());
        try {
            DbConnectionStringBuilder builder = new() {
                ConnectionString = connectionString
            };
            foreach (string key in builder.Keys) {
                if (IsPasswordKey(key)) {
                    AddSensitiveValue(sensitiveValues, builder[key]?.ToString());
                }
            }
        } catch (ArgumentException) {
            // 連線字串格式不完整時，仍由正規表示式遮罩 Password 與 Pwd 片段。
        }

        foreach (Match match in ConnectionStringPasswordPattern.Matches(connectionString)) {
            string passwordValue = match.Groups["value"].Value.Trim().Trim('"', '\'');
            AddSensitiveValue(sensitiveValues, passwordValue);
        }

        return sensitiveValues
            .OrderByDescending(value => value.Length)
            .ToList();
    }

    private static void AddSensitiveValue(List<string> sensitiveValues, string? value) {
        if (!string.IsNullOrEmpty(value)
            && !sensitiveValues.Any(existing => string.Equals(existing, value, StringComparison.Ordinal))) {
            sensitiveValues.Add(value);
        }
    }

    private static bool IsPasswordKey(string key) {
        return string.Equals(key, "Password", StringComparison.OrdinalIgnoreCase)
            || string.Equals(key, "Pwd", StringComparison.OrdinalIgnoreCase);
    }

    private static Exception RedactExceptionCore(Exception exception, IReadOnlyCollection<string> sensitiveValues) {
        string redactedMessage = RedactSensitiveText(exception.Message, sensitiveValues);
        if (exception is AggregateException aggregateException) {
            return new AggregateException(
                redactedMessage,
                aggregateException.InnerExceptions.Select(innerException =>
                    RedactExceptionCore(innerException, sensitiveValues)
                )
            );
        }

        Exception? redactedInnerException = exception.InnerException is null
            ? null
            : RedactExceptionCore(exception.InnerException, sensitiveValues);
        return new RedactedException(redactedMessage, redactedInnerException);
    }

    private static string RedactSensitiveText(string text, IReadOnlyCollection<string> sensitiveValues) {
        string redactedText = text;
        foreach (string sensitiveValue in sensitiveValues) {
            redactedText = redactedText.Replace(sensitiveValue, RedactedSecretText, StringComparison.Ordinal);
        }

        return ConnectionStringPasswordPattern.Replace(
            redactedText,
            match => $"{match.Groups["key"].Value}={RedactedSecretText}"
        );
    }

    private sealed class RedactedException : Exception {
        public RedactedException(string message, Exception? innerException) : base(message, innerException) {
        }
    }

    /// <summary>
    /// 非同步執行結構描述匯出作業。
    /// </summary>
    /// <param name="request">完整匯出請求。</param>
    /// <param name="progress">用於回報匯出進度的物件；可為 <see langword="null"/>。</param>
    /// <param name="cancellationToken">取消語彙基元。</param>
    /// <returns>包含輸出檔案路徑、診斷訊息與各成品路徑的 <see cref="ExportResult"/>。</returns>
    public Task<ExportResult> ExportAsync(
        SchemaExportRequest request,
        IProgress<ExportProgress>? progress = null,
        CancellationToken cancellationToken = default
    ) {
        ArgumentNullException.ThrowIfNull(request);

        return ExportCoreAsync(
            request.Connection,
            request.ExportPath,
            request.Profile,
            request.ResultOptions,
            request.Redaction,
            request.ExcelStyle,
            progress,
            cancellationToken
        );
    }

    /// <summary>
    /// 非同步執行結構描述匯出作業。
    /// </summary>
    /// <param name="connection">要匯出的資料庫連線設定。</param>
    /// <param name="exportPath">匯出檔案的目標資料夾路徑，支援絕對路徑與相對路徑。</param>
    /// <param name="profile">控制篩選、命名與輸出行為的匯出設定檔。</param>
    /// <param name="resultOptions">控制成品產生方式的匯出結果選項。</param>
    /// <param name="progress">用於回報匯出進度的物件；可為 <see langword="null"/>。</param>
    /// <param name="cancellationToken">取消語彙基元。</param>
    /// <returns>包含輸出檔案路徑、診斷訊息與各成品路徑的 <see cref="ExportResult"/>。</returns>
    public async Task<ExportResult> ExportAsync(
        SchemaConnection connection,
        string exportPath,
        ExportProfile profile,
        ExportResultOptions resultOptions,
        IProgress<ExportProgress>? progress = null,
        CancellationToken cancellationToken = default
    ) {
        return await ExportCoreAsync(
            connection,
            exportPath,
            profile,
            resultOptions,
            new SchemaRedactionOptions(),
            new ExcelStyleOptions(),
            progress,
            cancellationToken
        ).ConfigureAwait(false);
    }

    /// <summary>
    /// 非同步執行結構描述匯出作業，並依指定規則遮罩敏感 metadata。
    /// </summary>
    /// <param name="connection">要匯出的資料庫連線設定。</param>
    /// <param name="exportPath">匯出檔案的目標資料夾路徑，支援絕對路徑與相對路徑。</param>
    /// <param name="profile">控制篩選、命名與輸出行為的匯出設定檔。</param>
    /// <param name="resultOptions">控制成品產生方式的匯出結果選項。</param>
    /// <param name="redaction">控制敏感 metadata 遮罩方式的選項。</param>
    /// <param name="progress">用於回報匯出進度的物件；可為 <see langword="null"/>。</param>
    /// <param name="cancellationToken">取消語彙基元。</param>
    /// <returns>包含輸出檔案路徑、診斷訊息與各成品路徑的 <see cref="ExportResult"/>。</returns>
    public async Task<ExportResult> ExportAsync(
        SchemaConnection connection,
        string exportPath,
        ExportProfile profile,
        ExportResultOptions resultOptions,
        SchemaRedactionOptions redaction,
        IProgress<ExportProgress>? progress = null,
        CancellationToken cancellationToken = default
    ) {
        return await ExportCoreAsync(
            connection,
            exportPath,
            profile,
            resultOptions,
            redaction,
            new ExcelStyleOptions(),
            progress,
            cancellationToken
        ).ConfigureAwait(false);
    }

    private async Task<ExportResult> ExportCoreAsync(
        SchemaConnection connection,
        string exportPath,
        ExportProfile profile,
        ExportResultOptions resultOptions,
        SchemaRedactionOptions redaction,
        ExcelStyleOptions excelStyle,
        IProgress<ExportProgress>? progress = null,
        CancellationToken cancellationToken = default
    ) {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(resultOptions);
        ArgumentNullException.ThrowIfNull(redaction);

        List<ExportDiagnostic> diagnostics = [];
        ExportStage currentStage = ExportStage.Validating;
        Stopwatch totalStopwatch = Stopwatch.StartNew();
        ExportExecutionSummary executionSummary = new();
        string? outputFilePath = null;
        string? connectionStringForRedaction = connection.ConnectionString;

        try {
            LogExportStarted(logger, connection.Name, connection.DatabaseType, profile.Name);

            Stopwatch stageStopwatch = Stopwatch.StartNew();
            ReportProgress(progress, ExportStage.Validating, "正在驗證匯出設定...", 0);
            string normalizedExportPath = ValidateAndPrepareExportPath(exportPath);
            string connectionString = ValidateConnection(connection);
            ValidateResultOptions(resultOptions);
            ExcelStyleSet styles = ExcelStyleSet.Create(excelStyle);
            cancellationToken.ThrowIfCancellationRequested();
            executionSummary.ValidationDuration = stageStopwatch.Elapsed;

            currentStage = ExportStage.LoadingSchema;
            stageStopwatch.Restart();
            ReportProgress(progress, ExportStage.LoadingSchema, "正在連線資料庫並載入物件清單...", 10);

            IReadOnlyList<DatabaseObjectSchema> allObjects;
            try {
                allObjects = await providerFactory.LoadObjectsAsync(
                    connection.DatabaseType,
                    connectionString,
                    cancellationToken
                ).ConfigureAwait(false);
            } catch (Exception ex) when (ex is DbException or TimeoutException or InvalidOperationException or NotSupportedException) {
                throw new ExportConnectionException(
                    $"無法載入「{connection.Name}」的資料庫結構。請確認連線字串、資料庫權限與資料庫類型設定。",
                    ex
                );
            }

            cancellationToken.ThrowIfCancellationRequested();

            currentStage = ExportStage.ApplyingFilters;
            ReportProgress(progress, ExportStage.ApplyingFilters, "正在套用匯出設定檔篩選條件...", 20);
            List<DatabaseObjectSchema> filteredObjects = FilterObjects(allObjects, profile, diagnostics);
            cancellationToken.ThrowIfCancellationRequested();

            currentStage = ExportStage.LoadingSchema;
            ReportProgress(progress, ExportStage.LoadingSchema, "正在載入欄位、索引與程序明細...", 30);

            DatabaseSchemaDetails schemaDetails;
            try {
                schemaDetails = await providerFactory.LoadDetailsAsync(
                    connection.DatabaseType,
                    connectionString,
                    filteredObjects,
                    cancellationToken
                ).ConfigureAwait(false);
            } catch (Exception ex) when (ex is DbException or TimeoutException or InvalidOperationException or NotSupportedException) {
                throw new ExportConnectionException(
                    $"無法載入「{connection.Name}」的明細資料。請確認連線字串、資料庫權限與資料庫類型設定。",
                    ex
                );
            }

            cancellationToken.ThrowIfCancellationRequested();
            diagnostics.AddRange(schemaDetails.Diagnostics);
            executionSummary.SchemaLoadDuration = stageStopwatch.Elapsed;

            stageStopwatch.Restart();
            ReportProgress(progress, ExportStage.ApplyingFilters, "正在篩選程序與函數...", 40);
            FilteredSchemaExport filteredExport = BuildFilteredExport(filteredObjects, schemaDetails, profile, diagnostics);
            filteredExport = SchemaRedactor.Apply(filteredExport, redaction, diagnostics);
            cancellationToken.ThrowIfCancellationRequested();
            executionSummary.FilteringDuration = stageStopwatch.Elapsed;

            OutputPlan outputPlan = BuildOutputPlan(connection.Name, normalizedExportPath, resultOptions, diagnostics);
            outputFilePath = outputPlan.FilePath;

            currentStage = ExportStage.GeneratingExport;
            stageStopwatch.Restart();
            ReportProgress(progress, ExportStage.GeneratingExport, "正在產生 Excel 檔案...", 45);
            await BuildExportFileAsync(
                outputPlan.FilePath, filteredExport, diagnostics, styles, progress, cancellationToken
            ).ConfigureAwait(false);
            executionSummary.WorkbookDuration = stageStopwatch.Elapsed;

            currentStage = ExportStage.Finalizing;
            stageStopwatch.Restart();
            ReportProgress(progress, ExportStage.Finalizing, "正在整理匯出結果...", 92);

            ArtifactOutputs artifactOutputs = await SchemaExportArtifactWriter.WriteArtifactsAsync(
                outputPlan.FilePath,
                connection,
                profile,
                filteredExport,
                diagnostics,
                resultOptions,
                snapshotBuilder,
                diffService,
                cancellationToken
            ).ConfigureAwait(false);

            if (resultOptions.OpenOutputFolder) {
                TryOpenOutputFolder(Path.GetDirectoryName(outputPlan.FilePath), diagnostics);
            }

            executionSummary.ArtifactDuration = stageStopwatch.Elapsed;
            executionSummary.TotalDuration = totalStopwatch.Elapsed;
            RegisterExecutionDiagnostic(filteredExport, diagnostics, executionSummary);

            int warningCount = diagnostics.Count(x => x.Severity == DiagnosticSeverity.Warning);
            LogExportCompleted(
                logger,
                connection.Name,
                executionSummary.TotalDuration.TotalMilliseconds,
                filteredExport.Objects.Count,
                filteredExport.Columns.Count,
                filteredExport.Indexes.Count,
                filteredExport.Relationships.Count,
                filteredExport.Routines.Count,
                warningCount,
                outputPlan.FilePath,
                executionSummary.ValidationDuration.TotalMilliseconds,
                executionSummary.SchemaLoadDuration.TotalMilliseconds,
                executionSummary.FilteringDuration.TotalMilliseconds,
                executionSummary.WorkbookDuration.TotalMilliseconds,
                executionSummary.ArtifactDuration.TotalMilliseconds
            );

            ReportProgress(progress, ExportStage.Completed, "匯出完成", 100);

            return new ExportResult {
                OutputFilePath = outputPlan.FilePath,
                ManifestFilePath = artifactOutputs.ManifestFilePath,
                JsonSidecarFilePath = artifactOutputs.JsonSidecarFilePath,
                MarkdownSidecarFilePath = artifactOutputs.MarkdownSidecarFilePath,
                SchemaSummaryFilePath = artifactOutputs.SchemaSummaryFilePath,
                SnapshotFilePath = artifactOutputs.SnapshotFilePath,
                DiffFilePath = artifactOutputs.DiffFilePath,
                ConnectionName = connection.Name,
                ProfileName = profile.Name,
                Diagnostics = [.. diagnostics]
            };
        } catch (OperationCanceledException) {
            LogExportCancelled(logger, connection.Name, currentStage, totalStopwatch.Elapsed.TotalMilliseconds);
            throw;
        } catch (Exception ex) {
            LogExportFailed(
                logger,
                RedactException(ex, connectionStringForRedaction),
                connection.Name,
                currentStage,
                totalStopwatch.Elapsed.TotalMilliseconds,
                profile.Name,
                connection.DatabaseType,
                diagnostics.Count(x => x.Severity == DiagnosticSeverity.Warning),
                diagnostics.Count,
                outputFilePath ?? "(not created)"
            );
            throw;
        } finally {
            totalStopwatch.Stop();
        }
    }

    private static string ValidateConnection(SchemaConnection connection) {
        if (string.IsNullOrWhiteSpace(connection.Name)) {
            throw new ExportValidationException("請先設定連線名稱。");
        }

        if (string.IsNullOrWhiteSpace(connection.ConnectionString)) {
            throw new ExportValidationException($"連線「{connection.Name}」缺少 ConnectionString 設定。");
        }

        return connection.ConnectionString.Trim();
    }

    private static string ValidateAndPrepareExportPath(string exportPath) {
        if (string.IsNullOrWhiteSpace(exportPath)) {
            throw new ExportValidationException("請輸入匯出資料夾路徑。");
        }

        string trimmedPath = exportPath.Trim();
        try {
            string normalizedPath = Path.GetFullPath(trimmedPath);
            Directory.CreateDirectory(normalizedPath);
            return normalizedPath;
        } catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) {
            throw new ExportValidationException($"匯出資料夾路徑格式無效：{trimmedPath}", ex);
        } catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) {
            throw new ExportOutputException($"無法建立或存取匯出資料夾：{trimmedPath}", ex);
        }
    }

    private static void ValidateResultOptions(ExportResultOptions resultOptions) {
        if (resultOptions.UseTimestamp) {
            if (string.IsNullOrWhiteSpace(resultOptions.TimestampFormat)) {
                throw new ExportValidationException("啟用時間戳記時，必須提供 TimestampFormat。");
            }

            try {
                _ = DateTimeOffset.Now.ToString(resultOptions.TimestampFormat, CultureInfo.InvariantCulture);
            } catch (FormatException ex) {
                throw new ExportValidationException($"TimestampFormat 無效：{resultOptions.TimestampFormat}", ex);
            }
        }

        if (string.IsNullOrWhiteSpace(resultOptions.DiffSourceSnapshotPath)) {
            return;
        }

        string trimmedPath = resultOptions.DiffSourceSnapshotPath.Trim();
        if (!Path.IsPathFullyQualified(trimmedPath)) {
            throw new ExportValidationException($"差異比對快照檔必須使用絕對路徑：{trimmedPath}");
        }

        string normalizedPath;
        try {
            normalizedPath = Path.GetFullPath(trimmedPath);
        } catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) {
            throw new ExportValidationException($"差異比對快照檔路徑格式無效：{trimmedPath}", ex);
        }

        if (!File.Exists(normalizedPath)) {
            throw new ExportValidationException($"找不到差異比對快照檔：{normalizedPath}");
        }
    }

    private static List<DatabaseObjectSchema> FilterObjects(
        IReadOnlyList<DatabaseObjectSchema> allObjects,
        ExportProfile profile,
        List<ExportDiagnostic> diagnostics
    ) {
        List<DatabaseObjectSchema> orderedObjects = allObjects
            .OrderBy(x => x.SchemaName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.ObjectType, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.ObjectName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        List<DatabaseObjectSchema> filteredObjects = orderedObjects
            .Where(x => ShouldIncludeObject(x, profile))
            .ToList();

        int excludedObjectCount = orderedObjects.Count - filteredObjects.Count;
        if (excludedObjectCount > 0) {
            diagnostics.Add(new ExportDiagnostic {
                Severity = DiagnosticSeverity.Info,
                Category = ExportDiagnosticCategory.Filtering,
                Message = $"依匯出設定檔共排除 {excludedObjectCount} 個物件。"
            });
        }

        if (!profile.IncludeViews) {
            int excludedViewCount = filteredObjects.Count(x => IsViewObjectType(x.ObjectType));
            if (excludedViewCount > 0) {
                diagnostics.Add(new ExportDiagnostic {
                    Severity = DiagnosticSeverity.Info,
                    Category = ExportDiagnosticCategory.Filtering,
                    Message = $"依匯出設定檔排除 {excludedViewCount} 個檢視表。"
                });
            }

            filteredObjects = filteredObjects.Where(x => !IsViewObjectType(x.ObjectType)).ToList();
        }

        return filteredObjects;
    }

    private static FilteredSchemaExport BuildFilteredExport(
        List<DatabaseObjectSchema> filteredObjects,
        DatabaseSchemaDetails schemaDetails,
        ExportProfile profile,
        List<ExportDiagnostic> diagnostics
    ) {
        List<DatabaseRoutineSchema> orderedRoutines = schemaDetails.Routines
            .OrderBy(x => x.SchemaName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.ContainerName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.RoutineName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.RoutineType, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.OverloadIdentifier, StringComparer.OrdinalIgnoreCase)
            .ToList();

        List<DatabaseRoutineSchema> filteredRoutines = orderedRoutines.Where(x => ShouldIncludeRoutine(x, profile)).ToList();
        int excludedRoutineCount = orderedRoutines.Count - filteredRoutines.Count;
        if (excludedRoutineCount > 0) {
            diagnostics.Add(new ExportDiagnostic {
                Severity = DiagnosticSeverity.Info,
                Category = ExportDiagnosticCategory.Filtering,
                Message = $"依匯出設定檔共排除 {excludedRoutineCount} 個程序或函數。"
            });
        }

        if (filteredObjects.Count == 0 && filteredRoutines.Count == 0) {
            throw new ExportValidationException("目前的匯出設定沒有任何可匯出的資料表、檢視表或程序/函數。請調整篩選條件後再試一次。");
        }

        List<DatabaseColumnSchema> filteredColumns = schemaDetails.Columns
            .OrderBy(x => x.SchemaName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.ObjectName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.ColumnOrder)
            .ToList();

        List<DatabaseIndexSchema> filteredIndexes = schemaDetails.Indexes
            .OrderBy(x => x.SchemaName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.ObjectName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.IndexName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        List<DatabaseForeignKeySchema> relationships = schemaDetails.Relationships
            .OrderBy(x => x.SourceSchemaName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.SourceTableName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.ForeignKeyName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.ColumnOrder)
            .ToList();

        foreach (DatabaseObjectSchema viewObject in filteredObjects.Where(x => IsViewObjectType(x.ObjectType))) {
            diagnostics.Add(new ExportDiagnostic {
                Severity = DiagnosticSeverity.Warning,
                Category = ExportDiagnosticCategory.ViewSupport,
                SupportLevel = ExportSupportLevel.Partial,
                Message = "檢視表目前僅匯出物件與欄位中繼資料，不包含定義 SQL、相依性與索引/主鍵明細。",
                AffectedObject = $"{viewObject.SchemaName}.{viewObject.ObjectName}"
            });
        }

        int routinesWithoutDefinition = filteredRoutines.Count(x => string.IsNullOrWhiteSpace(x.RoutineDefinition));
        if (routinesWithoutDefinition > 0) {
            diagnostics.Add(new ExportDiagnostic {
                Severity = DiagnosticSeverity.Warning,
                Category = ExportDiagnosticCategory.RoutineSupport,
                SupportLevel = ExportSupportLevel.Partial,
                Message = $"共 {routinesWithoutDefinition} 個程序或函數未取得定義內容，可能因權限不足、物件加密或資料庫限制而無法完整文件化。"
            });
        }

        return new FilteredSchemaExport {
            Objects = filteredObjects,
            Columns = filteredColumns,
            Indexes = filteredIndexes,
            Routines = filteredRoutines,
            Relationships = relationships
        };
    }

    private static bool ShouldIncludeObject(DatabaseObjectSchema databaseObject, ExportProfile profile) {
        if (!IsMatch(databaseObject.SchemaName, profile.IncludeSchemas, profile.ExcludeSchemas)) {
            return false;
        }

        return IsMatchObjectName(databaseObject, profile.IncludeObjects, profile.ExcludeObjects);
    }

    private static bool ShouldIncludeRoutine(DatabaseRoutineSchema routine, ExportProfile profile) {
        if (!IsMatch(routine.SchemaName, profile.IncludeSchemas, profile.ExcludeSchemas)) {
            return false;
        }

        return IsMatchRoutineName(routine, profile.IncludeObjects, profile.ExcludeObjects);
    }

    private static bool IsMatchObjectName(DatabaseObjectSchema databaseObject, IReadOnlyCollection<string> includePatterns, IReadOnlyCollection<string> excludePatterns) {
        IReadOnlyList<string> activeIncludePatterns = GetActivePatterns(includePatterns);
        IReadOnlyList<string> activeExcludePatterns = GetActivePatterns(excludePatterns);
        string qualifiedName = $"{databaseObject.SchemaName}.{databaseObject.ObjectName}";
        bool isIncluded = activeIncludePatterns.Count == 0 || activeIncludePatterns.Any(pattern => MatchesObjectPattern(databaseObject.ObjectName, qualifiedName, pattern));
        if (!isIncluded || activeExcludePatterns.Count == 0) {
            return isIncluded;
        }

        return !activeExcludePatterns.Any(pattern => MatchesObjectPattern(databaseObject.ObjectName, qualifiedName, pattern));
    }

    private static bool IsMatchRoutineName(DatabaseRoutineSchema routine, IReadOnlyCollection<string> includePatterns, IReadOnlyCollection<string> excludePatterns) {
        IReadOnlyList<string> activeIncludePatterns = GetActivePatterns(includePatterns);
        IReadOnlyList<string> activeExcludePatterns = GetActivePatterns(excludePatterns);
        string schemaQualifiedName = routine.QualifiedName;
        string packageQualifiedName = string.IsNullOrWhiteSpace(routine.ContainerName) ? "" : $"{routine.ContainerName}.{routine.RoutineName}";
        bool isIncluded = activeIncludePatterns.Count == 0 || activeIncludePatterns.Any(pattern => MatchesRoutinePattern(routine.RoutineName, packageQualifiedName, schemaQualifiedName, pattern));
        if (!isIncluded || activeExcludePatterns.Count == 0) {
            return isIncluded;
        }

        return !activeExcludePatterns.Any(pattern => MatchesRoutinePattern(routine.RoutineName, packageQualifiedName, schemaQualifiedName, pattern));
    }

    private static bool MatchesObjectPattern(string objectName, string qualifiedName, string pattern) {
        return pattern.Contains('.', StringComparison.Ordinal)
            ? MatchesPattern(qualifiedName, pattern)
            : MatchesPattern(objectName, pattern);
    }

    private static bool MatchesRoutinePattern(string routineName, string packageQualifiedName, string schemaQualifiedName, string pattern) {
        if (pattern.Contains('.', StringComparison.Ordinal)) {
            return MatchesPattern(schemaQualifiedName, pattern)
                || (!string.IsNullOrWhiteSpace(packageQualifiedName) && MatchesPattern(packageQualifiedName, pattern));
        }

        return MatchesPattern(routineName, pattern) || (!string.IsNullOrWhiteSpace(packageQualifiedName) && MatchesPattern(packageQualifiedName, pattern));
    }

    private static bool IsMatch(string value, IReadOnlyCollection<string> includePatterns, IReadOnlyCollection<string> excludePatterns) {
        IReadOnlyList<string> activeIncludePatterns = GetActivePatterns(includePatterns);
        IReadOnlyList<string> activeExcludePatterns = GetActivePatterns(excludePatterns);
        bool isIncluded = activeIncludePatterns.Count == 0 || activeIncludePatterns.Any(pattern => MatchesPattern(value, pattern));
        if (!isIncluded || activeExcludePatterns.Count == 0) {
            return isIncluded;
        }

        return !activeExcludePatterns.Any(pattern => MatchesPattern(value, pattern));
    }

    private static IReadOnlyList<string> GetActivePatterns(IEnumerable<string> patterns) {
        return patterns
            .Select(pattern => pattern.Trim())
            .Where(pattern => !string.IsNullOrWhiteSpace(pattern))
            .ToList();
    }

    private static bool MatchesPattern(string value, string pattern) {
        if (string.IsNullOrWhiteSpace(pattern)) {
            return false;
        }

        string regexPattern = "^" + Regex.Escape(pattern.Trim()).Replace("\\*", ".*", StringComparison.Ordinal).Replace("\\?", ".", StringComparison.Ordinal) + "$";
        return Regex.IsMatch(value, regexPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static OutputPlan BuildOutputPlan(string connectionName, string exportPath, ExportResultOptions resultOptions, List<ExportDiagnostic> diagnostics) {
        string normalizedConnectionName = SanitizeFileNameSegment(connectionName);
        if (!string.Equals(normalizedConnectionName, connectionName, StringComparison.Ordinal)) {
            diagnostics.Add(new ExportDiagnostic {
                Severity = DiagnosticSeverity.Info,
                Category = ExportDiagnosticCategory.Naming,
                Message = $"輸出檔名已依 Windows 檔名限制調整為「{normalizedConnectionName}」。"
            });
        }

        SpreadsheetDocument document = SpreadsheetManager.CreateDocument();
        string basicFileName = $"TableSchema_{normalizedConnectionName}";
        if (resultOptions.UseTimestamp) {
            string timestamp = DateTimeOffset.Now.ToString(resultOptions.TimestampFormat, CultureInfo.InvariantCulture);
            basicFileName = $"{basicFileName}_{timestamp}";
        }

        string filePath = Path.Combine(exportPath, $"{basicFileName}{document.FileNameExtension}");
        string resolvedFilePath = ResolveOutputFilePath(filePath, resultOptions.OverwriteStrategy, diagnostics);
        return new OutputPlan(resolvedFilePath);
    }

    private static string ResolveOutputFilePath(string filePath, OverwriteStrategy overwriteStrategy, List<ExportDiagnostic> diagnostics) {
        if (!File.Exists(filePath)) {
            return filePath;
        }

        return overwriteStrategy switch {
            OverwriteStrategy.Overwrite => RegisterOverwrite(filePath, diagnostics),
            OverwriteStrategy.AppendSuffix => RegisterAppendedSuffix(filePath, diagnostics),
            OverwriteStrategy.Fail => throw new ExportOutputException($"輸出檔案已存在：{filePath}"),
            _ => throw new ExportOutputException($"不支援的覆寫策略：{overwriteStrategy}")
        };
    }

    private static string RegisterOverwrite(string filePath, List<ExportDiagnostic> diagnostics) {
        diagnostics.Add(new ExportDiagnostic {
            Severity = DiagnosticSeverity.Info,
            Category = ExportDiagnosticCategory.Naming,
            Message = $"輸出檔案已存在，將直接覆寫：{Path.GetFileName(filePath)}"
        });
        return filePath;
    }

    private static string RegisterAppendedSuffix(string filePath, List<ExportDiagnostic> diagnostics) {
        string resolvedFilePath = GenerateUniqueFilePath(filePath);
        diagnostics.Add(new ExportDiagnostic {
            Severity = DiagnosticSeverity.Info,
            Category = ExportDiagnosticCategory.Naming,
            Message = $"輸出檔案已存在，已改用檔名：{Path.GetFileName(resolvedFilePath)}"
        });
        return resolvedFilePath;
    }

    private static string GenerateUniqueFilePath(string filePath) {
        string? directoryPath = Path.GetDirectoryName(filePath);
        string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(filePath);
        string extension = Path.GetExtension(filePath);
        for (int suffixIndex = 1; ; suffixIndex++) {
            string candidateFilePath = Path.Combine(directoryPath ?? "", $"{fileNameWithoutExtension}_{suffixIndex}{extension}");
            if (!File.Exists(candidateFilePath)) {
                return candidateFilePath;
            }
        }
    }

    private static async Task BuildExportFileAsync(
        string filePath, FilteredSchemaExport filteredExport, List<ExportDiagnostic> diagnostics,
        ExcelStyleSet styles, IProgress<ExportProgress>? progress, CancellationToken cancellationToken
    ) {
        try {
            await Task.Run(() => {
                cancellationToken.ThrowIfCancellationRequested();
                Dictionary<DatabaseObjectKey, string> sheetNames = BuildSheetNames(filteredExport.Objects, diagnostics);
                SpreadsheetDocument document = SpreadsheetManager.CreateDocument();
                // Excel 以預設字型換算欄寬與列高，因此預設字型須與儲存格字型一致。
                document.SetDefaultFont(styles.BaseFont);

                BuildTableListSheet(document, filteredExport.Objects, sheetNames, styles);
                ReportProgress(progress, ExportStage.GeneratingExport, "正在建立資料表清單工作表...", 52);
                cancellationToken.ThrowIfCancellationRequested();

                BuildColumnListSheet(document, filteredExport.Columns, styles);
                ReportProgress(progress, ExportStage.GeneratingExport, "正在建立欄位清單工作表...", 58);
                cancellationToken.ThrowIfCancellationRequested();

                BuildRoutineListSheet(document, filteredExport.Routines, styles);
                ReportProgress(progress, ExportStage.GeneratingExport, "正在建立程序與函數清單工作表...", 64);
                cancellationToken.ThrowIfCancellationRequested();

                BuildRelationshipListSheet(document, filteredExport.Relationships, styles);
                ReportProgress(progress, ExportStage.GeneratingExport, "正在建立外鍵關聯清單工作表...", 66);
                cancellationToken.ThrowIfCancellationRequested();

                if (diagnostics.Count > 0) {
                    BuildDiagnosticsSheet(document, diagnostics, styles);
                }

                BuildTableDetailSheets(
                    document,
                    filteredExport.Objects,
                    filteredExport.Columns,
                    filteredExport.Indexes,
                    filteredExport.Relationships,
                    sheetNames,
                    styles,
                    progress,
                    cancellationToken
                );
                cancellationToken.ThrowIfCancellationRequested();
                ReportProgress(progress, ExportStage.GeneratingExport, "正在寫入 Excel 檔案...", 88);
                byte[] content = document.Export();
                AtomicFileWriter.Write(filePath, x => File.WriteAllBytes(x, content), cancellationToken);
            }, cancellationToken).ConfigureAwait(false);
        } catch (OperationCanceledException) {
            throw;
        } catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException or PathTooLongException) {
            throw new ExportOutputException($"無法寫入輸出檔案：{filePath}", ex);
        }
    }

    private void TryOpenOutputFolder(string? outputDirectoryPath, List<ExportDiagnostic> diagnostics) {
        if (string.IsNullOrWhiteSpace(outputDirectoryPath)) {
            return;
        }

        if (outputFolderLauncher is null) {
            diagnostics.Add(new ExportDiagnostic {
                Severity = DiagnosticSeverity.Warning,
                Category = ExportDiagnosticCategory.General,
                Message = "匯出完成，但目前執行環境未提供開啟資料夾功能。"
            });
            return;
        }

        try {
            outputFolderLauncher.Open(outputDirectoryPath);
        } catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) {
            diagnostics.Add(new ExportDiagnostic {
                Severity = DiagnosticSeverity.Warning,
                Category = ExportDiagnosticCategory.General,
                Message = $"匯出完成，但無法自動開啟輸出資料夾：{ex.Message}"
            });
        }
    }

    private static void RegisterExecutionDiagnostic(FilteredSchemaExport filteredExport, List<ExportDiagnostic> diagnostics, ExportExecutionSummary executionSummary) {
        int warningCount = diagnostics.Count(x => x.Severity == DiagnosticSeverity.Warning);
        diagnostics.Add(new ExportDiagnostic {
            Severity = DiagnosticSeverity.Info,
            Category = ExportDiagnosticCategory.Execution,
            Message = string.Create(CultureInfo.InvariantCulture, $"匯出摘要：耗時 {executionSummary.TotalDuration.TotalMilliseconds:N0} ms；物件 {filteredExport.Objects.Count}、欄位 {filteredExport.Columns.Count}、索引 {filteredExport.Indexes.Count}、關聯 {filteredExport.Relationships.Count}、程序/函數 {filteredExport.Routines.Count}；警告 {warningCount}。各階段耗時：驗證 {executionSummary.ValidationDuration.TotalMilliseconds:N0} ms、載入 {executionSummary.SchemaLoadDuration.TotalMilliseconds:N0} ms、篩選 {executionSummary.FilteringDuration.TotalMilliseconds:N0} ms、Excel {executionSummary.WorkbookDuration.TotalMilliseconds:N0} ms、收尾 {executionSummary.ArtifactDuration.TotalMilliseconds:N0} ms。")
        });
    }

    private static void ReportProgress(IProgress<ExportProgress>? progress, ExportStage stage, string message, int? percentComplete) {
        progress?.Report(new ExportProgress { Stage = stage, Message = message, PercentComplete = percentComplete });
    }

    private static void BuildTableListSheet(
        SpreadsheetDocument document,
        IReadOnlyList<DatabaseObjectSchema> databaseObjects,
        IReadOnlyDictionary<DatabaseObjectKey, string> sheetNames,
        ExcelStyleSet styles
    ) {
        ExcelRowStyles<DatabaseObjectSchema> rows = new(styles, databaseObjects);
        CellStyle header = styles.Header;
        RecordSetTemplate<DatabaseObjectSchema> template = new(databaseObjects);
        template.Columns.Add("Schema", x => x.SchemaName, header, x => rows.Left(x.Record))
            .Add(
                "名稱", x => x.ObjectName,
                x => x.UseHyperlink(ctx => new WorkbookHyperlink(sheetNames[ctx.Record.ObjectKey], HyperlinkTargetCell)),
                header, x => styles.Hyperlink(rows.Left(x.Record))
            )
            .Add("類型", x => x.ObjectType, header, x => rows.Left(x.Record))
            .Add("描述", x => x.ObjectDescription, header, x => rows.Left(x.Record));

        SheetDefinition sheet = document.CreateSheet(TableListSheetName)
            .AddTemplate(template)
            .SetColumnWidth(0, 14D)
            .SetColumnWidth(1, 40D)
            .SetColumnWidth(2, 15D)
            .SetColumnWidth(3, 50D);
        styles.ApplyListSheet(sheet);
    }

    private static void BuildColumnListSheet(
        SpreadsheetDocument document,
        IReadOnlyList<DatabaseColumnSchema> columns,
        ExcelStyleSet styles
    ) {
        ExcelRowStyles<DatabaseColumnSchema> rows = new(styles, columns);
        CellStyle header = styles.Header;
        RecordSetTemplate<DatabaseColumnSchema> template = new(columns);
        template.Columns.Add("Schema", x => x.SchemaName, header, x => rows.Left(x.Record))
            .Add("物件名稱", x => x.ObjectName, header, x => rows.Left(x.Record))
            .Add("欄位名稱", x => x.ColumnName, header, x => rows.Left(x.Record))
            .Add("欄位型別", x => x.ColumnType, header, x => rows.Left(x.Record))
            .Add("預設值", x => x.ColumnDefault, header, x => rows.Left(x.Record))
            .Add("是否允許 Null", x => x.IsNullable, header, x => rows.Center(x.Record))
            .Add("是否為 PK", x => x.IsPrimaryKey, header, x => rows.Center(x.Record))
            .Add("是否為 Identity", x => x.IsIdentity, header, x => rows.Center(x.Record))
            .Add("描述", x => x.ColumnDescription, header, x => rows.Left(x.Record));

        SheetDefinition sheet = document.CreateSheet("資料表欄位清單")
            .AddTemplate(template)
            .SetColumnWidth(0, 14D)
            .SetColumnWidth(1, 40D)
            .SetColumnWidth(2, 30D)
            .SetColumnWidth(3, 30D)
            .SetColumnWidth(4, 15D)
            .SetColumnWidth(5, 15D)
            .SetColumnWidth(6, 15D)
            .SetColumnWidth(7, 15D)
            .SetColumnWidth(8, 50D);
        styles.ApplyListSheet(sheet);
    }

    private static void BuildRoutineListSheet(
        SpreadsheetDocument document,
        IReadOnlyList<DatabaseRoutineSchema> routines,
        ExcelStyleSet styles
    ) {
        ExcelRowStyles<DatabaseRoutineSchema> rows = new(styles, routines);
        CellStyle header = styles.Header;
        RecordSetTemplate<DatabaseRoutineSchema> template = new(routines);
        template.Columns.Add("Schema", x => x.SchemaName, header, x => rows.Left(x.Record))
            .Add("容器", x => x.ContainerName, header, x => rows.Left(x.Record))
            .Add("名稱", x => x.RoutineName, header, x => rows.Left(x.Record))
            .Add("類型", x => x.RoutineType, header, x => rows.Left(x.Record))
            .Add("Overload", x => x.OverloadIdentifier, header, x => rows.Left(x.Record))
            .Add(
                "參數", x => x.ParameterSignature, x => x.UseValue(static value => NormalizeMultilineText(value.Value)),
                header, x => rows.Left(x.Record)
            )
            .Add("回傳型別", x => x.ReturnType, header, x => rows.Left(x.Record))
            .Add("描述", x => x.RoutineDescription, header, x => rows.Left(x.Record))
            .Add(
                "定義", x => x.RoutineDefinition, x => x.UseValue(static value => NormalizeMultilineText(value.Value)),
                header, x => rows.Left(x.Record)
            );

        SheetDefinition sheet = document.CreateSheet("程序與函數清單")
            .AddTemplate(template)
            .SetColumnWidth(0, 14D)
            .SetColumnWidth(1, 20D)
            .SetColumnWidth(2, 30D)
            .SetColumnWidth(3, 12D)
            .SetColumnWidth(4, 12D)
            .SetColumnWidth(5, 45D)
            .SetColumnWidth(6, 18D)
            .SetColumnWidth(7, 40D)
            .SetColumnWidth(8, 90D);
        styles.ApplyListSheet(sheet);
    }

    private static void BuildRelationshipListSheet(
        SpreadsheetDocument document,
        IReadOnlyList<DatabaseForeignKeySchema> relationships,
        ExcelStyleSet styles
    ) {
        ExcelRowStyles<DatabaseForeignKeySchema> rows = new(styles, relationships);
        CellStyle header = styles.Header;
        RecordSetTemplate<DatabaseForeignKeySchema> template = new(relationships);
        template.Columns.Add("外鍵名稱", x => x.ForeignKeyName, header, x => rows.Left(x.Record))
            .Add("來源 Schema", x => x.SourceSchemaName, header, x => rows.Left(x.Record))
            .Add("來源資料表", x => x.SourceTableName, header, x => rows.Left(x.Record))
            .Add("來源欄位", x => x.SourceColumnName, header, x => rows.Left(x.Record))
            .Add("參考 Schema", x => x.ReferencedSchemaName, header, x => rows.Left(x.Record))
            .Add("參考資料表", x => x.ReferencedTableName, header, x => rows.Left(x.Record))
            .Add("參考欄位", x => x.ReferencedColumnName, header, x => rows.Left(x.Record))
            .Add("欄位順序", x => x.ColumnOrder, header, x => rows.Center(x.Record));

        SheetDefinition sheet = document.CreateSheet("外鍵關聯清單")
            .AddTemplate(template)
            .SetColumnWidth(0, 36D)
            .SetColumnWidth(1, 18D)
            .SetColumnWidth(2, 32D)
            .SetColumnWidth(3, 28D)
            .SetColumnWidth(4, 18D)
            .SetColumnWidth(5, 32D)
            .SetColumnWidth(6, 28D)
            .SetColumnWidth(7, 12D);
        styles.ApplyListSheet(sheet);
    }

    private static void BuildDiagnosticsSheet(
        SpreadsheetDocument document,
        IReadOnlyList<ExportDiagnostic> diagnostics,
        ExcelStyleSet styles
    ) {
        ExcelRowStyles<ExportDiagnostic> rows = new(styles, diagnostics);
        CellStyle header = styles.Header;
        RecordSetTemplate<ExportDiagnostic> template = new(diagnostics);
        template.Columns.Add("嚴重性", x => x.SeverityText, header, x => rows.Left(x.Record))
            .Add("類別", x => x.CategoryText, header, x => rows.Left(x.Record))
            .Add("支援層級", x => x.SupportLevelText, header, x => rows.Left(x.Record))
            .Add("影響物件", x => x.AffectedObjectDisplay, header, x => rows.Left(x.Record))
            .Add("訊息", x => x.Message, header, x => rows.Left(x.Record));

        SheetDefinition sheet = document.CreateSheet("匯出診斷")
            .AddTemplate(template)
            .SetColumnWidth(0, 12D)
            .SetColumnWidth(1, 18D)
            .SetColumnWidth(2, 15D)
            .SetColumnWidth(3, 35D)
            .SetColumnWidth(4, 80D);
        styles.ApplyListSheet(sheet);
    }

    private static void BuildTableDetailSheets(
        SpreadsheetDocument document,
        IReadOnlyList<DatabaseObjectSchema> databaseObjects,
        IReadOnlyList<DatabaseColumnSchema> columns,
        IReadOnlyList<DatabaseIndexSchema> indexes,
        IReadOnlyList<DatabaseForeignKeySchema> relationships,
        IReadOnlyDictionary<DatabaseObjectKey, string> sheetNames,
        ExcelStyleSet styles,
        IProgress<ExportProgress>? progress,
        CancellationToken cancellationToken
    ) {
        ILookup<DatabaseObjectKey, DatabaseColumnSchema> columnsByObject = columns.ToLookup(x => x.ObjectKey);
        ILookup<DatabaseObjectKey, DatabaseIndexSchema> indexesByObject = indexes.ToLookup(x => x.ObjectKey);
        ILookup<string, DatabaseForeignKeySchema> relationshipsByObject = relationships.ToLookup(
            x => BuildObjectNameKey(x.SourceSchemaName, x.SourceTableName),
            StringComparer.OrdinalIgnoreCase
        );

        int totalObjects = Math.Max(1, databaseObjects.Count);
        for (int index = 0; index < databaseObjects.Count; index++) {
            cancellationToken.ThrowIfCancellationRequested();
            DatabaseObjectSchema databaseObject = databaseObjects[index];
            DatabaseObjectKey objectKey = databaseObject.ObjectKey;
            SheetDefinition sheet = document.CreateSheet(sheetNames[objectKey]);

            BuildTableDetailSheet(
                sheet, databaseObject,
                columnsByObject[objectKey].OrderBy(x => x.ColumnOrder).ToList(),
                indexesByObject[objectKey].OrderBy(x => x.IndexName, StringComparer.OrdinalIgnoreCase).ToList(),
                relationshipsByObject[BuildObjectNameKey(databaseObject.SchemaName, databaseObject.ObjectName)]
                    .OrderBy(x => x.ForeignKeyName, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(x => x.ColumnOrder)
                    .ToList(),
                styles
            );

            int percent = 68 + (int)Math.Round((double)(index + 1) / totalObjects * 17, MidpointRounding.AwayFromZero);
            ReportProgress(
                progress, ExportStage.GeneratingExport,
                $"正在建立工作表：{databaseObject.SchemaName}.{databaseObject.ObjectName} ({index + 1}/{databaseObjects.Count})",
                percent
            );
        }
    }

    private static void BuildTableDetailSheet(
        SheetDefinition sheet,
        DatabaseObjectSchema databaseObject,
        IReadOnlyList<DatabaseColumnSchema> columns,
        IReadOnlyList<DatabaseIndexSchema> indexes,
        IReadOnlyList<DatabaseForeignKeySchema> relationships,
        ExcelStyleSet styles
    ) {
        CellStyle header = styles.Header;
        (string Text, int ColumnSpan, CellStyle Style)[][] infoRows = [
            [
                ("Schema：", 1, styles.InfoLabel),
                (databaseObject.SchemaName, 2, styles.InfoValue),
                ("物件名稱：", 1, styles.InfoLabel),
                (databaseObject.ObjectName, 2, styles.InfoValue),
                (BackToTableListText, 1, styles.InfoLink)
            ],
            [
                ("類型：", 1, styles.InfoLabel),
                (databaseObject.ObjectType, 2, styles.InfoValue),
                ("資料表描述：", 1, styles.InfoLabel),
                (databaseObject.ObjectDescription ?? "", 3, styles.InfoValue)
            ]
        ];
        GridTemplate headerTemplate = new();
        foreach ((string Text, int ColumnSpan, CellStyle Style)[] infoRow in infoRows) {
            headerTemplate.CreateRow(CalculateInfoRowHeight(styles, infoRow));
            foreach ((string text, int columnSpan, CellStyle style) in infoRow) {
                if (style != styles.InfoLink) {
                    headerTemplate.CreateCell(text, columnSpan, cellStyle: style);
                    continue;
                }

                headerTemplate.CreateCell(cell => {
                    cell.ValueGenerator = static (_, _) => BackToTableListText;
                    cell.HyperlinkGenerator = static (_, _) => new WorkbookHyperlink(TableListSheetName, HyperlinkTargetCell);
                }, cellStyle: style);
            }
        }

        ExcelRowStyles<DatabaseColumnSchema> columnRows = new(styles, columns, IsPrimaryKeyColumn);
        RecordSetTemplate<DatabaseColumnSchema> columnsTemplate = new(columns);
        columnsTemplate.Columns
            .Add("欄位名稱", x => x.ColumnName, header, x => columnRows.Left(x.Record))
            .Add("欄位型別", x => x.ColumnType, header, x => columnRows.Left(x.Record))
            .Add("預設值", x => x.ColumnDefault, header, x => columnRows.Left(x.Record))
            .Add("是否允許 Null", x => x.IsNullable, header, x => columnRows.Center(x.Record))
            .Add("是否為 PK", x => x.IsPrimaryKey, header, x => columnRows.Center(x.Record))
            .Add("是否為 Identity", x => x.IsIdentity, header, x => columnRows.Center(x.Record))
            .Add("描述", x => x.ColumnDescription, header, x => columnRows.Left(x.Record));

        sheet.AddTemplate(headerTemplate)
            .AddTemplate(columnsTemplate);

        if (indexes.Count > 0) {
            ExcelRowStyles<DatabaseIndexSchema> indexRows = new(styles, indexes);
            RecordSetTemplate<DatabaseIndexSchema> indexesTemplate = new(indexes);
            indexesTemplate.Columns.Add("索引名稱", x => x.IndexName, header, x => indexRows.Left(x.Record))
                .Add("是否為 PK", x => x.IsPrimaryKey, header, x => indexRows.Center(x.Record))
                .Add("是否為叢集索引", x => x.IsClustered, header, x => indexRows.Center(x.Record))
                .Add("是否為唯一索引", x => x.IsUnique, header, x => indexRows.Center(x.Record))
                .Add(
                    "欄位", x => x.Columns, x => x.UseValue(static value => NormalizeMultilineText(value.Value)),
                    header, x => indexRows.Left(x.Record)
                )
                .Add(
                    "Include 欄位", x => x.IncludedColumns,
                    x => x.UseValue(static value => NormalizeMultilineText(value.Value)),
                    header, x => indexRows.Left(x.Record)
                );

            sheet.AddTemplate(new GridTemplate().CreateRow())
                .AddTemplate(indexesTemplate);
        }

        if (relationships.Count > 0) {
            ExcelRowStyles<DatabaseForeignKeySchema> relationRows = new(styles, relationships);
            RecordSetTemplate<DatabaseForeignKeySchema> relationshipsTemplate = new(relationships);
            relationshipsTemplate.Columns.Add("外鍵名稱", x => x.ForeignKeyName, header, x => relationRows.Left(x.Record))
                .Add("來源欄位", x => x.SourceColumnName, header, x => relationRows.Left(x.Record))
                .Add("參考 Schema", x => x.ReferencedSchemaName, header, x => relationRows.Left(x.Record))
                .Add("參考資料表", x => x.ReferencedTableName, header, x => relationRows.Left(x.Record))
                .Add("參考欄位", x => x.ReferencedColumnName, header, x => relationRows.Left(x.Record))
                .Add("欄位順序", x => x.ColumnOrder, header, x => relationRows.Center(x.Record));

            sheet.AddTemplate(new GridTemplate().CreateRow())
                .AddTemplate(relationshipsTemplate);
        }

        for (int column = 0; column < TableDetailColumnWidths.Length; column++) {
            sheet.SetColumnWidth(column, TableDetailColumnWidths[column]);
        }

        styles.ApplyDetailSheet(sheet);
    }

    private static double CalculateInfoRowHeight(
        ExcelStyleSet styles,
        IReadOnlyList<(string Text, int ColumnSpan, CellStyle Style)> cells
    ) {
        List<ExcelRowHeightCell> measuredCells = [];
        int column = 0;
        foreach ((string text, int columnSpan, CellStyle style) in cells) {
            double width = TableDetailColumnWidths.Skip(column).Take(columnSpan).Sum();
            bool isBold = style.Font.Style.HasFlag(FontStyles.Bold);
            measuredCells.Add(new ExcelRowHeightCell(text, width, isBold));
            column += columnSpan;
        }

        return ExcelRowHeightCalculator.Calculate(measuredCells, styles.BaseFont.Size);
    }

    private static bool IsPrimaryKeyColumn(DatabaseColumnSchema column) {
        // IsPrimaryKey 由各資料庫提供者以字串回傳，判定值與 SchemaSummaryMarkdownBuilder 共用 SchemaFlags。
        return SchemaFlags.IsTrue(column.IsPrimaryKey);
    }

    private static string BuildObjectNameKey(string schemaName, string objectName) {
        return schemaName + "\0" + objectName;
    }

    private static Dictionary<DatabaseObjectKey, string> BuildSheetNames(IEnumerable<DatabaseObjectSchema> databaseObjects, List<ExportDiagnostic> diagnostics) {
        Dictionary<DatabaseObjectKey, string> sheetNames = [];
        HashSet<string> usedSheetNames = new(StringComparer.OrdinalIgnoreCase) {
            TableListSheetName, "資料表欄位清單", "程序與函數清單", "外鍵關聯清單", "匯出診斷"
        };
        foreach (DatabaseObjectSchema databaseObject in databaseObjects) {
            string originalName = $"{databaseObject.SchemaName}.{databaseObject.ObjectName}";
            string sanitizedName = SanitizeSheetName(originalName);
            string sheetName = CreateUniqueSheetName(sanitizedName, usedSheetNames);

            if (!string.Equals(sheetName, originalName, StringComparison.Ordinal)) {
                diagnostics.Add(new ExportDiagnostic {
                    Severity = DiagnosticSeverity.Info,
                    Category = ExportDiagnosticCategory.Naming,
                    Message = $"工作表名稱已調整為「{sheetName}」以符合 Excel 限制。", AffectedObject = originalName
                });
            }

            sheetNames.Add(databaseObject.ObjectKey, sheetName);
        }

        return sheetNames;
    }

    private static string CreateUniqueSheetName(string baseName, ISet<string> usedSheetNames) {
        string normalizedBaseName = string.IsNullOrWhiteSpace(baseName) ? "Sheet" : baseName;
        string candidateName = TrimSheetName(normalizedBaseName);
        if (usedSheetNames.Add(candidateName)) {
            return candidateName;
        }

        int suffixIndex = 1;
        while (true) {
            string suffix = $"~{suffixIndex}";
            string trimmedBaseName = TrimSheetName(normalizedBaseName, suffix.Length);

            candidateName = $"{trimmedBaseName}{suffix}";
            if (usedSheetNames.Add(candidateName)) {
                return candidateName;
            }
            suffixIndex++;
        }
    }

    private static string TrimSheetName(string value, int reservedSuffixLength = 0) {
        int maxLength = Math.Max(1, MaxSheetNameLength - reservedSuffixLength);
        return value.Length <= maxLength ? value : value[..maxLength];
    }

    private static string SanitizeSheetName(string value) {
        StringBuilder stringBuilder = new(value.Length);
        foreach (char character in value) {
            stringBuilder.Append(InvalidSheetNameCharacters.Contains(character) ? '_' : character);
        }
        return stringBuilder.ToString().Trim();
    }

    private static string SanitizeFileNameSegment(string value) {
        StringBuilder stringBuilder = new(value.Length);
        foreach (char character in value.Trim()) {
            stringBuilder.Append(Path.GetInvalidFileNameChars().Contains(character) ? '_' : character);
        }

        string sanitized = stringBuilder.ToString().Trim().TrimEnd('.', ' ');
        return string.IsNullOrWhiteSpace(sanitized) ? "Connection" : sanitized;
    }

    private static bool IsViewObjectType(string objectType) {
        return string.Equals(objectType, "VIEW", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeMultilineText(string? value) {
        if (string.IsNullOrWhiteSpace(value)) {
            return "";
        }

        return value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\\n", "\n", StringComparison.Ordinal).Replace("\n", Environment.NewLine, StringComparison.Ordinal);
    }

    [LoggerMessage(EventId = 2000, Level = LogLevel.Information, Message = "Starting schema export for connection {connectionName} ({databaseType}) using profile {profileName}.")]
    private static partial void LogExportStarted(ILogger logger, string connectionName, DatabaseType databaseType, string profileName);

    [LoggerMessage(EventId = 2001, Level = LogLevel.Information, Message = "Schema export completed for {connectionName} in {elapsedMilliseconds} ms. Objects={objectCount}, Columns={columnCount}, Indexes={indexCount}, Relationships={relationshipCount}, Routines={routineCount}, Warnings={warningCount}, Output={outputFilePath}. Validation={validationMilliseconds} ms, Load={loadMilliseconds} ms, Filter={filterMilliseconds} ms, Workbook={workbookMilliseconds} ms, Finalize={finalizeMilliseconds} ms.")]
    private static partial void LogExportCompleted(ILogger logger, string connectionName, double elapsedMilliseconds, int objectCount, int columnCount, int indexCount, int relationshipCount, int routineCount, int warningCount, string outputFilePath, double validationMilliseconds, double loadMilliseconds, double filterMilliseconds, double workbookMilliseconds, double finalizeMilliseconds);

    [LoggerMessage(EventId = 2002, Level = LogLevel.Warning, Message = "Schema export for {connectionName} was cancelled during {stage} after {elapsedMilliseconds} ms.")]
    private static partial void LogExportCancelled(ILogger logger, string connectionName, ExportStage stage, double elapsedMilliseconds);

    [LoggerMessage(EventId = 2003, Level = LogLevel.Error, Message = "Schema export failed for {connectionName} during {stage} after {elapsedMilliseconds} ms. Profile={profileName}, DatabaseType={databaseType}, WarningCount={warningCount}, DiagnosticCount={diagnosticCount}, Output={outputFilePath}.")]
    private static partial void LogExportFailed(ILogger logger, Exception exception, string connectionName, ExportStage stage, double elapsedMilliseconds, string profileName, DatabaseType databaseType, int warningCount, int diagnosticCount, string outputFilePath);
}

