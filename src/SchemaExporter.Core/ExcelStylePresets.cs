namespace CloudyWing.SchemaExporter.Core;

/// <summary>
/// 提供內建的 Excel 樣式組，把各組的顏色、粗體與隔行開關填入 <see cref="ExcelStyleOptions"/>。
/// </summary>
public static class ExcelStylePresets {
    /// <summary>
    /// 把指定內建樣式的值填入目標設定。只覆寫標題列、標籤格、隔行與主鍵列的顏色、粗體與隔行開關，
    /// 不改動字型名稱、字級、框線、凍結標題列與自動篩選。
    /// </summary>
    /// <param name="target">要覆寫的設定。</param>
    /// <param name="kind">內建樣式種類。</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> 為 <see langword="null"/>。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> 不是已定義的內建樣式。</exception>
    public static void Apply(ExcelStyleOptions target, ExcelStylePresetKind kind) {
        ArgumentNullException.ThrowIfNull(target);

        switch (kind) {
            case ExcelStylePresetKind.RedOrange:
                Set(
                    target,
                    headerBackground: "#C00000",
                    headerFont: "#FFFFFF",
                    labelBackground: "#FCE4D6",
                    labelFont: "#C00000",
                    zebraEnabled: true,
                    zebraBackground: "#FCE4D6",
                    zebraFont: null,
                    primaryKeyBackground: "#F4B183",
                    primaryKeyFont: "#000000",
                    primaryKeyBold: false
                );
                break;
            case ExcelStylePresetKind.LightBlue:
                Set(
                    target,
                    headerBackground: "#DDEBF7",
                    headerFont: "#000000",
                    labelBackground: null,
                    labelFont: "#000000",
                    zebraEnabled: false,
                    zebraBackground: null,
                    zebraFont: null,
                    primaryKeyBackground: null,
                    primaryKeyFont: "#000000",
                    primaryKeyBold: false
                );
                break;
            case ExcelStylePresetKind.DarkBlue:
                Set(
                    target,
                    headerBackground: "#1F4E79",
                    headerFont: "#FFFFFF",
                    labelBackground: "#DDEBF7",
                    labelFont: "#000000",
                    zebraEnabled: false,
                    zebraBackground: null,
                    zebraFont: null,
                    primaryKeyBackground: null,
                    primaryKeyFont: "#000000",
                    primaryKeyBold: false
                );
                break;
            case ExcelStylePresetKind.Monochrome:
                Set(
                    target,
                    headerBackground: null,
                    headerFont: "#000000",
                    labelBackground: null,
                    labelFont: "#000000",
                    zebraEnabled: false,
                    zebraBackground: null,
                    zebraFont: null,
                    primaryKeyBackground: null,
                    primaryKeyFont: "#000000",
                    primaryKeyBold: true
                );
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "不是已定義的內建樣式。");
        }
    }

    private static void Set(
        ExcelStyleOptions target,
        string? headerBackground,
        string? headerFont,
        string? labelBackground,
        string? labelFont,
        bool zebraEnabled,
        string? zebraBackground,
        string? zebraFont,
        string? primaryKeyBackground,
        string? primaryKeyFont,
        bool primaryKeyBold
    ) {
        // 標題列與標籤格在四組內建樣式一律粗體，只有主鍵列粗體隨樣式變動。
        target.HeaderBackgroundColor = headerBackground;
        target.HeaderFontColor = headerFont;
        target.HeaderBold = true;
        target.LabelBackgroundColor = labelBackground;
        target.LabelFontColor = labelFont;
        target.LabelBold = true;
        target.ZebraEnabled = zebraEnabled;
        target.ZebraBackgroundColor = zebraBackground;
        target.ZebraFontColor = zebraFont;
        target.PrimaryKeyBackgroundColor = primaryKeyBackground;
        target.PrimaryKeyFontColor = primaryKeyFont;
        target.PrimaryKeyBold = primaryKeyBold;
    }
}
