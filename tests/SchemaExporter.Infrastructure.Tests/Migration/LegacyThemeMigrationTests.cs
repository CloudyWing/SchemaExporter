using System.Text.Json.Nodes;
using CloudyWing.SchemaExporter.Infrastructure.Migration;

namespace CloudyWing.SchemaExporter.Infrastructure.Tests.Migration;

[TestFixture]
public sealed class LegacyThemeMigrationTests {
    private string directory = "";

    [SetUp]
    public void SetUp() {
        directory = Path.Combine(Path.GetTempPath(), "SchemaExporter.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
    }

    [TearDown]
    public void TearDown() {
        Directory.Delete(directory, recursive: true);
    }

    [TestCase("""{ "ThemeMode": "Dark" }""", "Dark")]
    [TestCase("""{ "ThemeMode": "light" }""", "Light")]
    [TestCase("""{ "ThemeMode": 0 }""", "System")]
    public async Task ApplyAsync_WhenOnlyLegacyFileExists_CreatesThemeFileAndKeepsLegacyFile(string legacy, string expected) {
        await File.WriteAllTextAsync(LegacyPath, legacy);

        IReadOnlyList<string> result = await LegacyThemeMigration.ApplyAsync(directory);

        JsonNode theme = JsonNode.Parse(await File.ReadAllTextAsync(ThemePath))!;
        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.Empty);
            Assert.That(theme["Mode"]?.GetValue<string>(), Is.EqualTo(expected));
            Assert.That(File.ReadAllText(LegacyPath), Is.EqualTo(legacy));
        }
    }

    [Test]
    public async Task ApplyAsync_WhenThemeFileAlreadyExists_LeavesBothFilesUntouched() {
        await File.WriteAllTextAsync(LegacyPath, "{ not json");
        await File.WriteAllTextAsync(ThemePath, """{"Mode":"Light"}""");

        IReadOnlyList<string> result = await LegacyThemeMigration.ApplyAsync(directory);

        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.Empty);
            Assert.That(File.ReadAllText(ThemePath), Is.EqualTo("""{"Mode":"Light"}"""));
            Assert.That(File.ReadAllText(LegacyPath), Is.EqualTo("{ not json"));
        }
    }

    [TestCase("{ not json")]
    [TestCase("[]")]
    [TestCase("""{ "ThemeMode": "Purple" }""")]
    [TestCase("""{ "ThemeMode": 9 }""")]
    [TestCase("""{ "ThemeMode": true }""")]
    public async Task ApplyAsync_WhenLegacyFileIsDamaged_WarnsAndWritesNothing(string legacy) {
        await File.WriteAllTextAsync(LegacyPath, legacy);

        IReadOnlyList<string> result = await LegacyThemeMigration.ApplyAsync(directory);

        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Has.Count.EqualTo(1));
            Assert.That(File.Exists(ThemePath), Is.False);
            Assert.That(File.ReadAllText(LegacyPath), Is.EqualTo(legacy));
        }
    }

    [Test]
    public async Task ApplyAsync_WhenNoLegacyFileExists_WritesNothing() {
        IReadOnlyList<string> result = await LegacyThemeMigration.ApplyAsync(directory);

        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.Empty);
            Assert.That(Directory.GetFiles(directory), Is.Empty);
        }
    }

    private string LegacyPath => Path.Combine(directory, "desktop.json");

    private string ThemePath => Path.Combine(directory, "theme.json");
}
