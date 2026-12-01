namespace CloudyWing.SchemaExporter.Core;

/// <summary>
/// 表示內建的 Excel 樣式組。宣告順序即設定頁按鈕的顯示順序。
/// </summary>
public enum ExcelStylePresetKind {
    /// <summary>
    /// 紅橘樣式：紅色標題列，橘色標籤格、隔行與主鍵列。為 <see cref="ExcelStyleOptions"/> 的預設配色。
    /// </summary>
    RedOrange,

    /// <summary>
    /// 淺藍樣式：淺藍標題列。
    /// </summary>
    LightBlue,

    /// <summary>
    /// 深藍樣式：深藍標題列配白字。
    /// </summary>
    DarkBlue,

    /// <summary>
    /// 黑白樣式：無底色，主鍵列粗體，適合列印。
    /// </summary>
    Monochrome
}
