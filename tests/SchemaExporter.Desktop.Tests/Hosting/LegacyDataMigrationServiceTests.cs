using CloudyWing.DesktopKit.Core;
using CloudyWing.DesktopKit.MudBlazor;
using CloudyWing.SchemaExporter.Desktop.Hosting;
using Microsoft.Extensions.Logging;

namespace CloudyWing.SchemaExporter.Desktop.Tests.Hosting;

[TestFixture]
public sealed class LegacyDataMigrationServiceTests {
    [Test]
    public async Task StartAsync_WhenOnlyLegacyThemeExists_CreatesReadableThemePreferenceAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "desktop.json"), """{ "ThemeMode": "Dark" }""");
        ListLogger sutLogger = new();

        await new LegacyDataMigrationService(directory.Path, sutLogger).StartAsync(CancellationToken.None);

        using (Assert.EnterMultipleScope()) {
            Assert.That(LoadTheme(directory), Is.EqualTo(ThemeMode.Dark));
            Assert.That(sutLogger.Messages, Is.Empty);
        }
    }

    [Test]
    public async Task StartAsync_WhenThemePreferenceExists_KeepsItAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "desktop.json"), """{ "ThemeMode": "Dark" }""");
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "theme.json"), """{ "Mode": "Light" }""");

        await new LegacyDataMigrationService(directory.Path, new ListLogger()).StartAsync(CancellationToken.None);

        Assert.That(LoadTheme(directory), Is.EqualTo(ThemeMode.Light));
    }

    [Test]
    public async Task StartAsync_WhenLegacyThemeIsCorrupted_LogsWarningAndFollowsSystemAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "desktop.json"), "{");
        ListLogger sutLogger = new();

        await new LegacyDataMigrationService(directory.Path, sutLogger).StartAsync(CancellationToken.None);

        using (Assert.EnterMultipleScope()) {
            Assert.That(File.Exists(Path.Combine(directory.Path, "theme.json")), Is.False);
            Assert.That(LoadTheme(directory), Is.EqualTo(ThemeMode.System));
            Assert.That(sutLogger.Messages, Has.Exactly(1).Contains("desktop.json"));
        }
    }

    [Test]
    public async Task StartAsync_WhenLegacySettingCannotBeConverted_LogsWarningAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        await File.WriteAllTextAsync(
            Path.Combine(directory.Path, "appsettings.json"),
            """{ "Schema": { "ExportResultOptions": { "GenerateAiContext": "yes" } } }"""
        );
        ListLogger sutLogger = new();

        await new LegacyDataMigrationService(directory.Path, sutLogger).StartAsync(CancellationToken.None);

        Assert.That(sutLogger.Messages, Has.Exactly(1).Contains("GenerateAiContext"));
    }

    [Test]
    public async Task StartAsync_WhenSettingsAreCorrupted_StillMigratesThemeAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "appsettings.json"), "{");
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "desktop.json"), """{ "ThemeMode": "Light" }""");

        await new LegacyDataMigrationService(directory.Path, new ListLogger()).StartAsync(CancellationToken.None);

        Assert.That(LoadTheme(directory), Is.EqualTo(ThemeMode.Light));
    }

    private static ThemeMode LoadTheme(TemporaryDirectory directory) {
        return new FileThemePreferenceStore(new AtomicFileStore(directory.Path)).Load();
    }

    private sealed class ListLogger : ILogger<LegacyDataMigrationService> {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel) {
            return true;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) {
            Messages.Add(formatter(state, exception));
        }
    }
}
