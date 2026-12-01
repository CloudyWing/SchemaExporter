namespace CloudyWing.SchemaExporter.Core.Exporting;

/// <summary>
/// 判讀資料庫提供者以字串回傳的「是／否」旗標值（例如主鍵、唯一、叢集索引）。
/// </summary>
internal static class SchemaFlags {
    /// <summary>
    /// 判斷旗標字串是否表示「是」；<c>YES</c>、<c>TRUE</c>、<c>1</c> 不分大小寫皆為真。
    /// </summary>
    /// <param name="value">資料庫提供者回傳的旗標字串。</param>
    /// <returns>旗標為真時為 <see langword="true"/>，否則為 <see langword="false"/>。</returns>
    public static bool IsTrue(string? value) {
        return string.Equals(value, "YES", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "TRUE", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "1", StringComparison.OrdinalIgnoreCase);
    }
}
