using CloudyWing.SchemaExporter.Core.Exporting;

namespace CloudyWing.SchemaExporter.Core.Tests.Exporting;

[TestFixture]
public sealed class ExcelRowHeightCalculatorTests {
    // 欄寬 25 扣除內距後可用 24，窄字寬 1.2，一行可放 20 個。
    private const double Width = 25D;
    // 字級 10 時單行高 14.5，進位到 0.75 的倍數。
    private const double OneLine = 15D;
    private const double TwoLines = 29.25D;
    private const double ThreeLines = 43.5D;

    [TestCase(null)]
    [TestCase("")]
    [TestCase("short")]
    public void Calculate_WhenTextFitsInOneLine_ReturnsSingleLineHeight(string? text) {
        double result = Calculate(text);

        Assert.That(result, Is.EqualTo(OneLine));
    }

    [TestCase("a\nb", TwoLines)]
    [TestCase("a\r\nb\r\nc", ThreeLines)]
    public void Calculate_WhenTextHasLineBreaks_CountsEachLine(string text, double expected) {
        double result = Calculate(text);

        Assert.That(result, Is.EqualTo(expected));
    }

    [TestCase("abcdefghij abcdefghij", TwoLines)]
    [TestCase("abcdefghijabcdefghij", OneLine)]
    public void Calculate_WhenWordDoesNotFitRemainingWidth_MovesItToNextLine(string text, double expected) {
        double result = Calculate(text);

        Assert.That(result, Is.EqualTo(expected));
    }

    [Test]
    public void Calculate_WhenSingleWordExceedsWidth_BreaksWithinWord() {
        double result = Calculate(new string('a', 41));

        Assert.That(result, Is.EqualTo(ThreeLines));
    }

    [TestCase(10, OneLine)]
    [TestCase(11, TwoLines)]
    public void Calculate_WhenTextIsFullWidth_UsesFullWidthMeasure(int length, double expected) {
        double result = Calculate(new string('中', length));

        Assert.That(result, Is.EqualTo(expected));
    }

    [TestCase("→")]
    [TestCase("①")]
    [TestCase("※")]
    [TestCase("●")]
    [TestCase("±")]
    [TestCase("…")]
    [TestCase("α")]
    public void Calculate_WhenCharacterHasAmbiguousWidth_UsesFullWidthMeasure(string character) {
        using (Assert.EnterMultipleScope()) {
            Assert.That(Calculate(string.Concat(Enumerable.Repeat(character, 10))), Is.EqualTo(OneLine));
            Assert.That(Calculate(string.Concat(Enumerable.Repeat(character, 11))), Is.EqualTo(TwoLines));
        }
    }

    // 不定寬字元若被當成可斷行位置，前段會留在第一行，只需兩行。
    [Test]
    public void Calculate_WhenAmbiguousWidthCharacterIsInsideWord_DoesNotBreakTheWordThere() {
        double result = Calculate("aaaaaaaaaa bbbbbbbb→cccccccccccc");

        Assert.That(result, Is.EqualTo(ThreeLines));
    }

    [Test]
    public void Calculate_WhenLatinLetterHasDiacritic_UsesNarrowMeasure() {
        double result = Calculate(new string('é', 20));

        Assert.That(result, Is.EqualTo(OneLine));
    }

    [Test]
    public void Calculate_WhenTextIsBold_UsesWiderMeasure() {
        double result = Calculate(new string('a', 20), isBold: true);

        Assert.That(result, Is.EqualTo(TwoLines));
    }

    [Test]
    public void Calculate_WhenSeveralCellsAreGiven_UsesTallestCell() {
        ExcelRowHeightCell[] cells = [
            new("a", Width, false),
            new("a\nb\nc", Width, false),
            new("a\nb", Width, false)
        ];

        double result = ExcelRowHeightCalculator.Calculate(cells, 10);

        Assert.That(result, Is.EqualTo(ThreeLines));
    }

    [Test]
    public void Calculate_WhenHeightExceedsExcelLimit_ReturnsLimit() {
        double result = Calculate(new string('\n', 100));

        Assert.That(result, Is.EqualTo(409D));
    }

    private static double Calculate(string? text, bool isBold = false) {
        return ExcelRowHeightCalculator.Calculate([new ExcelRowHeightCell(text, Width, isBold)], 10);
    }
}
