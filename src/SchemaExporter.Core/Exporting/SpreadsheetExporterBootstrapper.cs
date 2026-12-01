using CloudyWing.SpreadsheetExporter;
using CloudyWing.SpreadsheetExporter.Renderer.ClosedXML;

namespace CloudyWing.SchemaExporter.Core.Exporting;

/// <summary>
/// 設定桌面端與 CLI 執行路徑共用的試算表匯出器預設值。匯出檔案的樣式不在此決定，
/// 而是由每次匯出依請求的 <see cref="ExcelStyleOptions"/> 建立並顯式傳入各工作表。
/// </summary>
public static class SpreadsheetExporterBootstrapper {
    private static readonly Lock SyncRoot = new();
    private static bool isConfigured;

    /// <summary>
    /// 設定試算表 renderer，並以 <see cref="ExcelStyleOptions"/> 的預設樣式設定函式庫的全域預設樣式，作為未顯式指定樣式的儲存格的後援。
    /// </summary>
    public static void Configure() {
        lock (SyncRoot) {
            if (isConfigured) {
                return;
            }

            SpreadsheetManager.SetRenderer(static () => new ExcelRenderer());
            SpreadsheetManager.DefaultCellStyles = ExcelStyleSet.Create(new ExcelStyleOptions()).ToDefaultCellStyles();

            isConfigured = true;
        }
    }
}
