using CloudyWing.SchemaExporter.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;

namespace CloudyWing.SchemaExporter.Infrastructure.Tests.Configuration;

[TestFixture]
[NonParallelizable]
public sealed class SchemaExporterConfigurationTests {
    [Test]
    public void Build_WhenUserConfigIsNotRequired_DoesNotCreateUserConfig() {
        using AppSettingsTestScope scope = new();

        IConfiguration result = SchemaExporterConfiguration.Build(requiresUserConfig: false, scope.UserConfigDirectory);

        using (Assert.EnterMultipleScope()) {
            Assert.That(result.GetChildren(), Is.Empty);
            Assert.That(File.Exists(scope.UserConfigPath), Is.False);
        }
    }

    [Test]
    public async Task Build_WhenUserConfigIsRequiredAndMissing_CopiesInstallTemplateAndReadsIt() {
        using AppSettingsTestScope scope = new();
        await File.WriteAllTextAsync(scope.InstallConfigPath, """
            {
              "Schema": {
                "ExportPath": "C:\\Template\\Exports"
              }
            }
            """);

        IConfiguration result = SchemaExporterConfiguration.Build(requiresUserConfig: true, scope.UserConfigDirectory);

        using (Assert.EnterMultipleScope()) {
            Assert.That(File.Exists(scope.UserConfigPath), Is.True);
            Assert.That(result["Schema:ExportPath"], Is.EqualTo(@"C:\Template\Exports"));
        }
    }

    [TestCase(null, "True")]
    [TestCase("false", "false")]
    [NonParallelizable]
    public async Task Build_WhenFileUsesLegacyAiContextName_MapsItBelowEnvironmentVariables(
        string? environmentValue,
        string expected
    ) {
        using AppSettingsTestScope scope = new();
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, """
            {
              // 舊版本允許的註解
              "Schema": { "ExportResultOptions": { "GenerateAiContext": true, }, }
            }
            """);
        const string variableName = "Schema__ExportResultOptions__GenerateSchemaSummary";
        string? original = Environment.GetEnvironmentVariable(variableName);
        try {
            Environment.SetEnvironmentVariable(variableName, environmentValue);

            IConfiguration result = SchemaExporterConfiguration.Build(requiresUserConfig: true, scope.UserConfigDirectory);

            Assert.That(result["Schema:ExportResultOptions:GenerateSchemaSummary"], Is.EqualTo(expected));
        } finally {
            Environment.SetEnvironmentVariable(variableName, original);
        }
    }
}
