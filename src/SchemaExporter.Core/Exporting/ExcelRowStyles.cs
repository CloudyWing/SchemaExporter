using CloudyWing.SpreadsheetExporter;

namespace CloudyWing.SchemaExporter.Core.Exporting;

/// <summary>
/// 依資料列在其資料來源中的序號與主鍵旗標，決定該列的隔行與主鍵列樣式。
/// </summary>
/// <typeparam name="T">資料列的型別。</typeparam>
internal sealed class ExcelRowStyles<T> where T : class {
    private readonly ExcelStyleSet styles;
    private readonly Func<T, bool>? isPrimaryKey;
    private readonly HashSet<T>? stripedItems;

    /// <summary>
    /// 初始化 <see cref="ExcelRowStyles{T}"/> 類別的新執行個體。
    /// </summary>
    /// <param name="styles">本次匯出的樣式集。</param>
    /// <param name="items">傳給 RecordSet 範本的同一份資料來源，順序須與範本列舉順序一致。</param>
    /// <param name="isPrimaryKey">判斷資料列是否為主鍵列；<see langword="null"/> 表示沒有主鍵列。</param>
    public ExcelRowStyles(ExcelStyleSet styles, IReadOnlyList<T> items, Func<T, bool>? isPrimaryKey = null) {
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(items);

        this.styles = styles;
        this.isPrimaryKey = isPrimaryKey;

        if (!styles.ZebraEnabled) {
            return;
        }

        // 不用 RecordContext.RowIndex 推算奇偶：它是工作表的絕對列索引，明細頁後兩張表的起始列隨前一張表的筆數變動。
        stripedItems = new HashSet<T>(ReferenceEqualityComparer.Instance);
        for (int index = 1; index < items.Count; index += 2) {
            stripedItems.Add(items[index]);
        }
    }

    /// <summary>
    /// 取得靠左對齊的資料列樣式。
    /// </summary>
    /// <param name="record">資料列。</param>
    /// <returns>該列的儲存格樣式。</returns>
    public CellStyle Left(T record) => styles.Field(HorizontalAlignment.Left, GetKind(record));

    /// <summary>
    /// 取得置中對齊的資料列樣式。
    /// </summary>
    /// <param name="record">資料列。</param>
    /// <returns>該列的儲存格樣式。</returns>
    public CellStyle Center(T record) => styles.Field(HorizontalAlignment.Center, GetKind(record));

    private ExcelStyleSet.ExcelRowKind GetKind(T record) {
        if (isPrimaryKey?.Invoke(record) == true) {
            return ExcelStyleSet.ExcelRowKind.PrimaryKey;
        }

        return stripedItems?.Contains(record) == true
            ? ExcelStyleSet.ExcelRowKind.Stripe
            : ExcelStyleSet.ExcelRowKind.Normal;
    }
}
