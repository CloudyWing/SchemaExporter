namespace CloudyWing.SchemaExporter.Core.Tests.Exporting;

[TestFixture]
public sealed class ExcelStyleOptionsTests {
    [Test]
    public void Constructor_WhenCreated_UsesDefaultStyleValues() {
        ExcelStyleOptions sut = new();

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.FontName, Is.EqualTo("微軟正黑體"));
            Assert.That(sut.FontSize, Is.EqualTo(10));
            Assert.That(sut.BorderEnabled, Is.True);
            Assert.That(sut.FreezeHeader, Is.True);
            Assert.That(sut.AutoFilter, Is.True);
            Assert.That(sut.HeaderBackgroundColor, Is.EqualTo("#C00000"));
            Assert.That(sut.HeaderFontColor, Is.EqualTo("#FFFFFF"));
            Assert.That(sut.HeaderBold, Is.True);
            Assert.That(sut.LabelBackgroundColor, Is.EqualTo("#FCE4D6"));
            Assert.That(sut.LabelFontColor, Is.EqualTo("#C00000"));
            Assert.That(sut.LabelBold, Is.True);
            Assert.That(sut.ZebraEnabled, Is.True);
            Assert.That(sut.ZebraBackgroundColor, Is.EqualTo("#FCE4D6"));
            Assert.That(sut.ZebraFontColor, Is.Null);
            Assert.That(sut.PrimaryKeyBackgroundColor, Is.EqualTo("#F4B183"));
            Assert.That(sut.PrimaryKeyFontColor, Is.EqualTo("#000000"));
            Assert.That(sut.PrimaryKeyBold, Is.False);
        }
    }

    [Test]
    public void Constructor_WhenCreated_MatchesRedOrangePreset() {
        ExcelStyleOptions sut = new();
        ExcelStyleOptions redOrange = new() {
            HeaderBackgroundColor = "#123456",
            HeaderFontColor = "#123456",
            HeaderBold = false,
            LabelBackgroundColor = "#123456",
            LabelFontColor = "#123456",
            LabelBold = false,
            ZebraEnabled = false,
            ZebraBackgroundColor = "#123456",
            ZebraFontColor = "#123456",
            PrimaryKeyBackgroundColor = "#123456",
            PrimaryKeyFontColor = "#123456",
            PrimaryKeyBold = true
        };
        ExcelStylePresets.Apply(redOrange, ExcelStylePresetKind.RedOrange);

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.HeaderBackgroundColor, Is.EqualTo(redOrange.HeaderBackgroundColor));
            Assert.That(sut.HeaderFontColor, Is.EqualTo(redOrange.HeaderFontColor));
            Assert.That(sut.HeaderBold, Is.EqualTo(redOrange.HeaderBold));
            Assert.That(sut.LabelBackgroundColor, Is.EqualTo(redOrange.LabelBackgroundColor));
            Assert.That(sut.LabelFontColor, Is.EqualTo(redOrange.LabelFontColor));
            Assert.That(sut.LabelBold, Is.EqualTo(redOrange.LabelBold));
            Assert.That(sut.ZebraEnabled, Is.EqualTo(redOrange.ZebraEnabled));
            Assert.That(sut.ZebraBackgroundColor, Is.EqualTo(redOrange.ZebraBackgroundColor));
            Assert.That(sut.ZebraFontColor, Is.EqualTo(redOrange.ZebraFontColor));
            Assert.That(sut.PrimaryKeyBackgroundColor, Is.EqualTo(redOrange.PrimaryKeyBackgroundColor));
            Assert.That(sut.PrimaryKeyFontColor, Is.EqualTo(redOrange.PrimaryKeyFontColor));
            Assert.That(sut.PrimaryKeyBold, Is.EqualTo(redOrange.PrimaryKeyBold));
        }
    }

    [Test]
    public void ExcelStylePresetKind_WhenEnumerated_FollowsButtonOrderWithColorNames() {
        string[] names = Enum.GetNames<ExcelStylePresetKind>();

        Assert.That(names, Is.EqualTo(new[] { "RedOrange", "LightBlue", "DarkBlue", "Monochrome" }));
    }

    [TestCaseSource(nameof(PresetCases))]
    public void Apply_WhenKindIsGiven_OverwritesOnlyColorBoldAndZebraFields(
        ExcelStylePresetKind kind,
        ExcelStyleOptions expected
    ) {
        ExcelStyleOptions sut = new() {
            FontName = "Arial",
            FontSize = 14,
            BorderEnabled = false,
            FreezeHeader = false,
            AutoFilter = false,
            HeaderBackgroundColor = "#123456",
            HeaderFontColor = "#654321",
            HeaderBold = false,
            LabelBackgroundColor = "#111111",
            LabelFontColor = "#222222",
            LabelBold = false,
            ZebraEnabled = true,
            ZebraBackgroundColor = "#333333",
            ZebraFontColor = "#444444",
            PrimaryKeyBackgroundColor = "#555555",
            PrimaryKeyFontColor = "#666666",
            PrimaryKeyBold = true
        };

        ExcelStylePresets.Apply(sut, kind);

        using (Assert.EnterMultipleScope()) {
            Assert.That(sut.HeaderBackgroundColor, Is.EqualTo(expected.HeaderBackgroundColor));
            Assert.That(sut.HeaderFontColor, Is.EqualTo(expected.HeaderFontColor));
            Assert.That(sut.HeaderBold, Is.EqualTo(expected.HeaderBold));
            Assert.That(sut.LabelBackgroundColor, Is.EqualTo(expected.LabelBackgroundColor));
            Assert.That(sut.LabelFontColor, Is.EqualTo(expected.LabelFontColor));
            Assert.That(sut.LabelBold, Is.EqualTo(expected.LabelBold));
            Assert.That(sut.ZebraEnabled, Is.EqualTo(expected.ZebraEnabled));
            Assert.That(sut.ZebraBackgroundColor, Is.EqualTo(expected.ZebraBackgroundColor));
            Assert.That(sut.ZebraFontColor, Is.EqualTo(expected.ZebraFontColor));
            Assert.That(sut.PrimaryKeyBackgroundColor, Is.EqualTo(expected.PrimaryKeyBackgroundColor));
            Assert.That(sut.PrimaryKeyFontColor, Is.EqualTo(expected.PrimaryKeyFontColor));
            Assert.That(sut.PrimaryKeyBold, Is.EqualTo(expected.PrimaryKeyBold));
            Assert.That(sut.FontName, Is.EqualTo("Arial"));
            Assert.That(sut.FontSize, Is.EqualTo(14));
            Assert.That(sut.BorderEnabled, Is.False);
            Assert.That(sut.FreezeHeader, Is.False);
            Assert.That(sut.AutoFilter, Is.False);
        }
    }

    [Test]
    public void Apply_WhenTargetIsNull_ThrowsArgumentNullException() {
        Assert.Throws<ArgumentNullException>(() => ExcelStylePresets.Apply(null!, ExcelStylePresetKind.RedOrange));
    }

    [Test]
    public void Apply_WhenKindIsUndefined_ThrowsArgumentOutOfRangeException() {
        ExcelStyleOptions sut = new();

        Assert.Throws<ArgumentOutOfRangeException>(() => ExcelStylePresets.Apply(sut, (ExcelStylePresetKind)99));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("  ")]
    [TestCase("#DDEBF7")]
    [TestCase("#ddebf7")]
    public void IsValidColor_WhenValueIsEmptyOrHexColor_ReturnsTrue(string? value) {
        Assert.That(ExcelStyleOptions.IsValidColor(value), Is.True);
    }

    [TestCase("red")]
    [TestCase("DDEBF7")]
    [TestCase("#DDEBF")]
    [TestCase("#DDEBF77")]
    [TestCase("#GGGGGG")]
    [TestCase(" #DDEBF7")]
    [TestCase("#DDEBF7 ")]
    public void IsValidColor_WhenValueIsNotHexColor_ReturnsFalse(string value) {
        Assert.That(ExcelStyleOptions.IsValidColor(value), Is.False);
    }

    [TestCase("  #ddebf7 ", "#DDEBF7")]
    [TestCase("#1f4e79", "#1F4E79")]
    [TestCase("  ", null)]
    [TestCase("", null)]
    [TestCase(null, null)]
    [TestCase("  red ", "red")]
    public void NormalizeColor_WhenValueIsGiven_TrimsAndUppercasesValidColors(string? value, string? expected) {
        Assert.That(ExcelStyleOptions.NormalizeColor(value), Is.EqualTo(expected));
    }

    [Test]
    public void Clone_WhenCopyIsModified_DoesNotAffectOriginal() {
        ExcelStyleOptions original = new();

        ExcelStyleOptions copy = original.Clone();
        copy.FontName = "Arial";
        copy.HeaderBackgroundColor = "#DDEBF7";
        copy.ZebraEnabled = false;

        using (Assert.EnterMultipleScope()) {
            Assert.That(copy, Is.Not.SameAs(original));
            Assert.That(original.FontName, Is.EqualTo("微軟正黑體"));
            Assert.That(original.HeaderBackgroundColor, Is.EqualTo("#C00000"));
            Assert.That(original.ZebraEnabled, Is.True);
        }
    }

    private static IEnumerable<TestCaseData> PresetCases() {
        yield return new TestCaseData(
            ExcelStylePresetKind.RedOrange,
            new ExcelStyleOptions {
                HeaderBackgroundColor = "#C00000",
                HeaderFontColor = "#FFFFFF",
                HeaderBold = true,
                LabelBackgroundColor = "#FCE4D6",
                LabelFontColor = "#C00000",
                LabelBold = true,
                ZebraEnabled = true,
                ZebraBackgroundColor = "#FCE4D6",
                ZebraFontColor = null,
                PrimaryKeyBackgroundColor = "#F4B183",
                PrimaryKeyFontColor = "#000000",
                PrimaryKeyBold = false
            }
        ).SetName("Apply_RedOrange");
        yield return new TestCaseData(
            ExcelStylePresetKind.LightBlue,
            new ExcelStyleOptions {
                HeaderBackgroundColor = "#DDEBF7",
                HeaderFontColor = "#000000",
                HeaderBold = true,
                LabelBackgroundColor = null,
                LabelFontColor = "#000000",
                LabelBold = true,
                ZebraEnabled = false,
                ZebraBackgroundColor = null,
                ZebraFontColor = null,
                PrimaryKeyBackgroundColor = null,
                PrimaryKeyFontColor = "#000000",
                PrimaryKeyBold = false
            }
        ).SetName("Apply_LightBlue");
        yield return new TestCaseData(
            ExcelStylePresetKind.DarkBlue,
            new ExcelStyleOptions {
                HeaderBackgroundColor = "#1F4E79",
                HeaderFontColor = "#FFFFFF",
                HeaderBold = true,
                LabelBackgroundColor = "#DDEBF7",
                LabelFontColor = "#000000",
                LabelBold = true,
                ZebraEnabled = false,
                ZebraBackgroundColor = null,
                ZebraFontColor = null,
                PrimaryKeyBackgroundColor = null,
                PrimaryKeyFontColor = "#000000",
                PrimaryKeyBold = false
            }
        ).SetName("Apply_DarkBlue");
        yield return new TestCaseData(
            ExcelStylePresetKind.Monochrome,
            new ExcelStyleOptions {
                HeaderBackgroundColor = null,
                HeaderFontColor = "#000000",
                HeaderBold = true,
                LabelBackgroundColor = null,
                LabelFontColor = "#000000",
                LabelBold = true,
                ZebraEnabled = false,
                ZebraBackgroundColor = null,
                ZebraFontColor = null,
                PrimaryKeyBackgroundColor = null,
                PrimaryKeyFontColor = "#000000",
                PrimaryKeyBold = true
            }
        ).SetName("Apply_Monochrome");
    }
}
