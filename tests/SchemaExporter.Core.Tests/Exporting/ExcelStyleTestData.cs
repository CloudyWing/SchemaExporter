using System.Drawing;
using ClosedXML.Excel;
using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Core.SchemaProviders;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace CloudyWing.SchemaExporter.Core.Tests.Exporting;

/// <summary>
/// 提供 Excel 樣式測試使用的測試資料、匯出輔助與活頁簿讀回輔助。
/// </summary>
internal static class ExcelStyleTestData {
    public const string TableListSheetName = "資料表清單";
    public const string ColumnListSheetName = "資料表欄位清單";
    public const string RoutineListSheetName = "程序與函數清單";
    public const string RelationshipListSheetName = "外鍵關聯清單";
    public const string DiagnosticsSheetName = "匯出診斷";
    public const string DetailSheetName = "dbo.Users";

    public static readonly string[] ListSheetNames = [
        TableListSheetName,
        ColumnListSheetName,
        RoutineListSheetName,
        RelationshipListSheetName,
        DiagnosticsSheetName
    ];

    /// <summary>
    /// 建立含一個資料表（欄位依 ColumnOrder 為 Name、Id（PK）、CreatedAt）、兩個索引、一個外鍵與一個程序的結構描述。
    /// </summary>
    public static DatabaseSchemaExport CreateSchemaExport(bool includeRoutinesAndRelationships = true) {
        return new DatabaseSchemaExport {
            Objects = [
                new DatabaseObjectSchema {
                    SchemaName = "dbo",
                    ObjectName = "Users",
                    ObjectType = "TABLE",
                    ObjectDescription = "Users table"
                }
            ],
            Columns = [
                CreateColumn("Name", "nvarchar(50)", "NO", "NO", 1),
                CreateColumn("Id", "int", "NO", "YES", 2),
                CreateColumn("CreatedAt", "datetime2", "NO", "NO", 3)
            ],
            Indexes = [
                CreateIndex("IX_Users_Name", "NO", "Name"),
                CreateIndex("PK_Users", "YES", "Id")
            ],
            Routines = includeRoutinesAndRelationships
                ? [
                    new DatabaseRoutineSchema {
                        SchemaName = "dbo",
                        RoutineName = "usp_GetUsers",
                        RoutineType = "PROCEDURE",
                        ParameterSignature = "@IsActive bit",
                        RoutineDescription = "Returns users",
                        RoutineDefinition = "SELECT 1;"
                    }
                ]
                : [],
            Relationships = includeRoutinesAndRelationships
                ? [
                    new DatabaseForeignKeySchema {
                        ForeignKeyName = "FK_Users_Customers",
                        SourceSchemaName = "dbo",
                        SourceTableName = "Users",
                        SourceColumnName = "Id",
                        ReferencedSchemaName = "dbo",
                        ReferencedTableName = "Customers",
                        ReferencedColumnName = "Id",
                        ColumnOrder = 1
                    }
                ]
                : []
        };
    }

    /// <summary>
    /// 建立套用指定內建樣式的設定，其餘屬性維持預設值。
    /// </summary>
    public static ExcelStyleOptions CreatePresetStyle(ExcelStylePresetKind kind) {
        ExcelStyleOptions style = new();
        ExcelStylePresets.Apply(style, kind);

        return style;
    }

    public static SchemaConnection CreateConnection(string name = "Primary") {
        return new SchemaConnection {
            Name = name,
            DatabaseType = DatabaseType.SqlServer,
            ConnectionString = "Server=.;Database=Inline;"
        };
    }

    public static IDatabaseSchemaProviderFactory CreateProviderFactory(
        DatabaseSchemaExport schemaExport,
        bool includeDiagnostic = true
    ) {
        IDatabaseSchemaProviderFactory providerFactory = Substitute.For<IDatabaseSchemaProviderFactory>();
        providerFactory.LoadObjectsAsync(Arg.Any<DatabaseType>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(schemaExport.Objects));
        providerFactory.LoadDetailsAsync(
            Arg.Any<DatabaseType>(),
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<DatabaseObjectSchema>>(),
            Arg.Any<CancellationToken>()
        ).Returns(Task.FromResult(new DatabaseSchemaDetails {
            Columns = schemaExport.Columns,
            Indexes = schemaExport.Indexes,
            Routines = schemaExport.Routines,
            Relationships = schemaExport.Relationships,
            Diagnostics = includeDiagnostic
                ? [new ExportDiagnostic { Severity = DiagnosticSeverity.Warning, Message = "測試診斷" }]
                : []
        }));

        return providerFactory;
    }

    public static SchemaExportOrchestrator CreateOrchestrator(IDatabaseSchemaProviderFactory providerFactory) {
        return new SchemaExportOrchestrator(providerFactory, Substitute.For<ILogger<SchemaExportOrchestrator>>());
    }

    public static SchemaExportRequest CreateRequest(
        string exportPath,
        ExcelStyleOptions excelStyle,
        string connectionName = "Primary"
    ) {
        return new SchemaExportRequest {
            Connection = CreateConnection(connectionName),
            ExportPath = exportPath,
            Profile = new ExportProfile { Name = "Default" },
            ResultOptions = new ExportResultOptions {
                UseTimestamp = false,
                OverwriteStrategy = OverwriteStrategy.Overwrite
            },
            ExcelStyle = excelStyle
        };
    }

    public static async Task<string> ExportAsync(
        SchemaExportOrchestrator orchestrator,
        string exportPath,
        ExcelStyleOptions excelStyle,
        string connectionName = "Primary"
    ) {
        ExportResult result = await orchestrator.ExportAsync(CreateRequest(exportPath, excelStyle, connectionName));

        return result.OutputFilePath;
    }

    public static XLWorkbook OpenWorkbook(string path) {
        // 以複本開啟，避免鎖定輸出檔而使暫存目錄無法刪除。
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        copy.Position = 0;

        return new XLWorkbook(copy);
    }

    public static IEnumerable<IXLCell> AllUsedCells(IXLWorksheet worksheet) {
        return worksheet.CellsUsed(XLCellsUsedOptions.All);
    }

    /// <summary>
    /// 取得 A 欄文字等於指定值的列號（1 起算）。
    /// </summary>
    public static int FindRow(IXLWorksheet worksheet, string columnAText) {
        int lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 0;
        for (int row = 1; row <= lastRow; row++) {
            if (worksheet.Cell(row, 1).GetString() == columnAText) {
                return row;
            }
        }

        throw new InvalidOperationException($"工作表 {worksheet.Name} 找不到 A 欄文字為「{columnAText}」的列。");
    }

    public static IReadOnlyList<IXLCell> RowCells(IXLWorksheet worksheet, int row, int columnCount) {
        return Enumerable.Range(1, columnCount).Select(column => worksheet.Cell(row, column)).ToList();
    }

    /// <summary>
    /// 取得儲存格的填色，無填色為 <c>None</c>，否則為 RRGGBB。
    /// </summary>
    public static string FillOf(IXLCell cell) {
        return cell.Style.Fill.PatternType == XLFillPatternValues.None
            ? "None"
            : ToHex(cell.Style.Fill.BackgroundColor);
    }

    public static string FontColorOf(IXLCell cell) => ToHex(cell.Style.Font.FontColor);

    public static bool HasAllBorders(IXLCell cell) {
        IXLBorder border = cell.Style.Border;

        return border.TopBorder != XLBorderStyleValues.None
            && border.BottomBorder != XLBorderStyleValues.None
            && border.LeftBorder != XLBorderStyleValues.None
            && border.RightBorder != XLBorderStyleValues.None;
    }

    public static bool HasAnyBorder(IXLCell cell) {
        IXLBorder border = cell.Style.Border;

        return border.TopBorder != XLBorderStyleValues.None
            || border.BottomBorder != XLBorderStyleValues.None
            || border.LeftBorder != XLBorderStyleValues.None
            || border.RightBorder != XLBorderStyleValues.None;
    }

    private static string ToHex(XLColor color) {
        if (color.ColorType != XLColorType.Color) {
            return color.ColorType.ToString();
        }

        Color value = color.Color;
        return $"{value.R:X2}{value.G:X2}{value.B:X2}";
    }

    private static DatabaseColumnSchema CreateColumn(
        string name,
        string type,
        string isNullable,
        string isPrimaryKey,
        int order
    ) {
        return new DatabaseColumnSchema {
            SchemaName = "dbo",
            ObjectName = "Users",
            ObjectType = "TABLE",
            ColumnName = name,
            ColumnType = type,
            IsNullable = isNullable,
            IsPrimaryKey = isPrimaryKey,
            IsIdentity = "NO",
            ColumnOrder = order
        };
    }

    private static DatabaseIndexSchema CreateIndex(string name, string isPrimaryKey, string columns) {
        return new DatabaseIndexSchema {
            SchemaName = "dbo",
            ObjectName = "Users",
            ObjectType = "TABLE",
            IndexName = name,
            IsPrimaryKey = isPrimaryKey,
            IsClustered = "NO",
            IsUnique = "NO",
            Columns = columns
        };
    }
}
