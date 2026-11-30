namespace CloudyWing.SchemaExporter.Core;

/// <summary>
/// 表示內建的 Excel 樣式組。
/// </summary>
public enum ExcelStylePresetKind {
    /// <summary>
    /// 預設樣式：淺藍標題列。
    /// </summary>
    Default,

    /// <summary>
    /// 列印用樣式：無底色，主鍵列粗體。
    /// </summary>
    Print,

    /// <summary>
    /// 深色標題樣式：深藍標題列配白字。
    /// </summary>
    DarkHeader,

    /// <summary>
    /// 紅橘樣式：紅色標題列，橘色標籤格、隔行與主鍵列。
    /// </summary>
    RedOrange
}
