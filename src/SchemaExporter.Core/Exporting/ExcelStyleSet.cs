using System.Drawing;
using CloudyWing.SpreadsheetExporter;
using CloudyWing.SpreadsheetExporter.Config;

namespace CloudyWing.SchemaExporter.Core.Exporting;

/// <summary>
/// 把 <see cref="ExcelStyleOptions"/> 解析為一次匯出所使用的儲存格樣式，以及工作表的凍結窗格與自動篩選設定。
/// </summary>
internal sealed class ExcelStyleSet {
    /// <summary>
    /// 資料表明細頁頂端物件資訊列的列數，凍結窗格時使用。
    /// </summary>
    public const int DetailInfoRowCount = 2;

    private static readonly Color HyperlinkColor = Color.FromArgb(255, 0x05, 0x63, 0xC1);

    private readonly ExcelStyleOptions options;
    private readonly Color headerBackground;
    private readonly Color labelBackground;
    private readonly Color zebraBackground;
    private readonly Color primaryKeyBackground;
    private readonly CellFont headerFont;
    private readonly CellFont labelFont;
    private readonly CellFont zebraFont;
    private readonly CellFont primaryKeyFont;

    private ExcelStyleSet(ExcelStyleOptions options) {
        this.options = options;
        short fontSize = (short)options.FontSize;
        BaseFont = new CellFont(options.FontName, fontSize, Color.Empty, FontStyles.None);
        headerBackground = ParseColor(options.HeaderBackgroundColor);
        labelBackground = ParseColor(options.LabelBackgroundColor);
        // 未啟用隔行時不解析隔行色碼，停用狀態下保留的無效值不會使匯出失敗。
        zebraBackground = options.ZebraEnabled ? ParseColor(options.ZebraBackgroundColor) : Color.Empty;
        primaryKeyBackground = ParseColor(options.PrimaryKeyBackgroundColor);
        headerFont = CreateFont(options.FontName, fontSize, options.HeaderFontColor, options.HeaderBold);
        labelFont = CreateFont(options.FontName, fontSize, options.LabelFontColor, options.LabelBold);
        string? zebraFontColor = options.ZebraEnabled ? options.ZebraFontColor : null;
        zebraFont = CreateFont(options.FontName, fontSize, zebraFontColor, false);
        primaryKeyFont = CreateFont(options.FontName, fontSize, options.PrimaryKeyFontColor, options.PrimaryKeyBold);

        Header = CreateStyle(HorizontalAlignment.Center, options.BorderEnabled, headerBackground, headerFont);
        InfoLabel = CreateStyle(HorizontalAlignment.Right, false, labelBackground, labelFont);
        InfoValue = CreateStyle(HorizontalAlignment.Left, false, Color.Empty, BaseFont);
        InfoLink = Hyperlink(InfoValue);
    }

    /// <summary>
    /// 取得內文字型，同時作為活頁簿的預設字型。
    /// </summary>
    public CellFont BaseFont { get; }

    /// <summary>
    /// 取得所有表格欄位標題的樣式。
    /// </summary>
    public CellStyle Header { get; }

    /// <summary>
    /// 取得資料表明細頁頂端標籤格的樣式。
    /// </summary>
    public CellStyle InfoLabel { get; }

    /// <summary>
    /// 取得資料表明細頁頂端值格的樣式。
    /// </summary>
    public CellStyle InfoValue { get; }

    /// <summary>
    /// 取得資料表明細頁頂端連結格的樣式，由 <see cref="InfoValue"/> 派生。
    /// </summary>
    public CellStyle InfoLink { get; }

    /// <summary>
    /// 取得一個值，用以指出是否啟用隔行底色。
    /// </summary>
    public bool ZebraEnabled => options.ZebraEnabled;

    /// <summary>
    /// 驗證樣式設定後建立樣式集。
    /// </summary>
    /// <param name="options">要解析的樣式設定；建立時複製一份，之後對原物件的修改不影響樣式集。</param>
    /// <returns>可供一次匯出使用的樣式集。</returns>
    /// <exception cref="ExportValidationException">樣式設定無效。</exception>
    public static ExcelStyleSet Create(ExcelStyleOptions options) {
        SchemaOptionsValidator.ValidateExcelStyle(options);

        return new ExcelStyleSet(options.Clone());
    }

    /// <summary>
    /// 取得資料列的樣式。
    /// </summary>
    /// <param name="alignment">水平對齊方式。</param>
    /// <param name="kind">資料列種類；主鍵列優先於隔行，隔行優先於一般列，命中較高者整列採用該樣式。</param>
    /// <returns>該資料列的儲存格樣式。</returns>
    public CellStyle Field(HorizontalAlignment alignment, ExcelRowKind kind) {
        return kind switch {
            ExcelRowKind.PrimaryKey => CreateStyle(
                alignment, options.BorderEnabled, primaryKeyBackground, primaryKeyFont
            ),
            ExcelRowKind.Stripe => CreateStyle(alignment, options.BorderEnabled, zebraBackground, zebraFont),
            _ => CreateStyle(alignment, options.BorderEnabled, Color.Empty, BaseFont)
        };
    }

    /// <summary>
    /// 由指定樣式派生連結樣式，只覆寫字色（固定為 #0563C1）並加上底線，其餘沿用原樣式。
    /// </summary>
    /// <param name="baseStyle">連結儲存格原本所在列或區域的樣式。</param>
    /// <returns>字色為藍色且含底線的儲存格樣式。</returns>
    public CellStyle Hyperlink(CellStyle baseStyle) {
        return baseStyle with {
            Font = baseStyle.Font with {
                Color = HyperlinkColor,
                Style = baseStyle.Font.Style | FontStyles.Underline
            }
        };
    }

    /// <summary>
    /// 套用清單類工作表的列印版面、凍結標題列與自動篩選。
    /// </summary>
    /// <param name="sheet">要套用的工作表。</param>
    /// <returns>同一個工作表，供串接。</returns>
    public SheetDefinition ApplyListSheet(SheetDefinition sheet) {
        ArgumentNullException.ThrowIfNull(sheet);

        ApplyPageSettings(sheet);

        if (options.FreezeHeader) {
            sheet.SetFreezePanes(0, 1);
        }

        return sheet.SetAutoFilterEnabled(options.AutoFilter);
    }

    /// <summary>
    /// 套用資料表明細頁的列印版面與凍結頂端物件資訊列；明細頁不開啟自動篩選，因為篩選範圍會涵蓋頂端資訊與全部表格。
    /// </summary>
    /// <param name="sheet">要套用的工作表。</param>
    /// <returns>同一個工作表，供串接。</returns>
    public SheetDefinition ApplyDetailSheet(SheetDefinition sheet) {
        ArgumentNullException.ThrowIfNull(sheet);

        ApplyPageSettings(sheet);

        return options.FreezeHeader ? sheet.SetFreezePanes(0, DetailInfoRowCount) : sheet;
    }

    private static void ApplyPageSettings(SheetDefinition sheet) {
        sheet.ConfigurePageSettings(settings => {
            settings.PageOrientation = PageOrientation.Landscape;
            settings.PaperSize = PaperSize.A4;
            // 只限制寬度為一頁，高度不限，資料列多時依序換頁。
            settings.FitToPagesWide = 1;
        });
    }

    /// <summary>
    /// 轉為函式庫的預設樣式組態，供未顯式指定樣式的儲存格作為後援。
    /// </summary>
    /// <returns>以此樣式集為內容的 <see cref="CellStyleConfiguration"/>。</returns>
    public CellStyleConfiguration ToDefaultCellStyles() {
        return new CellStyleConfiguration {
            CellStyle = CreateStyle(HorizontalAlignment.Center, false, Color.Empty, BaseFont),
            GridCellStyle = InfoValue,
            HeaderStyle = Header,
            FieldStyle = Field(HorizontalAlignment.Left, ExcelRowKind.Normal)
        };
    }

    private static CellStyle CreateStyle(
        HorizontalAlignment alignment,
        bool hasBorder,
        Color backgroundColor,
        CellFont font
    ) {
        return new CellStyle(
            alignment,
            VerticalAlignment.Middle,
            hasBorder,
            true,
            backgroundColor,
            font,
            null,
            false
        );
    }

    private static CellFont CreateFont(string name, short size, string? fontColor, bool bold) {
        return new CellFont(name, size, ParseColor(fontColor), bold ? FontStyles.Bold : FontStyles.None);
    }

    private static Color ParseColor(string? value) {
        if (string.IsNullOrWhiteSpace(value)) {
            return Color.Empty;
        }

        return Color.FromArgb(
            255,
            Convert.ToInt32(value.Substring(1, 2), 16),
            Convert.ToInt32(value.Substring(3, 2), 16),
            Convert.ToInt32(value.Substring(5, 2), 16)
        );
    }

    /// <summary>
    /// 表示資料列在樣式上的種類。
    /// </summary>
    internal enum ExcelRowKind {
        /// <summary>
        /// 一般資料列。
        /// </summary>
        Normal,

        /// <summary>
        /// 隔行（第 1、3、5 筆）資料列。
        /// </summary>
        Stripe,

        /// <summary>
        /// 主鍵欄位所在的資料列。
        /// </summary>
        PrimaryKey
    }
}
