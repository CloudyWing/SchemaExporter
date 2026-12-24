using System.Text;

namespace CloudyWing.SchemaExporter.Core.Exporting;

/// <summary>
/// 估算含合併儲存格之資料列的列高；Excel 開檔時不會依合併儲存格的換行內容調整列高。
/// </summary>
/// <remarks>
/// 只以字元類別估寬而不量測字型，結果不受執行環境安裝的字型影響；係數偏向多留空白。
/// </remarks>
internal static class ExcelRowHeightCalculator {
    private const double CellPadding = 1D;
    private const double FullWidthCharacter = 2.4;
    private const double WideCharacter = 1.7;
    private const double NarrowCharacter = 1.2;
    private const double BoldFactor = 1.1;
    private const double LineHeightFactor = 1.45;
    private const double HeightStep = 0.75;
    private const double MaxRowHeight = 409D;

    /// <summary>
    /// 計算可容納指定儲存格內容的列高。
    /// </summary>
    /// <param name="cells">該列的所有儲存格。</param>
    /// <param name="fontSize">字級。</param>
    /// <returns>以點為單位的列高，上限為 409。</returns>
    internal static double Calculate(IReadOnlyList<ExcelRowHeightCell> cells, int fontSize) {
        ArgumentNullException.ThrowIfNull(cells);

        int lines = 1;
        foreach (ExcelRowHeightCell cell in cells) {
            lines = Math.Max(lines, CountLines(cell));
        }

        // 減去微小值，避免浮點誤差把恰好為倍數的高度進位到下一階。
        double height = Math.Ceiling(lines * LineHeightFactor * fontSize / HeightStep - 1e-9) * HeightStep;
        return Math.Min(height, MaxRowHeight);
    }

    private static int CountLines(ExcelRowHeightCell cell) {
        double available = cell.ColumnWidth - CellPadding;
        double factor = cell.IsBold ? BoldFactor : 1D;
        int lines = 0;
        foreach (string paragraph in (cell.Text ?? "").Split('\n')) {
            lines += CountWrappedLines(paragraph.TrimEnd('\r'), available, factor);
        }

        return lines;
    }

    private static int CountWrappedLines(string paragraph, double available, double factor) {
        int lines = 1;
        double used = 0;
        double wordWidth = 0;
        List<double> word = [];

        foreach (Rune rune in paragraph.EnumerateRunes()) {
            double width = MeasureRune(rune) * factor;
            bool isSpace = Rune.IsWhiteSpace(rune) && !IsFullWidth(rune);
            if (isSpace || IsFullWidth(rune)) {
                PlaceWord();
                if (isSpace) {
                    // 行尾空白不會讓 Excel 換行，只佔寬度。
                    used += width;
                } else {
                    PlaceCharacter(width);
                }

                continue;
            }

            word.Add(width);
            wordWidth += width;
        }

        PlaceWord();
        return lines;

        void PlaceWord() {
            if (word.Count == 0) {
                return;
            }

            if (used > 0 && used + wordWidth > available) {
                lines++;
                used = 0;
            }

            if (wordWidth <= available) {
                used += wordWidth;
            } else {
                foreach (double width in word) {
                    PlaceCharacter(width);
                }
            }

            word.Clear();
            wordWidth = 0;
        }

        void PlaceCharacter(double width) {
            if (used > 0 && used + width > available) {
                lines++;
                used = 0;
            }

            used += width;
        }
    }

    private static double MeasureRune(Rune rune) {
        if (IsFullWidth(rune) || IsAmbiguousWidth(rune)) {
            return FullWidthCharacter;
        }

        bool isWide = rune.IsAscii
            && (char.IsAsciiLetterUpper((char)rune.Value) || rune.Value is 'm' or 'w' or '@' or '%');
        return isWide ? WideCharacter : NarrowCharacter;
    }

    // 東亞寬度不定的符號與希臘、西里爾字母：中文字型常以全形繪製，寬度以全形估算以免截斷。
    // 只影響寬度，斷行位置仍依 IsFullWidth；帶變音符號的拉丁字母以比例字寬繪製，不列入。
    private static bool IsAmbiguousWidth(Rune rune) {
        return rune.Value is >= 0x00A1 and <= 0x00BF
            or 0x00D7 or 0x00F7
            or >= 0x02C7 and <= 0x02DF
            or >= 0x0391 and <= 0x03C9
            or >= 0x0401 and <= 0x0451
            or >= 0x2010 and <= 0x203E
            or >= 0x2074 and <= 0x2084
            or 0x20AC
            or >= 0x2100 and <= 0x23FF
            or >= 0x2460 and <= 0x27BF
            or >= 0x2900 and <= 0x2BFF
            or >= 0x1F100 and <= 0x1F1FF;
    }

    // 東亞全形區段；這些字元之間可直接斷行。
    private static bool IsFullWidth(Rune rune) {
        return rune.Value is >= 0x1100 and <= 0x115F
            or >= 0x2E80 and <= 0xA4CF
            or >= 0xAC00 and <= 0xD7A3
            or >= 0xF900 and <= 0xFAFF
            or >= 0xFE10 and <= 0xFE6F
            or >= 0xFF00 and <= 0xFF60
            or >= 0xFFE0 and <= 0xFFE6
            or >= 0x1F300 and <= 0x1FAFF
            or >= 0x20000 and <= 0x3FFFD;
    }
}
