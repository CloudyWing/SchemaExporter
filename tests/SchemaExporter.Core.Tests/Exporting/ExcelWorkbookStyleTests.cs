using System.Xml.Linq;
using ClosedXML.Excel;
using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Core.SchemaProviders;
using CloudyWing.SchemaExporter.Core.Tests.Infrastructure;
using NSubstitute;
using static CloudyWing.SchemaExporter.Core.Tests.Exporting.ExcelStyleTestData;

namespace CloudyWing.SchemaExporter.Core.Tests.Exporting;

[TestFixture]
public sealed class ExcelWorkbookStyleTests {
    private const int DetailColumnTableWidth = 7;
    private const int DetailIndexTableWidth = 6;
    private const int DetailRelationshipTableWidth = 6;

    [OneTimeSetUp]
    public void OneTimeSetUp() {
        SpreadsheetExporterBootstrapper.Configure();
    }

    [Test]
    public async Task ExportAsync_WhenDefaultStyle_HeaderRowsUseRedBoldWhiteFontWithBorders() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, new ExcelStyleOptions());

        List<IXLCell> headerCells = GetAllHeaderCells(workbook);

        Assert.That(headerCells, Is.Not.Empty);
        foreach (IXLCell cell in headerCells) {
            using (Assert.EnterMultipleScope()) {
                Assert.That(FillOf(cell), Is.EqualTo("C00000"), $"{cell.Worksheet.Name}!{cell.Address}");
                Assert.That(cell.Style.Font.Bold, Is.True, cell.Address.ToString());
                Assert.That(FontColorOf(cell), Is.EqualTo("FFFFFF"), cell.Address.ToString());
                Assert.That(HasAllBorders(cell), Is.True, cell.Address.ToString());
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenLightBlueStyle_HeaderRowsUseLightBlueBoldBlackFontWithBorders() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(
            directory, CreatePresetStyle(ExcelStylePresetKind.LightBlue)
        );

        List<IXLCell> headerCells = GetAllHeaderCells(workbook);

        Assert.That(headerCells, Is.Not.Empty);
        foreach (IXLCell cell in headerCells) {
            using (Assert.EnterMultipleScope()) {
                Assert.That(FillOf(cell), Is.EqualTo("DDEBF7"), $"{cell.Worksheet.Name}!{cell.Address}");
                Assert.That(cell.Style.Font.Bold, Is.True, cell.Address.ToString());
                Assert.That(FontColorOf(cell), Is.EqualTo("000000"), cell.Address.ToString());
                Assert.That(HasAllBorders(cell), Is.True, cell.Address.ToString());
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenDefaultStyle_EveryCellUsesDefaultFont() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, new ExcelStyleOptions());

        foreach (IXLWorksheet worksheet in workbook.Worksheets) {
            Assert.That(AllUsedCells(worksheet), Is.Not.Empty, worksheet.Name);
            foreach (IXLCell cell in AllUsedCells(worksheet)) {
                using (Assert.EnterMultipleScope()) {
                    Assert.That(cell.Style.Font.FontName, Is.EqualTo("微軟正黑體"), $"{worksheet.Name}!{cell.Address}");
                    Assert.That(cell.Style.Font.FontSize, Is.EqualTo(11), $"{worksheet.Name}!{cell.Address}");
                }
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenDefaultStyle_ListSheetsFreezeHeaderAndEnableAutoFilter() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, new ExcelStyleOptions());

        foreach (string sheetName in ListSheetNames) {
            IXLWorksheet worksheet = workbook.Worksheet(sheetName);
            using (Assert.EnterMultipleScope()) {
                Assert.That(worksheet.SheetView.SplitRow, Is.EqualTo(1), sheetName);
                Assert.That(worksheet.AutoFilter.IsEnabled, Is.True, sheetName);
                Assert.That(
                    worksheet.AutoFilter.Range.RangeAddress.FirstAddress.ToString(), Is.EqualTo("A1"), sheetName
                );
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenLightBlueStyle_DetailSheetFreezesInfoRowsWithoutAutoFilterAndKeepsLabelsBold() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(
            directory, CreatePresetStyle(ExcelStylePresetKind.LightBlue)
        );
        IXLWorksheet detail = workbook.Worksheet(DetailSheetName);

        using (Assert.EnterMultipleScope()) {
            Assert.That(detail.SheetView.SplitRow, Is.EqualTo(2));
            Assert.That(detail.AutoFilter.IsEnabled, Is.False);
            Assert.That(detail.Cell("A3").GetString(), Is.EqualTo("欄位名稱"));
            foreach (string address in new[] { "A1", "D1", "A2", "D2" }) {
                IXLCell label = detail.Cell(address);
                Assert.That(label.Style.Font.Bold, Is.True, address);
                Assert.That(FillOf(label), Is.EqualTo("None"), address);
                Assert.That(label.Style.Alignment.Horizontal, Is.EqualTo(XLAlignmentHorizontalValues.Right), address);
                Assert.That(HasAnyBorder(label), Is.False, address);
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenLightBlueStyle_DataRowsHaveNoFillIncludingPrimaryKeyRow() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(
            directory, CreatePresetStyle(ExcelStylePresetKind.LightBlue)
        );

        IEnumerable<IXLCell> detailCells = GetDetailColumnDataCells(workbook).SelectMany(x => x);
        foreach (IXLCell cell in GetColumnListDataCells(workbook).Concat(detailCells)) {
            Assert.That(FillOf(cell), Is.EqualTo("None"), $"{cell.Worksheet.Name}!{cell.Address}");
        }
    }

    [Test]
    public async Task ExportAsync_WhenDefaultStyle_LabelsZebraAndPrimaryKeyRowUseRedOrangeColors() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, new ExcelStyleOptions());
        IXLWorksheet columnList = workbook.Worksheet(ColumnListSheetName);
        IXLWorksheet detail = workbook.Worksheet(DetailSheetName);
        int columnHeaderRow = FindRow(detail, "欄位名稱");

        using (Assert.EnterMultipleScope()) {
            foreach (string address in new[] { "A1", "D1", "A2", "D2" }) {
                Assert.That(FillOf(detail.Cell(address)), Is.EqualTo("FCE4D6"), address);
                Assert.That(FontColorOf(detail.Cell(address)), Is.EqualTo("C00000"), address);
            }

            AssertRowFill(columnList, 2, 9, "FCE4D6");
            AssertRowFill(columnList, 3, 9, "None");
            AssertRowFill(detail, columnHeaderRow + 2, DetailColumnTableWidth, "F4B183");
        }
    }

    [Test]
    public async Task ExportAsync_WhenCustomStyle_AppliesFontColorsZebraAndPrimaryKeyRows() {
        using TempDirectoryScope directory = new();
        ExcelStyleOptions style = CreateCustomStyle();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, style);

        using (Assert.EnterMultipleScope()) {
            foreach (IXLWorksheet worksheet in workbook.Worksheets) {
                foreach (IXLCell cell in AllUsedCells(worksheet)) {
                    Assert.That(cell.Style.Font.FontName, Is.EqualTo("Arial"), $"{worksheet.Name}!{cell.Address}");
                    Assert.That(cell.Style.Font.FontSize, Is.EqualTo(12), $"{worksheet.Name}!{cell.Address}");
                }
            }

            foreach (IXLCell cell in GetAllHeaderCells(workbook)) {
                Assert.That(FillOf(cell), Is.EqualTo("1F4E79"), $"{cell.Worksheet.Name}!{cell.Address}");
                Assert.That(FontColorOf(cell), Is.EqualTo("FFFFFF"), $"{cell.Worksheet.Name}!{cell.Address}");
            }

            IXLWorksheet detail = workbook.Worksheet(DetailSheetName);
            foreach (string address in new[] { "A1", "D1", "A2", "D2" }) {
                Assert.That(FillOf(detail.Cell(address)), Is.EqualTo("FCE4D6"), address);
                Assert.That(FontColorOf(detail.Cell(address)), Is.EqualTo("C00000"), address);
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenZebraEnabled_ColorsFirstAndThirdDataRowsButNotSecondOfEachTable() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(
            directory, CreateCustomStyle(), CreateSchemaExport(secondRelationship: true)
        );
        IXLWorksheet columnList = workbook.Worksheet(ColumnListSheetName);
        IXLWorksheet relationshipList = workbook.Worksheet(RelationshipListSheetName);
        IXLWorksheet detail = workbook.Worksheet(DetailSheetName);
        int columnHeaderRow = FindRow(detail, "欄位名稱");
        int indexHeaderRow = FindRow(detail, "索引名稱");
        int relationshipHeaderRow = FindRow(detail, "外鍵名稱");

        using (Assert.EnterMultipleScope()) {
            AssertRowFill(columnList, 2, 9, "FCE4D6");
            AssertRowFill(columnList, 3, 9, "None");
            AssertRowFill(columnList, 4, 9, "FCE4D6");
            AssertRowFill(relationshipList, 2, 8, "FCE4D6");
            AssertRowFill(relationshipList, 3, 8, "None");
            AssertRowFill(detail, columnHeaderRow + 1, DetailColumnTableWidth, "FCE4D6");
            AssertRowFill(detail, columnHeaderRow + 3, DetailColumnTableWidth, "FCE4D6");
            AssertRowFill(detail, indexHeaderRow + 1, DetailIndexTableWidth, "FCE4D6");
            AssertRowFill(detail, indexHeaderRow + 2, DetailIndexTableWidth, "None");
            AssertRowFill(detail, relationshipHeaderRow + 1, DetailRelationshipTableWidth, "FCE4D6");
            AssertRowFill(detail, relationshipHeaderRow + 2, DetailRelationshipTableWidth, "None");
        }
    }

    [Test]
    public async Task ExportAsync_WhenPrimaryKeyRowIsAlsoStripe_PrimaryKeyColorWinsOverZebra() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(
            directory, CreateCustomStyle(), CreateSchemaExport(primaryKeyFirst: true)
        );
        IXLWorksheet detail = workbook.Worksheet(DetailSheetName);
        int columnHeaderRow = FindRow(detail, "欄位名稱");

        // 欄位表依序為 Id（PK，同時是第 1 筆隔行）、Name、CreatedAt（第 3 筆隔行）。
        using (Assert.EnterMultipleScope()) {
            AssertRowFill(detail, columnHeaderRow + 1, DetailColumnTableWidth, "F4B183");
            AssertRowFill(detail, columnHeaderRow + 2, DetailColumnTableWidth, "None");
            AssertRowFill(detail, columnHeaderRow + 3, DetailColumnTableWidth, "FCE4D6");
            foreach (IXLCell cell in RowCells(detail, columnHeaderRow + 1, DetailColumnTableWidth)) {
                Assert.That(cell.Style.Font.Bold, Is.True, cell.Address.ToString());
                Assert.That(FontColorOf(cell), Is.EqualTo("333333"), cell.Address.ToString());
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenPrimaryKeyRowIsNotStripe_UsesPrimaryKeyColorWithoutZebra() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, CreateCustomStyle());
        IXLWorksheet detail = workbook.Worksheet(DetailSheetName);
        int columnHeaderRow = FindRow(detail, "欄位名稱");

        // 欄位表依序為 Name（第 1 筆隔行）、Id（PK，第 2 筆非隔行）、CreatedAt（第 3 筆隔行）。
        using (Assert.EnterMultipleScope()) {
            AssertRowFill(detail, columnHeaderRow + 1, DetailColumnTableWidth, "FCE4D6");
            AssertRowFill(detail, columnHeaderRow + 2, DetailColumnTableWidth, "F4B183");
            AssertRowFill(detail, columnHeaderRow + 3, DetailColumnTableWidth, "FCE4D6");
        }
    }

    [Test]
    public async Task ExportAsync_WhenCustomStyle_StripeRowsUseZebraFontColor() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, CreateCustomStyle());
        IXLWorksheet columnList = workbook.Worksheet(ColumnListSheetName);

        using (Assert.EnterMultipleScope()) {
            foreach (IXLCell cell in RowCells(columnList, 2, 9)) {
                Assert.That(FontColorOf(cell), Is.EqualTo("444444"), cell.Address.ToString());
            }

            foreach (IXLCell cell in RowCells(columnList, 3, 9)) {
                Assert.That(FontColorOf(cell), Is.Not.EqualTo("444444"), cell.Address.ToString());
            }
        }
    }

    // 三個開關各自取不同值，任一區域誤讀其他區域的開關時斷言會失敗。
    [TestCase(false, false, false)]
    [TestCase(false, true, true)]
    [TestCase(true, false, true)]
    [TestCase(true, true, false)]
    public async Task ExportAsync_WhenBoldSwitchesDiffer_EachAreaFollowsItsOwnSwitch(
        bool headerBold,
        bool labelBold,
        bool primaryKeyBold
    ) {
        using TempDirectoryScope directory = new();
        ExcelStyleOptions style = CreateCustomStyle();
        style.HeaderBold = headerBold;
        style.LabelBold = labelBold;
        style.PrimaryKeyBold = primaryKeyBold;
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, style);
        IXLWorksheet detail = workbook.Worksheet(DetailSheetName);
        int columnHeaderRow = FindRow(detail, "欄位名稱");

        using (Assert.EnterMultipleScope()) {
            foreach (IXLCell cell in GetAllHeaderCells(workbook)) {
                Assert.That(cell.Style.Font.Bold, Is.EqualTo(headerBold), $"{cell.Worksheet.Name}!{cell.Address}");
            }

            foreach (string address in new[] { "A1", "D1", "A2", "D2" }) {
                Assert.That(detail.Cell(address).Style.Font.Bold, Is.EqualTo(labelBold), address);
            }

            foreach (IXLCell cell in RowCells(detail, columnHeaderRow + 2, DetailColumnTableWidth)) {
                Assert.That(cell.Style.Font.Bold, Is.EqualTo(primaryKeyBold), cell.Address.ToString());
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenCustomStyle_PrimaryKeyColorOnlyAppliesToDetailColumnTable() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(
            directory, CreateCustomStyle(), CreateSchemaExport(primaryKeyFirst: true)
        );
        IXLWorksheet columnList = workbook.Worksheet(ColumnListSheetName);

        // 資料表欄位清單的 Id 列是第 1 筆資料列，只有隔行色，沒有主鍵色。
        foreach (IXLCell cell in RowCells(columnList, 2, 9)) {
            Assert.That(FillOf(cell), Is.EqualTo("FCE4D6"), cell.Address.ToString());
        }
    }

    [Test]
    public async Task ExportAsync_WhenSettingsReplaceDefaultStyle_RespectsFreezeFilterAndBorderSwitches() {
        using TempDirectoryScope directory = new();
        ExcelStyleOptions style = new() { FreezeHeader = false, AutoFilter = false, BorderEnabled = false };
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, style);

        using (Assert.EnterMultipleScope()) {
            foreach (IXLWorksheet worksheet in workbook.Worksheets) {
                Assert.That(worksheet.SheetView.SplitRow, Is.EqualTo(0), worksheet.Name);
                Assert.That(worksheet.AutoFilter.IsEnabled, Is.False, worksheet.Name);
            }

            foreach (IXLCell cell in GetAllHeaderCells(workbook)) {
                Assert.That(HasAnyBorder(cell), Is.False, $"{cell.Worksheet.Name}!{cell.Address}");
            }

            foreach (IXLCell cell in GetColumnListDataCells(workbook)) {
                Assert.That(HasAnyBorder(cell), Is.False, $"{cell.Worksheet.Name}!{cell.Address}");
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenAutoFilterIsOffButFreezeIsOn_OnlyDisablesFilter() {
        using TempDirectoryScope directory = new();
        ExcelStyleOptions style = new() { AutoFilter = false };
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, style);

        foreach (string sheetName in ListSheetNames) {
            IXLWorksheet worksheet = workbook.Worksheet(sheetName);
            using (Assert.EnterMultipleScope()) {
                Assert.That(worksheet.AutoFilter.IsEnabled, Is.False, sheetName);
                Assert.That(worksheet.SheetView.SplitRow, Is.EqualTo(1), sheetName);
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenZebraIsDisabledButColorIsSet_DataRowsHaveNoFill() {
        using TempDirectoryScope directory = new();
        ExcelStyleOptions style = new() { ZebraEnabled = false, ZebraBackgroundColor = "#FCE4D6" };
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, style);

        foreach (IXLCell cell in GetColumnListDataCells(workbook)) {
            Assert.That(FillOf(cell), Is.EqualTo("None"), $"{cell.Worksheet.Name}!{cell.Address}");
        }
    }

    [Test]
    public async Task ExportAsync_WhenZebraIsDisabledAndZebraColorsAreInvalid_ExportsWithoutFill() {
        using TempDirectoryScope directory = new();
        ExcelStyleOptions style = new() {
            ZebraEnabled = false,
            ZebraBackgroundColor = "red",
            ZebraFontColor = "blue"
        };
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, style);

        foreach (IXLCell cell in GetColumnListDataCells(workbook)) {
            Assert.That(FillOf(cell), Is.EqualTo("None"), $"{cell.Worksheet.Name}!{cell.Address}");
        }
    }

    [TestCase(nameof(ExcelStyleOptions.ZebraBackgroundColor))]
    [TestCase(nameof(ExcelStyleOptions.ZebraFontColor))]
    public void ExportAsync_WhenZebraIsEnabledAndZebraColorIsInvalid_ThrowsBeforeWritingFile(string propertyName) {
        using TempDirectoryScope directory = new();
        SchemaExportOrchestrator sut = CreateOrchestrator(CreateProviderFactory(CreateSchemaExport()));
        ExcelStyleOptions style = new() { ZebraEnabled = true };
        typeof(ExcelStyleOptions).GetProperty(propertyName)!.SetValue(style, "red");

        ExportValidationException? exception = Assert.ThrowsAsync<ExportValidationException>(
            async () => await ExportAsync(sut, directory.Path, style)
        );

        using (Assert.EnterMultipleScope()) {
            Assert.That(exception?.Message, Does.Contain($"Schema.ExcelStyle.{propertyName}"));
            Assert.That(Directory.GetFiles(directory.Path, "*.xlsx", SearchOption.AllDirectories), Is.Empty);
        }
    }

    [Test]
    public async Task ExportAsync_WhenSameOrchestratorExportsTwiceWithDifferentStyles_EachFileReflectsItsOwnStyle() {
        using TempDirectoryScope directory = new();
        SchemaExportOrchestrator sut = CreateOrchestrator(
            CreateProviderFactory(CreateSchemaExport())
        );

        string first = await ExportAsync(
            sut, directory.Path, new ExcelStyleOptions { HeaderBackgroundColor = "#1F4E79" }, "First"
        );
        string second = await ExportAsync(
            sut, directory.Path, new ExcelStyleOptions { HeaderBackgroundColor = "#C00000" }, "Second"
        );

        using XLWorkbook firstWorkbook = OpenWorkbook(first);
        using XLWorkbook secondWorkbook = OpenWorkbook(second);
        using (Assert.EnterMultipleScope()) {
            Assert.That(FillOf(firstWorkbook.Worksheet(TableListSheetName).Cell("A1")), Is.EqualTo("1F4E79"));
            Assert.That(FillOf(secondWorkbook.Worksheet(TableListSheetName).Cell("A1")), Is.EqualTo("C00000"));
        }
    }

    [Test]
    public async Task ExportAsync_WhenTwoDifferentStylesRunConcurrently_EachFileReflectsItsOwnStyle() {
        using TempDirectoryScope directory = new();
        SchemaExportOrchestrator sut = CreateOrchestrator(
            CreateProviderFactory(CreateSchemaExport())
        );

        string[] paths = await Task.WhenAll(
            ExportAsync(
                sut,
                directory.Path,
                new ExcelStyleOptions { HeaderBackgroundColor = "#1F4E79", FontName = "Arial" },
                "Blue"
            ),
            ExportAsync(
                sut,
                directory.Path,
                new ExcelStyleOptions { HeaderBackgroundColor = "#C00000", FontName = "Calibri" },
                "Red"
            )
        );

        using XLWorkbook blue = OpenWorkbook(paths[0]);
        using XLWorkbook red = OpenWorkbook(paths[1]);
        using (Assert.EnterMultipleScope()) {
            Assert.That(FillOf(blue.Worksheet(ColumnListSheetName).Cell("A1")), Is.EqualTo("1F4E79"));
            Assert.That(blue.Worksheet(ColumnListSheetName).Cell("A1").Style.Font.FontName, Is.EqualTo("Arial"));
            Assert.That(FillOf(red.Worksheet(ColumnListSheetName).Cell("A1")), Is.EqualTo("C00000"));
            Assert.That(red.Worksheet(ColumnListSheetName).Cell("A1").Style.Font.FontName, Is.EqualTo("Calibri"));
        }
    }

    [Test]
    public async Task ExportAsync_WhenLegacyOverloadIsUsed_UsesRedOrangeDefaultStyle() {
        using TempDirectoryScope directory = new();
        SchemaExportOrchestrator sut = CreateOrchestrator(
            CreateProviderFactory(CreateSchemaExport())
        );

        ExportResult result = await sut.ExportAsync(
            CreateConnection(),
            directory.Path,
            new ExportProfile { Name = "Default" },
            new ExportResultOptions { UseTimestamp = false }
        );

        using XLWorkbook workbook = OpenWorkbook(result.OutputFilePath);
        Assert.That(
            FillOf(workbook.Worksheet(TableListSheetName).Cell("A1")),
            Is.EqualTo("C00000")
        );
    }

    [Test]
    public async Task ExportAsync_WhenRoutinesAndRelationshipsAreEmpty_StillFreezesAndFiltersTheirSheets() {
        using TempDirectoryScope directory = new();
        SchemaExportOrchestrator sut = CreateOrchestrator(
            CreateProviderFactory(CreateSchemaExport(includeRoutinesAndRelationships: false))
        );

        string path = await ExportAsync(sut, directory.Path, new ExcelStyleOptions());

        using XLWorkbook workbook = OpenWorkbook(path);
        foreach (string sheetName in new[] { RoutineListSheetName, RelationshipListSheetName }) {
            IXLWorksheet worksheet = workbook.Worksheet(sheetName);
            using (Assert.EnterMultipleScope()) {
                Assert.That(worksheet.SheetView.SplitRow, Is.EqualTo(1), sheetName);
                Assert.That(worksheet.AutoFilter.IsEnabled, Is.True, sheetName);
            }
        }
    }

    [Test]
    public void ExportAsync_WhenStyleIsInvalid_ThrowsBeforeConnectingAndWritesNoFile() {
        using TempDirectoryScope directory = new();
        IDatabaseSchemaProviderFactory providerFactory = CreateProviderFactory(CreateSchemaExport());
        SchemaExportOrchestrator sut = CreateOrchestrator(providerFactory);

        ExportValidationException? exception = Assert.ThrowsAsync<ExportValidationException>(
            async () => await ExportAsync(sut, directory.Path, new ExcelStyleOptions { FontSize = 0 })
        );

        using (Assert.EnterMultipleScope()) {
            Assert.That(exception?.Message, Does.Contain("Schema.ExcelStyle.FontSize"));
            providerFactory.DidNotReceiveWithAnyArgs().LoadObjectsAsync(default, default!, default);
            Assert.That(Directory.GetFiles(directory.Path, "*.xlsx", SearchOption.AllDirectories), Is.Empty);
        }
    }

    [TestCase("微軟正黑體", 11)]
    [TestCase("Arial", 14)]
    [TestCase("Calibri", 11)]
    public async Task ExportAsync_WhenFontIsConfigured_WritesItAsNormalFont(string fontName, int fontSize) {
        using TempDirectoryScope directory = new();
        SchemaExportOrchestrator sut = CreateOrchestrator(CreateProviderFactory(CreateSchemaExport()));

        string path = await ExportAsync(sut, directory.Path, new ExcelStyleOptions { FontName = fontName, FontSize = fontSize });

        (string name, double size) = ExcelPackageReader.ReadNormalFont(path);
        using (Assert.EnterMultipleScope()) {
            Assert.That(name, Is.EqualTo(fontName));
            Assert.That(size, Is.EqualTo(fontSize));
        }
    }

    [Test]
    public async Task ExportAsync_WhenWorkbookIsWritten_OnlyDetailInfoRowsHaveExplicitHeight() {
        using TempDirectoryScope directory = new();
        SchemaExportOrchestrator sut = CreateOrchestrator(CreateProviderFactory(CreateSchemaExport()));

        string path = await ExportAsync(sut, directory.Path, new ExcelStyleOptions());

        IReadOnlyDictionary<string, XElement> sheets = ExcelPackageReader.ReadSheets(path);
        using (Assert.EnterMultipleScope()) {
            foreach ((string sheetName, XElement sheet) in sheets) {
                Assert.That(ExcelPackageReader.SheetFormat(sheet)?.Attribute("customHeight"), Is.Null, sheetName);
                foreach (XElement row in ExcelPackageReader.Rows(sheet)) {
                    int rowNumber = (int)row.Attribute("r")!;
                    bool isInfoRow = sheetName == DetailSheetName && rowNumber <= 2;
                    Assert.That(row.Attribute("ht") is not null, Is.EqualTo(isInfoRow), $"{sheetName} 第 {rowNumber} 列 ht");
                    Assert.That(
                        row.Attribute("customHeight") is not null,
                        Is.EqualTo(isInfoRow),
                        $"{sheetName} 第 {rowNumber} 列 customHeight"
                    );
                }
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenDetailDescriptionIsLong_IncreasesInfoRowHeight() {
        using TempDirectoryScope directory = new();
        DatabaseSchemaExport schemaExport = CreateSchemaExport();
        DatabaseSchemaExport longExport = new() {
            Objects = [
                new DatabaseObjectSchema {
                    SchemaName = "dbo",
                    ObjectName = "Users",
                    ObjectType = "TABLE",
                    ObjectDescription = new string('長', 200)
                }
            ],
            Columns = schemaExport.Columns,
            Indexes = schemaExport.Indexes,
            Routines = schemaExport.Routines,
            Relationships = schemaExport.Relationships
        };
        SchemaExportOrchestrator shortSut = CreateOrchestrator(CreateProviderFactory(schemaExport));
        SchemaExportOrchestrator longSut = CreateOrchestrator(CreateProviderFactory(longExport));

        string shortPath = await ExportAsync(shortSut, directory.Path, new ExcelStyleOptions(), "Short");
        string longPath = await ExportAsync(longSut, directory.Path, new ExcelStyleOptions(), "Long");

        using XLWorkbook shortWorkbook = OpenWorkbook(shortPath);
        using XLWorkbook longWorkbook = OpenWorkbook(longPath);
        Assert.That(
            longWorkbook.Worksheet(DetailSheetName).Row(2).Height,
            Is.GreaterThan(shortWorkbook.Worksheet(DetailSheetName).Row(2).Height)
        );
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ExportAsync_WhenWorkbookIsWritten_EverySheetPrintsLandscapeA4OnePageWideAsync(bool freezeHeader) {
        using TempDirectoryScope directory = new();
        SchemaExportOrchestrator sut = CreateOrchestrator(CreateProviderFactory(CreateSchemaExport()));

        string path = await ExportAsync(sut, directory.Path, new ExcelStyleOptions { FreezeHeader = freezeHeader });

        IReadOnlyDictionary<string, XElement> sheets = ExcelPackageReader.ReadSheets(path);
        Assert.That(sheets.Keys, Is.SupersetOf(ListSheetNames.Append(DetailSheetName)));
        using (Assert.EnterMultipleScope()) {
            foreach ((string sheetName, XElement sheet) in sheets) {
                XElement? pageSetup = ExcelPackageReader.PageSetup(sheet);
                XElement? properties = ExcelPackageReader.PageSetupProperties(sheet);
                Assert.That((string?)pageSetup?.Attribute("orientation"), Is.EqualTo("landscape"), sheetName);
                Assert.That((string?)pageSetup?.Attribute("paperSize"), Is.EqualTo("9"), sheetName);
                Assert.That((string?)pageSetup?.Attribute("fitToHeight"), Is.EqualTo("0"), sheetName);
                // fitToWidth 的結構描述預設值為 1，省略與寫出 1 同義。
                Assert.That((string?)pageSetup?.Attribute("fitToWidth") ?? "1", Is.EqualTo("1"), sheetName);
                Assert.That((string?)properties?.Attribute("fitToPage"), Is.EqualTo("1"), sheetName);
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenDetailSheetIsWritten_UsesColumnWidthsThatFitLandscapeA4Async() {
        using TempDirectoryScope directory = new();

        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, new ExcelStyleOptions());

        IXLWorksheet detail = workbook.Worksheet(DetailSheetName);
        double[] widths = Enumerable.Range(1, DetailColumnTableWidth)
            .Select(column => detail.Column(column).Width)
            .ToArray();
        using (Assert.EnterMultipleScope()) {
            Assert.That(widths.Sum(), Is.EqualTo(150D).Within(1D));
            // 最後一欄是欄位表的「描述」。
            Assert.That(widths[^1], Is.EqualTo(30D).Within(1D));
        }
    }

    [Test]
    public async Task ExportAsync_WhenDetailSheetIsWritten_EachHeaderTitleFitsItsColumnOnOneLineAsync() {
        using TempDirectoryScope directory = new();

        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, new ExcelStyleOptions());

        IXLWorksheet detail = workbook.Worksheet(DetailSheetName);
        using (Assert.EnterMultipleScope()) {
            foreach ((string firstTitle, int columnCount) in new[] {
                ("欄位名稱", DetailColumnTableWidth),
                ("索引名稱", DetailIndexTableWidth),
                ("外鍵名稱", DetailRelationshipTableWidth)
            }) {
                foreach (IXLCell cell in RowCells(detail, FindRow(detail, firstTitle), columnCount)) {
                    AssertFitsOnOneLine(cell);
                }
            }

            // 返回清單的連結位在頂端資訊列，不屬任何表格標題列。
            AssertFitsOnOneLine(detail.CellsUsed().Single(cell => cell.GetString() == "回到資料表清單"));
        }
    }

    private static void AssertFitsOnOneLine(IXLCell cell) {
        string title = cell.GetString();
        // 全形字約占 2.2 個字寬單位，其餘約 1.2；另留 1 單位的儲存格邊距。
        double required = title.Sum(character => character > 0xFF ? 2.2 : 1.2) + 1;
        double available = cell.IsMerged()
            ? cell.MergedRange().Columns().Sum(column => column.WorksheetColumn().Width)
            : cell.WorksheetColumn().Width;

        Assert.That(required, Is.LessThanOrEqualTo(available), title);
    }

    private static ExcelStyleOptions CreateCustomStyle() {
        return new ExcelStyleOptions {
            FontName = "Arial",
            FontSize = 12,
            HeaderBackgroundColor = "#1F4E79",
            HeaderFontColor = "#FFFFFF",
            HeaderBold = true,
            LabelBackgroundColor = "#FCE4D6",
            LabelFontColor = "#C00000",
            ZebraEnabled = true,
            ZebraBackgroundColor = "#FCE4D6",
            ZebraFontColor = "#444444",
            PrimaryKeyBackgroundColor = "#F4B183",
            PrimaryKeyFontColor = "#333333",
            PrimaryKeyBold = true
        };
    }

    private static Task<XLWorkbook> ExportToWorkbookAsync(TempDirectoryScope directory, ExcelStyleOptions style) {
        return ExportToWorkbookAsync(directory, style, CreateSchemaExport());
    }

    private static async Task<XLWorkbook> ExportToWorkbookAsync(
        TempDirectoryScope directory,
        ExcelStyleOptions style,
        DatabaseSchemaExport schemaExport
    ) {
        SchemaExportOrchestrator sut = CreateOrchestrator(CreateProviderFactory(schemaExport));

        string path = await ExportAsync(sut, directory.Path, style);

        return OpenWorkbook(path);
    }

    private static void AssertRowFill(IXLWorksheet worksheet, int row, int columnCount, string expectedFill) {
        foreach (IXLCell cell in RowCells(worksheet, row, columnCount)) {
            Assert.That(FillOf(cell), Is.EqualTo(expectedFill), $"{worksheet.Name}!{cell.Address}");
        }
    }

    private static List<IXLCell> GetAllHeaderCells(XLWorkbook workbook) {
        // 清單類工作表的標題列為第 1 列；明細頁為欄位表、索引表與外鍵表各自的標題列。
        List<IXLCell> cells = [];
        cells.AddRange(RowCells(workbook.Worksheet(TableListSheetName), 1, 4));
        cells.AddRange(RowCells(workbook.Worksheet(ColumnListSheetName), 1, 9));
        cells.AddRange(RowCells(workbook.Worksheet(RoutineListSheetName), 1, 9));
        cells.AddRange(RowCells(workbook.Worksheet(RelationshipListSheetName), 1, 8));
        cells.AddRange(RowCells(workbook.Worksheet(DiagnosticsSheetName), 1, 5));

        IXLWorksheet detail = workbook.Worksheet(DetailSheetName);
        cells.AddRange(RowCells(detail, FindRow(detail, "欄位名稱"), DetailColumnTableWidth));
        cells.AddRange(RowCells(detail, FindRow(detail, "索引名稱"), DetailIndexTableWidth));
        cells.AddRange(RowCells(detail, FindRow(detail, "外鍵名稱"), DetailRelationshipTableWidth));

        return cells;
    }

    private static List<IXLCell> GetColumnListDataCells(XLWorkbook workbook) {
        IXLWorksheet columnList = workbook.Worksheet(ColumnListSheetName);
        List<IXLCell> cells = [];
        for (int row = 2; row <= 4; row++) {
            cells.AddRange(RowCells(columnList, row, 9));
        }

        return cells;
    }

    private static List<List<IXLCell>> GetDetailColumnDataCells(XLWorkbook workbook) {
        IXLWorksheet detail = workbook.Worksheet(DetailSheetName);
        int headerRow = FindRow(detail, "欄位名稱");

        return Enumerable.Range(headerRow + 1, 3)
            .Select(row => RowCells(detail, row, DetailColumnTableWidth).ToList())
            .ToList();
    }
}
