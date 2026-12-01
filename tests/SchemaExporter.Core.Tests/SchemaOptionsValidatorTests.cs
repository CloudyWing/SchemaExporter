using CloudyWing.SchemaExporter.Core.Exporting;

namespace CloudyWing.SchemaExporter.Core.Tests;

[TestFixture]
public sealed class SchemaOptionsValidatorTests {
    private static readonly string[] ColorPropertyNames = [
        nameof(ExcelStyleOptions.HeaderBackgroundColor),
        nameof(ExcelStyleOptions.HeaderFontColor),
        nameof(ExcelStyleOptions.LabelBackgroundColor),
        nameof(ExcelStyleOptions.LabelFontColor),
        nameof(ExcelStyleOptions.ZebraBackgroundColor),
        nameof(ExcelStyleOptions.ZebraFontColor),
        nameof(ExcelStyleOptions.PrimaryKeyBackgroundColor),
        nameof(ExcelStyleOptions.PrimaryKeyFontColor)
    ];

    [Test]
    public void Validate_WhenConnectionProfileReferenceIsMissing_ThrowsValidationException() {
        SchemaOptions options = CreateValidOptions(connections: [
            new SchemaConnection {
                Name = "Primary",
                ConnectionString = "Server=.;Database=SchemaExporter;",
                ExportProfileName = "Missing"
            }
        ]);

        ExportValidationException? exception = Assert.Throws<ExportValidationException>(
            () => SchemaOptionsValidator.Validate(options)
        );

        Assert.That(exception?.Message, Does.Contain("ExportProfileName"));
    }

    [Test]
    public void Validate_WhenDiffSourceSnapshotPathIsRelative_ThrowsValidationException() {
        SchemaOptions options = CreateValidOptions();
        options.ExportResultOptions = new ExportResultOptions {
            DiffSourceSnapshotPath = "baseline.snapshot.json"
        };

        ExportValidationException? exception = Assert.Throws<ExportValidationException>(
            () => SchemaOptionsValidator.Validate(options)
        );

        Assert.That(exception?.Message, Does.Contain("DiffSourceSnapshotPath"));
    }

    [Test]
    public void Validate_WhenRedactionPatternIsInvalid_ThrowsValidationException() {
        SchemaOptions options = CreateValidOptions();
        options.Redaction = new SchemaRedactionOptions {
            Enabled = true,
            SensitiveNamePatterns = ["["]
        };

        ExportValidationException? exception = Assert.Throws<ExportValidationException>(
            () => SchemaOptionsValidator.Validate(options)
        );

        Assert.That(exception?.Message, Does.Contain("SensitiveNamePatterns"));
    }

    [Test]
    public void Validate_WhenRedactionPatternListIsNull_ThrowsValidationException() {
        SchemaOptions options = CreateValidOptions();
        options.Redaction = new SchemaRedactionOptions {
            Enabled = true,
            SensitiveNamePatterns = null!
        };

        ExportValidationException? exception = Assert.Throws<ExportValidationException>(
            () => SchemaOptionsValidator.Validate(options)
        );

        Assert.That(exception?.Message, Does.Contain("SensitiveNamePatterns"));
    }

    [Test]
    public void Validate_WhenOptionsAreValid_DoesNotThrow() {
        SchemaOptions options = CreateValidOptions();

        Assert.DoesNotThrow(() => SchemaOptionsValidator.Validate(options));
    }

    [TestCase(1)]
    [TestCase(409)]
    public void Validate_WhenFontSizeIsAtBoundary_DoesNotThrow(int fontSize) {
        SchemaOptions options = CreateValidOptions();
        options.ExcelStyle.FontSize = fontSize;

        Assert.DoesNotThrow(() => SchemaOptionsValidator.Validate(options));
    }

    [TestCaseSource(nameof(ColorPropertyNames))]
    public void Validate_WhenColorIsHexOrNull_DoesNotThrow(string propertyName) {
        foreach (string? color in new[] { "#DDEBF7", null }) {
            SchemaOptions options = CreateValidOptions();
            SetColor(options.ExcelStyle, propertyName, color);

            Assert.DoesNotThrow(() => SchemaOptionsValidator.Validate(options), $"{propertyName}={color}");
        }
    }

    [Test]
    public void Validate_WhenColorIsInvalid_ThrowsValidationExceptionWithPropertyName(
        [ValueSource(nameof(ColorPropertyNames))] string propertyName,
        [Values("red", "DDEBF7", "#DDEBF", "#GGGGGG")] string color
    ) {
        SchemaOptions options = CreateValidOptions();
        SetColor(options.ExcelStyle, propertyName, color);

        ExportValidationException? exception = Assert.Throws<ExportValidationException>(
            () => SchemaOptionsValidator.Validate(options)
        );

        using (Assert.EnterMultipleScope()) {
            Assert.That(exception?.Message, Does.Contain($"Schema.ExcelStyle.{propertyName}"));
            Assert.That(exception?.Message, Does.Contain(color));
        }
    }

    [Test]
    public void Validate_WhenZebraIsDisabledAndZebraColorsAreInvalid_DoesNotThrow() {
        SchemaOptions options = CreateValidOptions();
        options.ExcelStyle.ZebraEnabled = false;
        options.ExcelStyle.ZebraBackgroundColor = "red";
        options.ExcelStyle.ZebraFontColor = "#GGGGGG";

        Assert.DoesNotThrow(() => SchemaOptionsValidator.Validate(options));
    }

    [Test]
    public void Validate_WhenZebraIsDisabledAndOtherColorIsInvalid_StillThrows() {
        SchemaOptions options = CreateValidOptions();
        options.ExcelStyle.ZebraEnabled = false;
        options.ExcelStyle.PrimaryKeyBackgroundColor = "red";

        ExportValidationException? exception = Assert.Throws<ExportValidationException>(
            () => SchemaOptionsValidator.Validate(options)
        );

        Assert.That(exception?.Message, Does.Contain("Schema.ExcelStyle.PrimaryKeyBackgroundColor"));
    }

    [Test]
    public void Validate_WhenFontNameIsWhitespace_ThrowsValidationException() {
        SchemaOptions options = CreateValidOptions();
        options.ExcelStyle.FontName = "  ";

        ExportValidationException? exception = Assert.Throws<ExportValidationException>(
            () => SchemaOptionsValidator.Validate(options)
        );

        Assert.That(exception?.Message, Does.Contain("Schema.ExcelStyle.FontName"));
    }

    [TestCase(0)]
    [TestCase(410)]
    [TestCase(-1)]
    public void Validate_WhenFontSizeIsOutOfRange_ThrowsValidationException(int fontSize) {
        SchemaOptions options = CreateValidOptions();
        options.ExcelStyle.FontSize = fontSize;

        ExportValidationException? exception = Assert.Throws<ExportValidationException>(
            () => SchemaOptionsValidator.Validate(options)
        );

        Assert.That(exception?.Message, Does.Contain("Schema.ExcelStyle.FontSize"));
    }

    [Test]
    public void Validate_WhenExcelStyleIsNull_ThrowsValidationException() {
        SchemaOptions options = CreateValidOptions();
        options.ExcelStyle = null!;

        ExportValidationException? exception = Assert.Throws<ExportValidationException>(
            () => SchemaOptionsValidator.Validate(options)
        );

        Assert.That(exception?.Message, Does.Contain("Schema.ExcelStyle"));
    }

    private static void SetColor(ExcelStyleOptions style, string propertyName, string? color) {
        typeof(ExcelStyleOptions).GetProperty(propertyName)!.SetValue(style, color);
    }

    private static SchemaOptions CreateValidOptions(IReadOnlyList<SchemaConnection>? connections = null) {
        return new SchemaOptions {
            ExportPath = @"C:\Exports",
            Connections = connections ?? [
                new SchemaConnection {
                    Name = "Primary",
                    ConnectionString = "Server=.;Database=SchemaExporter;",
                    ExportProfileName = "Default"
                }
            ],
            ExportProfiles = [
                new ExportProfile {
                    Name = "Default"
                }
            ],
            ExportResultOptions = new ExportResultOptions()
        };
    }
}
