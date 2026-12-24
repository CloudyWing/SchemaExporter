using CloudyWing.SchemaExporter.Infrastructure.Configuration;

namespace CloudyWing.SchemaExporter.Infrastructure.Tests.Configuration;

[TestFixture]
[NonParallelizable]
public sealed class AppPathsTests {
    [Test]
    public async Task EnsureUserConfigExists_WhenUserConfigIsMissing_CopiesInstallConfig() {
        using AppSettingsTestScope scope = new();
        string installConfig = """
            {
              "Schema": {
                "ExportPath": "C:\\Install\\Exports"
              }
            }
            """;
        await File.WriteAllTextAsync(scope.InstallConfigPath, installConfig);

        AppPaths.EnsureUserConfigExists(scope.UserConfigDirectory);

        string userConfig = await File.ReadAllTextAsync(scope.UserConfigPath);
        using (Assert.EnterMultipleScope()) {
            Assert.That(File.Exists(scope.UserConfigPath), Is.True);
            Assert.That(userConfig, Is.EqualTo(installConfig));
        }
    }

    [Test]
    public async Task EnsureUserConfigExists_WhenUserConfigAlreadyExists_DoesNotOverwriteIt() {
        using AppSettingsTestScope scope = new();
        string installConfig = """
            {
              "Schema": {
                "ExportPath": "C:\\Install\\Exports"
              }
            }
            """;
        string existingUserConfig = """
            {
              "Schema": {
                "ExportPath": "C:\\User\\Exports"
              }
            }
            """;
        await File.WriteAllTextAsync(scope.InstallConfigPath, installConfig);
        Directory.CreateDirectory(scope.UserConfigDirectory);
        await File.WriteAllTextAsync(scope.UserConfigPath, existingUserConfig);

        AppPaths.EnsureUserConfigExists(scope.UserConfigDirectory);

        string userConfig = await File.ReadAllTextAsync(scope.UserConfigPath);
        Assert.That(userConfig, Is.EqualTo(existingUserConfig));
    }

    [Test]
    public void ResolveUserConfigDirectory_WhenRedirectIsFullyQualified_ReturnsRedirectedDirectory() {
        using AppSettingsTestScope scope = new();

        string result = AppPaths.ResolveUserConfigDirectory(scope.UserConfigDirectory);

        Assert.That(result, Is.EqualTo(scope.UserConfigDirectory));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("relative\\data")]
    [TestCase(".\\data")]
    [TestCase("\\data")]
    [TestCase("C:data")]
    public void ResolveUserConfigDirectory_WhenRedirectIsNotFullyQualified_UsesLocalAppData(string? redirectedDirectory) {
        using AppSettingsTestScope scope = new();

        string result = AppPaths.ResolveUserConfigDirectory(redirectedDirectory);

        Assert.That(result, Is.EqualTo(Path.Combine(scope.LocalAppDataDirectory, "SchemaExporter")));
    }

    [Test]
    public void UserConfigDirectory_WhenNoRedirectIsGiven_UsesLocalAppData() {
        using AppSettingsTestScope scope = new();

        string result = AppPaths.UserConfigDirectory;

        Assert.That(result, Is.EqualTo(Path.Combine(scope.LocalAppDataDirectory, "SchemaExporter")));
    }
}
