namespace CloudyWing.SchemaExporter.Core;

/// <summary>
/// 設定匯出 Excel 活頁簿的字型、框線、凍結窗格、自動篩選與各區域的顏色。顏色以 <c>#RRGGBB</c> 字串表示，
/// <see langword="null"/> 或空白表示無色。
/// </summary>
public sealed class ExcelStyleOptions {
    private const int ColorLength = 7;

    /// <summary>
    /// 取得或設定全部儲存格的字型名稱，不檢查是否已安裝。
    /// </summary>
    public string FontName { get; set; } = "微軟正黑體";

    /// <summary>
    /// 取得或設定全部儲存格的字級，有效範圍為 1 至 409。
    /// </summary>
    public int FontSize { get; set; } = 10;

    /// <summary>
    /// 取得或設定一個值，用以指出表格標題列與資料列是否加上框線；資料表明細頁頂端的物件資訊格不受影響。
    /// </summary>
    public bool BorderEnabled { get; set; } = true;

    /// <summary>
    /// 取得或設定一個值，用以指出是否凍結標題列；資料表明細頁凍結頂端的物件資訊列。
    /// </summary>
    public bool FreezeHeader { get; set; } = true;

    /// <summary>
    /// 取得或設定一個值，用以指出清單類工作表是否開啟自動篩選；資料表明細頁不開啟。
    /// </summary>
    public bool AutoFilter { get; set; } = true;

    /// <summary>
    /// 取得或設定所有表格標題列的底色。
    /// </summary>
    public string? HeaderBackgroundColor { get; set; } = "#C00000";

    /// <summary>
    /// 取得或設定所有表格標題列的字色。
    /// </summary>
    public string? HeaderFontColor { get; set; } = "#FFFFFF";

    /// <summary>
    /// 取得或設定一個值，用以指出標題列是否為粗體。
    /// </summary>
    public bool HeaderBold { get; set; } = true;

    /// <summary>
    /// 取得或設定資料表明細頁頂端標籤格的底色。
    /// </summary>
    public string? LabelBackgroundColor { get; set; } = "#FCE4D6";

    /// <summary>
    /// 取得或設定資料表明細頁頂端標籤格的字色。
    /// </summary>
    public string? LabelFontColor { get; set; } = "#C00000";

    /// <summary>
    /// 取得或設定一個值，用以指出標籤格是否為粗體。
    /// </summary>
    public bool LabelBold { get; set; } = true;

    /// <summary>
    /// 取得或設定一個值，用以指出資料列是否交替上色。
    /// </summary>
    public bool ZebraEnabled { get; set; } = true;

    /// <summary>
    /// 取得或設定隔行（第 2、4、6 筆資料列）的底色。
    /// </summary>
    public string? ZebraBackgroundColor { get; set; } = "#FCE4D6";

    /// <summary>
    /// 取得或設定隔行的字色。
    /// </summary>
    public string? ZebraFontColor { get; set; }

    /// <summary>
    /// 取得或設定資料表明細頁欄位表中主鍵欄位列的底色。
    /// </summary>
    public string? PrimaryKeyBackgroundColor { get; set; } = "#F4B183";

    /// <summary>
    /// 取得或設定資料表明細頁欄位表中主鍵欄位列的字色。
    /// </summary>
    public string? PrimaryKeyFontColor { get; set; } = "#000000";

    /// <summary>
    /// 取得或設定一個值，用以指出主鍵欄位列是否為粗體。
    /// </summary>
    public bool PrimaryKeyBold { get; set; }

    /// <summary>
    /// 判斷指定的字串是否為有效的色碼設定值。
    /// </summary>
    /// <param name="value">要判斷的字串。</param>
    /// <returns>
    /// <see langword="null"/>、空字串、僅空白，或完全符合 <c>#RRGGBB</c> 格式（不含前後空白）則為 <see langword="true"/>；
    /// 否則為 <see langword="false"/>。
    /// </returns>
    public static bool IsValidColor(string? value) {
        if (string.IsNullOrWhiteSpace(value)) {
            return true;
        }

        if (value.Length != ColorLength || value[0] != '#') {
            return false;
        }

        for (int index = 1; index < value.Length; index++) {
            if (!char.IsAsciiHexDigit(value[index])) {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 正規化色碼設定值：空白視為無色，符合 <c>#RRGGBB</c> 格式者轉為大寫。
    /// </summary>
    /// <param name="value">要正規化的字串。</param>
    /// <returns>空白時為 <see langword="null"/>；去除前後空白後符合格式者為大寫色碼；不符合格式者為去除前後空白的原字串，由驗證器拒絕。</returns>
    public static string? NormalizeColor(string? value) {
        if (string.IsNullOrWhiteSpace(value)) {
            return null;
        }

        string trimmed = value.Trim();
        return IsValidColor(trimmed) ? trimmed.ToUpperInvariant() : trimmed;
    }

    /// <summary>
    /// 建立目前設定的獨立複本。
    /// </summary>
    /// <returns>內容相同的新 <see cref="ExcelStyleOptions"/>。</returns>
    public ExcelStyleOptions Clone() => (ExcelStyleOptions)MemberwiseClone();
}
