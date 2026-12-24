using System.Text.Json.Nodes;
using CloudyWing.SchemaExporter.Infrastructure.Migration;

namespace CloudyWing.SchemaExporter.Infrastructure.Tests.Migration;

[TestFixture]
public sealed class LegacySettingsMigrationTests {
    [Test]
    public void Apply_WhenOnlyLegacyAiContextExists_CopiesItToSchemaSummary() {
        JsonObject root = Parse("""{ "Schema": { "ExportResultOptions": { "GenerateAiContext": true } } }""");

        IReadOnlyList<string> result = LegacySettingsMigration.Apply(root);

        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.Empty);
            Assert.That(ReadSummary(root)?.GetValue<bool>(), Is.True);
        }
    }

    [Test]
    public void Apply_WhenSchemaSummaryAlreadyExists_IgnoresLegacyValue() {
        JsonObject root = Parse(
            """{ "Schema": { "ExportResultOptions": { "GenerateAiContext": true, "GenerateSchemaSummary": false } } }"""
        );

        IReadOnlyList<string> result = LegacySettingsMigration.Apply(root);

        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Is.Empty);
            Assert.That(ReadSummary(root)?.GetValue<bool>(), Is.False);
        }
    }

    [Test]
    public void Apply_WhenLegacyAiContextIsNotBoolean_WarnsAndKeepsDefault() {
        JsonObject root = Parse("""{ "Schema": { "ExportResultOptions": { "GenerateAiContext": "yes" } } }""");

        IReadOnlyList<string> result = LegacySettingsMigration.Apply(root);

        using (Assert.EnterMultipleScope()) {
            Assert.That(result, Has.Count.EqualTo(1));
            Assert.That(ReadSummary(root), Is.Null);
        }
    }

    [TestCase("""{ "Schema": {} }""", 0)]
    [TestCase("""{ "SettingsVersion": 3, "Schema": {} }""", 0)]
    [TestCase("""{ "SettingsVersion": "abc", "Schema": {} }""", 1)]
    public void Apply_WhenSettingsVersionVaries_WarnsOnlyForNonInteger(string json, int expectedWarnings) {
        JsonObject root = Parse(json);

        IReadOnlyList<string> result = LegacySettingsMigration.Apply(root);

        Assert.That(result, Has.Count.EqualTo(expectedWarnings));
    }

    [TestCase("{ not json")]
    [TestCase("""{ "Schema": 1 }""")]
    [TestCase("""{ "Schema": {}, "Schema": {} }""")]
    public void CreateOverlay_WhenFileCannotBeConverted_ReturnsEmpty(string content) {
        using TemporaryFile file = new(content);

        IReadOnlyDictionary<string, string?> result = LegacySettingsMigration.CreateOverlay(file.Path);

        Assert.That(result, Is.Empty);
    }

    private static JsonObject Parse(string json) {
        return JsonNode.Parse(json)!.AsObject();
    }

    private static JsonNode? ReadSummary(JsonObject root) {
        return root["Schema"]!["ExportResultOptions"]!["GenerateSchemaSummary"];
    }

    private sealed class TemporaryFile : IDisposable {
        public TemporaryFile(string content) {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"SchemaExporter.Tests.{Guid.NewGuid():N}.json");
            File.WriteAllText(Path, content);
        }

        public string Path { get; }

        public void Dispose() {
            File.Delete(Path);
        }
    }
}
