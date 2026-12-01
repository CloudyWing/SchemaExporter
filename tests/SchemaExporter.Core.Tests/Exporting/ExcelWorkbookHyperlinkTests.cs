using ClosedXML.Excel;
using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Core.SchemaProviders;
using CloudyWing.SchemaExporter.Core.Tests.Infrastructure;
using static CloudyWing.SchemaExporter.Core.Tests.Exporting.ExcelStyleTestData;

namespace CloudyWing.SchemaExporter.Core.Tests.Exporting;

[TestFixture]
public sealed class ExcelWorkbookHyperlinkTests {
    private const string LinkColor = "0563C1";
    private const string BackToListText = "回到資料表清單";
    private const string LongNameFortyA = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

    // 清單的資料列依 Schema、類型、名稱排序，與此表的順序一致；預期的工作表名稱以字面值寫出，不以被測的命名邏輯重算。
    private static readonly (string ObjectName, string ObjectType, string SheetName)[] ExpectedObjects = [
        (LongNameFortyA, "TABLE", "dbo.AAAAAAAAAAAAAAAAAAAAAAAAAAA"),
        (LongNameFortyA + "B", "TABLE", "dbo.AAAAAAAAAAAAAAAAAAAAAAAAA~1"),
        ("O'Neil", "TABLE", "dbo.O'Neil"),
        ("Order/Items", "TABLE", "dbo.Order_Items"),
        ("Users", "TABLE", "dbo.Users"),
        ("vwUsers", "VIEW", "dbo.vwUsers")
    ];

    [OneTimeSetUp]
    public void OneTimeSetUp() {
        SpreadsheetExporterBootstrapper.Configure();
    }

    [Test]
    public async Task ExportAsync_WhenObjectsHaveTruncatedCollidingOrInvalidNames_ListNameCellsLinkToTheirDetailSheets() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, new ExcelStyleOptions());
        IXLWorksheet list = workbook.Worksheet(TableListSheetName);

        foreach ((string objectName, _, string sheetName) in ExpectedObjects) {
            IXLCell nameCell = FindNameCell(list, objectName);
            IXLWorksheet target = workbook.Worksheet(sheetName);
            using (Assert.EnterMultipleScope()) {
                Assert.That(nameCell.HasHyperlink, Is.True, objectName);
                Assert.That(nameCell.GetHyperlink().IsExternal, Is.False, objectName);
                Assert.That(nameCell.GetHyperlink().InternalAddress, Is.EqualTo(ExpectedAddress(sheetName)), objectName);
                Assert.That(target.Cell("B1").GetString(), Is.EqualTo("dbo"), objectName);
                Assert.That(target.Cell("E1").GetString(), Is.EqualTo(objectName), objectName);
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenListNameCellIsLinked_KeepsObjectNameAsCellText() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, new ExcelStyleOptions());
        IXLWorksheet list = workbook.Worksheet(TableListSheetName);

        for (int index = 0; index < ExpectedObjects.Length; index++) {
            Assert.That(list.Cell(index + 2, 2).GetString(), Is.EqualTo(ExpectedObjects[index].ObjectName));
        }
    }

    [Test]
    public async Task ExportAsync_WhenDetailSheetIsBuilt_BackLinkInG1PointsToTableListAndIsNotMerged() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, new ExcelStyleOptions());

        foreach ((string objectName, _, string sheetName) in ExpectedObjects) {
            IXLCell backLink = workbook.Worksheet(sheetName).Cell("G1");
            using (Assert.EnterMultipleScope()) {
                Assert.That(backLink.GetString(), Is.EqualTo(BackToListText), objectName);
                Assert.That(backLink.HasHyperlink, Is.True, objectName);
                Assert.That(backLink.GetHyperlink().IsExternal, Is.False, objectName);
                Assert.That(backLink.GetHyperlink().InternalAddress, Is.EqualTo(ExpectedAddress(TableListSheetName)), objectName);
                Assert.That(backLink.IsMerged(), Is.False, objectName);
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenLightBlueStyle_LinkCellsAreBlueUnderlinedAndKeepTheirAreaStyle() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(
            directory, CreatePresetStyle(ExcelStylePresetKind.LightBlue)
        );
        IXLWorksheet list = workbook.Worksheet(TableListSheetName);
        IXLWorksheet detail = workbook.Worksheet("dbo.Users");

        foreach ((string objectName, _, _) in ExpectedObjects) {
            IXLCell nameCell = FindNameCell(list, objectName);
            using (Assert.EnterMultipleScope()) {
                Assert.That(FontColorOf(nameCell), Is.EqualTo(LinkColor), objectName);
                Assert.That(nameCell.Style.Font.Underline, Is.Not.EqualTo(XLFontUnderlineValues.None), objectName);
                Assert.That(HasAllBorders(nameCell), Is.True, objectName);
                Assert.That(nameCell.Style.Alignment.Horizontal, Is.EqualTo(XLAlignmentHorizontalValues.Left), objectName);
                Assert.That(FillOf(nameCell), Is.EqualTo("None"), objectName);
            }
        }

        IXLCell backLink = detail.Cell("G1");
        using (Assert.EnterMultipleScope()) {
            Assert.That(FontColorOf(backLink), Is.EqualTo(LinkColor));
            Assert.That(backLink.Style.Font.Underline, Is.Not.EqualTo(XLFontUnderlineValues.None));
            Assert.That(HasAnyBorder(backLink), Is.False);
            Assert.That(FillOf(backLink), Is.EqualTo("None"));
            Assert.That(FillOf(backLink), Is.EqualTo(FillOf(detail.Cell("B1"))));
        }
    }

    [Test]
    public async Task ExportAsync_WhenCustomStyle_LinkCellsFollowRowFillAndFontButStayBlue() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, CreateCustomStyle());
        IXLWorksheet list = workbook.Worksheet(TableListSheetName);
        IXLWorksheet detail = workbook.Worksheet("dbo.Users");
        IXLCell stripedRowName = list.Cell(2, 2);
        IXLCell secondRowName = list.Cell(3, 2);

        using (Assert.EnterMultipleScope()) {
            Assert.That(FillOf(stripedRowName), Is.EqualTo("FCE4D6"));
            Assert.That(FillOf(stripedRowName), Is.EqualTo(FillOf(list.Cell(2, 1))));
            Assert.That(FillOf(secondRowName), Is.EqualTo("None"));
            foreach (IXLCell cell in new[] { stripedRowName, secondRowName }) {
                Assert.That(FontColorOf(cell), Is.EqualTo(LinkColor), cell.Address.ToString());
                Assert.That(cell.Style.Font.FontName, Is.EqualTo("Arial"), cell.Address.ToString());
                Assert.That(cell.Style.Font.FontSize, Is.EqualTo(12), cell.Address.ToString());
                Assert.That(cell.Style.Font.Underline, Is.Not.EqualTo(XLFontUnderlineValues.None), cell.Address.ToString());
            }

            Assert.That(FontColorOf(detail.Cell("G1")), Is.EqualTo(LinkColor));
            Assert.That(detail.Cell("G1").Style.Font.FontName, Is.EqualTo("Arial"));
            Assert.That(FontColorOf(detail.Cell("D1")), Is.EqualTo("C00000"));
            Assert.That(FillOf(detail.Cell("D1")), Is.EqualTo("FCE4D6"));
        }
    }

    [Test]
    public async Task ExportAsync_WhenBorderIsDisabled_ListNameCellsHaveNoBorderButStayBlue() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(
            directory, new ExcelStyleOptions { BorderEnabled = false }
        );
        IXLWorksheet list = workbook.Worksheet(TableListSheetName);

        foreach ((string objectName, _, _) in ExpectedObjects) {
            IXLCell nameCell = FindNameCell(list, objectName);
            using (Assert.EnterMultipleScope()) {
                Assert.That(HasAnyBorder(nameCell), Is.False, objectName);
                Assert.That(FontColorOf(nameCell), Is.EqualTo(LinkColor), objectName);
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenTwoDifferentFontsRunConcurrently_EachLinkCellUsesItsOwnFont() {
        using TempDirectoryScope directory = new();
        SchemaExportOrchestrator sut = CreateOrchestrator(CreateProviderFactory(CreateLinkSchemaExport()));

        string[] paths = await Task.WhenAll(
            ExportAsync(sut, directory.Path, new ExcelStyleOptions { FontName = "Arial" }, "ArialFile"),
            ExportAsync(sut, directory.Path, new ExcelStyleOptions { FontName = "Calibri" }, "CalibriFile")
        );

        using XLWorkbook arial = OpenWorkbook(paths[0]);
        using XLWorkbook calibri = OpenWorkbook(paths[1]);
        using (Assert.EnterMultipleScope()) {
            Assert.That(arial.Worksheet(TableListSheetName).Cell(2, 2).Style.Font.FontName, Is.EqualTo("Arial"));
            Assert.That(arial.Worksheet("dbo.Users").Cell("G1").Style.Font.FontName, Is.EqualTo("Arial"));
            Assert.That(calibri.Worksheet(TableListSheetName).Cell(2, 2).Style.Font.FontName, Is.EqualTo("Calibri"));
            Assert.That(calibri.Worksheet("dbo.Users").Cell("G1").Style.Font.FontName, Is.EqualTo("Calibri"));
            Assert.That(FontColorOf(arial.Worksheet(TableListSheetName).Cell(2, 2)), Is.EqualTo(LinkColor));
            Assert.That(FontColorOf(calibri.Worksheet("dbo.Users").Cell("G1")), Is.EqualTo(LinkColor));
        }
    }

    [Test]
    public async Task ExportAsync_WhenLinkIsAdded_DetailSheetKeepsFreezeRowsAndLabelCells() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, CreateCustomStyle());
        IXLWorksheet detail = workbook.Worksheet("dbo.Users");

        using (Assert.EnterMultipleScope()) {
            Assert.That(detail.SheetView.SplitRow, Is.EqualTo(2));
            Assert.That(FindRow(detail, "欄位名稱"), Is.EqualTo(3));
            Assert.That(detail.Cell("A1").GetString(), Is.EqualTo("Schema："));
            Assert.That(detail.Cell("D1").GetString(), Is.EqualTo("物件名稱："));
            Assert.That(detail.Cell("A2").GetString(), Is.EqualTo("類型："));
            Assert.That(detail.Cell("D2").GetString(), Is.EqualTo("資料表描述："));
            foreach (string address in new[] { "A1", "D1", "A2", "D2" }) {
                Assert.That(FillOf(detail.Cell(address)), Is.EqualTo("FCE4D6"), address);
                Assert.That(FontColorOf(detail.Cell(address)), Is.EqualTo("C00000"), address);
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenFilterExcludesAllObjects_WorkbookHasNoLinksAndNoDetailSheets() {
        using TempDirectoryScope directory = new();
        SchemaExportOrchestrator sut = CreateOrchestrator(CreateProviderFactory(CreateSchemaExport()));
        SchemaExportRequest request = new() {
            Connection = CreateConnection(),
            ExportPath = directory.Path,
            Profile = new ExportProfile { Name = "Default", ExcludeObjects = ["Users"] },
            ResultOptions = new ExportResultOptions {
                UseTimestamp = false,
                OverwriteStrategy = OverwriteStrategy.Overwrite
            },
            ExcelStyle = new ExcelStyleOptions()
        };

        ExportResult result = await sut.ExportAsync(request);

        using XLWorkbook workbook = OpenWorkbook(result.OutputFilePath);
        IXLWorksheet list = workbook.Worksheet(TableListSheetName);
        IXLWorksheet routines = workbook.Worksheet("程序與函數清單");
        string[] listSheetNames = [TableListSheetName, "資料表欄位清單", "程序與函數清單", "外鍵關聯清單", "匯出診斷"];
        using (Assert.EnterMultipleScope()) {
            Assert.That(list.LastRowUsed()?.RowNumber(), Is.EqualTo(1));
            Assert.That(workbook.Worksheets.Select(x => x.Name), Is.SubsetOf(listSheetNames));
            Assert.That(routines.Column(3).CellsUsed().Select(x => x.GetString()), Does.Contain("usp_GetUsers"));
            foreach (IXLWorksheet worksheet in workbook.Worksheets) {
                Assert.That(HyperlinkCellsOf(worksheet), Is.Empty, worksheet.Name);
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenWorkbookIsBuilt_OnlyListNamesAndDetailBackLinksAreLinked() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, new ExcelStyleOptions());

        IXLWorksheet tableList = workbook.Worksheet(TableListSheetName);
        List<IXLCell> linkedCells = HyperlinkCellsOf(tableList);
        using (Assert.EnterMultipleScope()) {
            foreach (string sheetName in new[] {
                ColumnListSheetName, RoutineListSheetName, RelationshipListSheetName, DiagnosticsSheetName
            }) {
                Assert.That(HyperlinkCellsOf(workbook.Worksheet(sheetName)), Is.Empty, sheetName);
            }

            Assert.That(linkedCells, Has.Count.EqualTo(ExpectedObjects.Length));
            Assert.That(linkedCells.Select(x => x.Address.ColumnNumber), Is.All.EqualTo(2));

            foreach ((string objectName, _, string sheetName) in ExpectedObjects) {
                List<IXLCell> detailLinks = HyperlinkCellsOf(workbook.Worksheet(sheetName));
                Assert.That(detailLinks, Has.Count.EqualTo(1), objectName);
                Assert.That(detailLinks[0].Address.ToString(), Is.EqualTo("G1"), objectName);
            }

            // 清單中非名稱欄不是連結，字色也不是連結色。
            for (int row = 2; row <= ExpectedObjects.Length + 1; row++) {
                foreach (int column in new[] { 1, 3, 4 }) {
                    IXLCell cell = tableList.Cell(row, column);
                    Assert.That(cell.HasHyperlink, Is.False, cell.Address.ToString());
                    Assert.That(FontColorOf(cell), Is.Not.EqualTo(LinkColor), cell.Address.ToString());
                }
            }
        }
    }

    private static ExcelStyleOptions CreateCustomStyle() {
        return new ExcelStyleOptions {
            FontName = "Arial",
            FontSize = 12,
            LabelBackgroundColor = "#FCE4D6",
            LabelFontColor = "#C00000",
            ZebraEnabled = true,
            ZebraBackgroundColor = "#FCE4D6"
        };
    }

    private static async Task<XLWorkbook> ExportToWorkbookAsync(TempDirectoryScope directory, ExcelStyleOptions style) {
        SchemaExportOrchestrator sut = CreateOrchestrator(CreateProviderFactory(CreateLinkSchemaExport()));

        string path = await ExportAsync(sut, directory.Path, style);

        return OpenWorkbook(path);
    }

    // 位址的引號形式為實測值：ClosedXML 讀回內部位址時，工作表名稱一律以單引號包住，名稱內的單引號重複為兩個。
    private static string ExpectedAddress(string sheetName) {
        return $"'{sheetName.Replace("'", "''", StringComparison.Ordinal)}'!A1";
    }

    private static IXLCell FindNameCell(IXLWorksheet list, string objectName) {
        int lastRow = list.LastRowUsed()?.RowNumber() ?? 0;
        for (int row = 2; row <= lastRow; row++) {
            if (list.Cell(row, 2).GetString() == objectName) {
                return list.Cell(row, 2);
            }
        }

        throw new InvalidOperationException($"資料表清單找不到名稱為「{objectName}」的列。");
    }

    private static List<IXLCell> HyperlinkCellsOf(IXLWorksheet worksheet) {
        return AllUsedCells(worksheet).Where(x => x.HasHyperlink).ToList();
    }

    private static DatabaseSchemaExport CreateLinkSchemaExport() {
        // 宣告順序刻意與清單的排序結果不同，驗證連結不依賴宣告順序。
        DatabaseObjectSchema[] objects = [
            CreateObject("Users", "TABLE"),
            CreateObject("vwUsers", "VIEW"),
            CreateObject("Order/Items", "TABLE"),
            CreateObject(LongNameFortyA + "B", "TABLE"),
            CreateObject("O'Neil", "TABLE"),
            CreateObject(LongNameFortyA, "TABLE")
        ];

        return new DatabaseSchemaExport {
            Objects = objects,
            Columns = objects.Select(x => new DatabaseColumnSchema {
                SchemaName = x.SchemaName,
                ObjectName = x.ObjectName,
                ObjectType = x.ObjectType,
                ColumnName = "Id",
                ColumnType = "int",
                IsNullable = "NO",
                IsPrimaryKey = "YES",
                IsIdentity = "NO",
                ColumnOrder = 1
            }).ToList(),
            Indexes = [
                new DatabaseIndexSchema {
                    SchemaName = "dbo",
                    ObjectName = "Users",
                    ObjectType = "TABLE",
                    IndexName = "PK_Users",
                    IsPrimaryKey = "YES",
                    IsClustered = "NO",
                    IsUnique = "NO",
                    Columns = "Id"
                }
            ],
            Routines = [
                new DatabaseRoutineSchema {
                    SchemaName = "dbo",
                    RoutineName = "usp_GetUsers",
                    RoutineType = "PROCEDURE",
                    RoutineDefinition = "SELECT 1;"
                }
            ],
            Relationships = [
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
        };
    }

    private static DatabaseObjectSchema CreateObject(string objectName, string objectType) {
        return new DatabaseObjectSchema {
            SchemaName = "dbo",
            ObjectName = objectName,
            ObjectType = objectType,
            ObjectDescription = $"{objectName} description"
        };
    }
}
