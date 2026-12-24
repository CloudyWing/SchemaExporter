using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Core.SchemaProviders;
using static CloudyWing.SchemaExporter.Core.Tests.Exporting.ExcelStyleTestData;

namespace CloudyWing.SchemaExporter.Core.Tests.Exporting;

/// <summary>
/// 依字型與字級產生含長內容的活頁簿，供以 Excel 開啟量測是否截斷。
/// </summary>
/// <remarks>
/// 測試只產生檔案，量測需要安裝 Excel，因此不隨一般測試執行。輸出目錄由環境變數 <c>SCHEMAEXPORTER_TRUNCATION_OUTPUT</c> 指定。
/// </remarks>
[TestFixture]
[Explicit("產生 Excel 截斷量測用的檔案，需以 SCHEMAEXPORTER_TRUNCATION_OUTPUT 指定輸出目錄。")]
public sealed class ExcelTruncationMatrixTests {
    private const string OutputVariable = "SCHEMAEXPORTER_TRUNCATION_OUTPUT";
    private const string LongIdentifier = "CustomerOrderFulfillmentHistoryArchiveSnapshotIdentifierKey1";

    [OneTimeSetUp]
    public void OneTimeSetUp() {
        SpreadsheetExporterBootstrapper.Configure();
    }

    [TestCase("微軟正黑體")]
    [TestCase("新細明體")]
    [TestCase("Calibri")]
    [TestCase("Arial")]
    public async Task ExportAsync_ForEverySupportedFontSize_WritesWorkbook(string fontName) {
        string? root = Environment.GetEnvironmentVariable(OutputVariable);
        if (string.IsNullOrWhiteSpace(root)) {
            Assert.Ignore($"未設定 {OutputVariable}。");
        }

        string directory = Path.Combine(root!, fontName);
        Directory.CreateDirectory(directory);
        SchemaExportOrchestrator sut = CreateOrchestrator(CreateProviderFactory(CreateLongContentExport()));

        for (int fontSize = 8; fontSize <= 20; fontSize++) {
            ExcelStyleOptions style = new() { FontName = fontName, FontSize = fontSize };

            string path = await ExportAsync(sut, directory, style, $"size{fontSize:00}");

            Assert.That(File.Exists(path), Is.True);
        }
    }

    private static DatabaseSchemaExport CreateLongContentExport() {
        string chineseDescription = string.Concat(Enumerable.Repeat("此欄位記錄客戶訂單出貨歷程與對應的倉儲作業狀態，供報表彙整使用。", 7))[..200];
        const string englishSentence =
            "The customer order fulfillment history keeps every warehouse movement so that monthly reports can be reconciled with the accounting system.";
        const string longChineseName = "客戶訂單出貨歷程封存快照對照資料表含倉儲異動紀錄";
        const string procedureDefinition = """
            CREATE PROCEDURE dbo.usp_ArchiveOrderHistory
                @CutoffDate datetime2,
                @BatchSize int = 1000
            AS
            BEGIN
                SET NOCOUNT ON;
                INSERT INTO dbo.OrderHistoryArchive (OrderId, ArchivedAt)
                SELECT TOP (@BatchSize) OrderId, SYSUTCDATETIME() FROM dbo.OrderHistory WHERE CreatedAt < @CutoffDate;
            END
            """;
        (string Name, string Description)[] objects = [
            (LongIdentifier, chineseDescription),
            (longChineseName, englishSentence)
        ];

        return new DatabaseSchemaExport {
            Objects = [
                .. objects.Select(x => new DatabaseObjectSchema {
                    SchemaName = "dbo",
                    ObjectName = x.Name,
                    ObjectType = "BASE TABLE",
                    ObjectDescription = x.Description
                })
            ],
            Columns = [
                .. objects.SelectMany(x => new[] {
                    CreateColumn(x.Name, LongIdentifier, "nvarchar(max)", "YES", 1, chineseDescription),
                    CreateColumn(x.Name, "中文欄位名稱用於驗證全形字換行行為", "decimal(38, 10)", "NO", 2, englishSentence),
                    CreateColumn(x.Name, "Id", "uniqueidentifier", "NO", 3, "識別碼")
                })
            ],
            Indexes = [
                .. objects.Select(x => new DatabaseIndexSchema {
                    SchemaName = "dbo",
                    ObjectName = x.Name,
                    ObjectType = "BASE TABLE",
                    IndexName = "IX_" + LongIdentifier,
                    IsPrimaryKey = "NO",
                    IsClustered = "NO",
                    IsUnique = "NO",
                    Columns = LongIdentifier + ", Id, CreatedAt, ModifiedAt",
                    IncludedColumns = englishSentence
                })
            ],
            Routines = [
                new DatabaseRoutineSchema {
                    SchemaName = "dbo",
                    RoutineName = "usp_" + LongIdentifier,
                    RoutineType = "PROCEDURE",
                    ParameterSignature = "@CutoffDate datetime2, @BatchSize int",
                    RoutineDescription = chineseDescription,
                    RoutineDefinition = procedureDefinition
                }
            ],
            Relationships = [
                .. objects.Select(x => new DatabaseForeignKeySchema {
                    ForeignKeyName = "FK_" + LongIdentifier,
                    SourceSchemaName = "dbo",
                    SourceTableName = x.Name,
                    SourceColumnName = LongIdentifier,
                    ReferencedSchemaName = "dbo",
                    ReferencedTableName = longChineseName,
                    ReferencedColumnName = LongIdentifier,
                    ColumnOrder = 1
                })
            ]
        };
    }

    private static DatabaseColumnSchema CreateColumn(
        string objectName,
        string name,
        string type,
        string isNullable,
        int order,
        string description
    ) {
        return new DatabaseColumnSchema {
            SchemaName = "dbo",
            ObjectName = objectName,
            ObjectType = "BASE TABLE",
            ColumnName = name,
            ColumnType = type,
            ColumnDefault = order == 1 ? "(N'" + LongIdentifier + "')" : null,
            IsNullable = isNullable,
            IsPrimaryKey = name == "Id" ? "YES" : "NO",
            IsIdentity = "NO",
            ColumnDescription = description,
            ColumnOrder = order
        };
    }
}
