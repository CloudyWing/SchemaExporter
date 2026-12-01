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
                    Assert.That(cell.Style.Font.FontSize, Is.EqualTo(10), $"{worksheet.Name}!{cell.Address}");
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

            AssertRowFill(columnList, 2, 9, "None");
            AssertRowFill(columnList, 3, 9, "FCE4D6");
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
    public async Task ExportAsync_WhenZebraEnabled_ColorsEverySecondDataRowOfEachTable() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, CreateCustomStyle());
        IXLWorksheet columnList = workbook.Worksheet(ColumnListSheetName);
        IXLWorksheet detail = workbook.Worksheet(DetailSheetName);
        int indexHeaderRow = FindRow(detail, "索引名稱");

        using (Assert.EnterMultipleScope()) {
            AssertRowFill(columnList, 2, 9, "None");
            AssertRowFill(columnList, 3, 9, "FCE4D6");
            AssertRowFill(columnList, 4, 9, "None");
            AssertRowFill(detail, indexHeaderRow + 1, DetailIndexTableWidth, "None");
            AssertRowFill(detail, indexHeaderRow + 2, DetailIndexTableWidth, "FCE4D6");
        }
    }

    [Test]
    public async Task ExportAsync_WhenPrimaryKeyRowIsAlsoStripe_PrimaryKeyColorWinsOverZebra() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, CreateCustomStyle());
        IXLWorksheet detail = workbook.Worksheet(DetailSheetName);
        int columnHeaderRow = FindRow(detail, "欄位名稱");

        // 欄位表依序為 Name、Id（PK，同時是第 2 筆隔行）、CreatedAt。
        using (Assert.EnterMultipleScope()) {
            AssertRowFill(detail, columnHeaderRow + 1, DetailColumnTableWidth, "None");
            AssertRowFill(detail, columnHeaderRow + 2, DetailColumnTableWidth, "F4B183");
            AssertRowFill(detail, columnHeaderRow + 3, DetailColumnTableWidth, "None");
            foreach (IXLCell cell in RowCells(detail, columnHeaderRow + 2, DetailColumnTableWidth)) {
                Assert.That(cell.Style.Font.Bold, Is.True, cell.Address.ToString());
                Assert.That(FontColorOf(cell), Is.EqualTo("000000"), cell.Address.ToString());
            }
        }
    }

    [Test]
    public async Task ExportAsync_WhenCustomStyle_PrimaryKeyColorOnlyAppliesToDetailColumnTable() {
        using TempDirectoryScope directory = new();
        using XLWorkbook workbook = await ExportToWorkbookAsync(directory, CreateCustomStyle());
        IXLWorksheet columnList = workbook.Worksheet(ColumnListSheetName);

        // 資料表欄位清單的 Id 列是第 2 筆資料列，只有隔行色，沒有主鍵色。
        foreach (IXLCell cell in RowCells(columnList, 3, 9)) {
            Assert.That(FillOf(cell), Is.Not.EqualTo("F4B183"), cell.Address.ToString());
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
            PrimaryKeyBackgroundColor = "#F4B183",
            PrimaryKeyFontColor = "#000000",
            PrimaryKeyBold = true
        };
    }

    private static async Task<XLWorkbook> ExportToWorkbookAsync(TempDirectoryScope directory, ExcelStyleOptions style) {
        SchemaExportOrchestrator sut = CreateOrchestrator(
            CreateProviderFactory(CreateSchemaExport())
        );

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
