namespace CloudyWing.SchemaExporter.Core.Exporting;

/// <summary>
/// 估算列高時所需的單一儲存格資訊。
/// </summary>
/// <param name="Text">儲存格文字。</param>
/// <param name="ColumnWidth">儲存格所跨欄寬的總和，單位為預設字型的數字寬度。</param>
/// <param name="IsBold">若儲存格以粗體顯示則為 <see langword="true" />；否則為 <see langword="false" />。</param>
internal readonly record struct ExcelRowHeightCell(string? Text, double ColumnWidth, bool IsBold);
