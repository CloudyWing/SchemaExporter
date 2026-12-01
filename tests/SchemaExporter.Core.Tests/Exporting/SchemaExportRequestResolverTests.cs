using CloudyWing.SchemaExporter.Core.Exporting;
using NSubstitute;

namespace CloudyWing.SchemaExporter.Core.Tests.Exporting;

[TestFixture]
public sealed class SchemaExportRequestResolverTests {
    [Test]
    public void Resolve_WhenOverridesAreProvided_ReturnsMergedRequest() {
        SchemaOptions options = CreateOptions();
        options.Redaction = new SchemaRedactionOptions {
            Enabled = true,
            ReplacementText = "[MASKED]",
            SensitiveNamePatterns = ["token"],
            SensitiveTextPatterns = ["AKIA[0-9A-Z]+"]
        };
        SchemaExportRequestResolver sut = new();
        ExportOptionOverrides overrides = new() {
            OutputPath = @"C:\Runtime",
            GenerateManifest = true,
            GenerateJsonSidecar = true,
            GenerateMarkdownSidecar = false,
            GenerateSchemaSummary = true,
            GenerateSchemaSnapshot = true,
            OpenOutputFolder = true,
            UseTimestamp = false,
            DiffSourceSnapshotPath = null,
            OverrideDiffSourceSnapshotPath = true
        };

        SchemaExportRequest result = sut.Resolve(options, "Analytics", "Compact", overrides);

        using (Assert.EnterMultipleScope()) {
            Assert.That(result.Connection.Name, Is.EqualTo("Analytics"));
            Assert.That(result.Profile.Name, Is.EqualTo("Compact"));
            Assert.That(result.ExportPath, Is.EqualTo(@"C:\Runtime"));
            Assert.That(result.ResultOptions.GenerateManifest, Is.True);
            Assert.That(result.ResultOptions.GenerateJsonSidecar, Is.True);
            Assert.That(result.ResultOptions.GenerateMarkdownSidecar, Is.False);
            Assert.That(result.ResultOptions.GenerateSchemaSummary, Is.True);
            Assert.That(result.ResultOptions.GenerateSchemaSnapshot, Is.True);
            Assert.That(result.ResultOptions.OpenOutputFolder, Is.True);
            Assert.That(result.ResultOptions.UseTimestamp, Is.False);
            Assert.That(result.ResultOptions.TimestampFormat, Is.EqualTo("yyyyMMdd"));
            Assert.That(result.ResultOptions.OverwriteStrategy, Is.EqualTo(OverwriteStrategy.AppendSuffix));
            Assert.That(result.ResultOptions.DiffSourceSnapshotPath, Is.Null);
            Assert.That(result.Redaction.Enabled, Is.True);
            Assert.That(result.Redaction.ReplacementText, Is.EqualTo("[MASKED]"));
            Assert.That(result.Redaction.SensitiveNamePatterns, Is.EqualTo(new[] { "token" }));
            Assert.That(result.Redaction.SensitiveTextPatterns, Is.EqualTo(new[] { "AKIA[0-9A-Z]+" }));
        }
    }

    [Test]
    public void Resolve_WhenTimestampFormatAndOverwriteStrategyAreOverridden_UsesOverrideValues() {
        SchemaExportRequestResolver sut = new();
        ExportOptionOverrides overrides = new() {
            TimestampFormat = "  yyyy-MM-dd  ",
            OverwriteStrategy = OverwriteStrategy.Fail
        };

        SchemaExportRequest result = sut.Resolve(CreateOptions(), "Analytics", "Compact", overrides);

        using (Assert.EnterMultipleScope()) {
            Assert.That(result.ResultOptions.TimestampFormat, Is.EqualTo("yyyy-MM-dd"));
            Assert.That(result.ResultOptions.OverwriteStrategy, Is.EqualTo(OverwriteStrategy.Fail));
        }
    }

    [Test]
    public void Resolve_WhenTimestampFormatOverrideIsBlank_KeepsConfiguredValue() {
        SchemaExportRequestResolver sut = new();

        SchemaExportRequest result = sut.Resolve(CreateOptions(), "Analytics", "Compact", new ExportOptionOverrides { TimestampFormat = "  " });

        using (Assert.EnterMultipleScope()) {
            Assert.That(result.ResultOptions.TimestampFormat, Is.EqualTo("yyyyMMdd"));
            Assert.That(result.ResultOptions.OverwriteStrategy, Is.EqualTo(OverwriteStrategy.AppendSuffix));
        }
    }

    [Test]
    public void Resolve_WhenConnectionStringResolverIsProvided_UsesResolvedValueWithoutChangingOptions() {
        SchemaOptions options = CreateOptions();
        string storedValue = options.Connections.Single(x => x.Name == "Analytics").ConnectionString;
        IConnectionStringResolver connectionStringResolver = Substitute.For<IConnectionStringResolver>();
        connectionStringResolver.Resolve(Arg.Any<SchemaConnection>()).Returns("Server=resolved;");
        SchemaExportRequestResolver sut = new(connectionStringResolver);

        SchemaExportRequest result = sut.Resolve(options, "Analytics", null);

        using (Assert.EnterMultipleScope()) {
            Assert.That(result.Connection.ConnectionString, Is.EqualTo("Server=resolved;"));
            Assert.That(result.Connection.Name, Is.EqualTo("Analytics"));
            Assert.That(options.Connections.Single(x => x.Name == "Analytics").ConnectionString, Is.EqualTo(storedValue));
        }
    }

    [TestCase("analytics", "Analytics")]
    [TestCase("Missing", null)]
    [TestCase("  ", null)]
    public void FindConnection_WhenNameIsGiven_MatchesIgnoringCase(string name, string? expectedName) {
        SchemaConnection? result = SchemaExportRequestResolver.FindConnection(CreateOptions(), name);

        Assert.That(result?.Name, Is.EqualTo(expectedName));
    }

    [Test]
    public void GetAvailableProfiles_WhenNoProfileIsConfigured_ReturnsDefaultProfile() {
        SchemaOptions options = new() { ExportPath = @"C:\Exports" };

        IReadOnlyList<ExportProfile> result = SchemaExportRequestResolver.GetAvailableProfiles(options);

        Assert.That(result.Select(x => x.Name), Is.EqualTo(new[] { "Default" }));
    }

    [TestCase("Explicit", "FromConnection", "Explicit")]
    [TestCase(" ", "FromConnection", "FromConnection")]
    [TestCase(null, null, null)]
    public void SelectProfileName_WhenCalled_PrefersExplicitName(string? requested, string? connectionProfile, string? expected) {
        SchemaConnection connection = new() { Name = "A", ConnectionString = "x", ExportProfileName = connectionProfile };

        string? result = SchemaExportRequestResolver.SelectProfileName(requested, connection);

        Assert.That(result, Is.EqualTo(expected));
    }

    [Test]
    public void Resolve_WhenNamesAreOmitted_UsesLastSelectedConnectionAndConnectionProfile() {
        SchemaOptions options = CreateOptions();
        SchemaExportRequestResolver sut = new();

        SchemaExportRequest result = sut.Resolve(options, null, null);

        using (Assert.EnterMultipleScope()) {
            Assert.That(result.Connection.Name, Is.EqualTo("Analytics"));
            Assert.That(result.Profile.Name, Is.EqualTo("Compact"));
        }
    }

    [Test]
    public void Resolve_WhenExplicitProfileDoesNotExist_ThrowsValidationException() {
        SchemaOptions options = CreateOptions();
        SchemaExportRequestResolver sut = new();

        ExportValidationException? exception = Assert.Throws<ExportValidationException>(
            () => sut.Resolve(options, "Primary", "Missing")
        );

        Assert.That(exception?.Message, Does.Contain("Missing"));
    }

    [Test]
    public void Resolve_WhenSchemaOptionsHaveExcelStyle_PassesSameExcelStyleToRequest() {
        SchemaOptions options = CreateOptions();
        options.ExcelStyle = new ExcelStyleOptions { HeaderBackgroundColor = "#1F4E79" };
        SchemaExportRequestResolver sut = new();

        SchemaExportRequest result = sut.Resolve(options, "Primary", "Default");

        using (Assert.EnterMultipleScope()) {
            Assert.That(result.ExcelStyle, Is.SameAs(options.ExcelStyle));
            Assert.That(result.ExcelStyle.HeaderBackgroundColor, Is.EqualTo("#1F4E79"));
        }
    }

    private static SchemaOptions CreateOptions() {
        return new SchemaOptions {
            ExportPath = @"C:\Default",
            Connections = [
                new SchemaConnection {
                    Name = "Primary",
                    ConnectionString = "Server=Primary;Database=SchemaExporter;",
                    ExportProfileName = "Default"
                },
                new SchemaConnection {
                    Name = "Analytics",
                    ConnectionString = "Server=Analytics;Database=SchemaExporter;",
                    ExportProfileName = "Compact"
                }
            ],
            LastSelectedConnectionName = "Analytics",
            ExportProfiles = [
                new ExportProfile {
                    Name = "Default"
                },
                new ExportProfile {
                    Name = "Compact"
                }
            ],
            ExportResultOptions = new ExportResultOptions {
                UseTimestamp = true,
                TimestampFormat = "yyyyMMdd",
                OverwriteStrategy = OverwriteStrategy.AppendSuffix,
                GenerateMarkdownSidecar = true,
                DiffSourceSnapshotPath = @"C:\Baseline\schema.snapshot.json"
            }
        };
    }
}
