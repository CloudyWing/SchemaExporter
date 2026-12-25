using CloudyWing.DesktopKit.Core;
using CloudyWing.DesktopKit.MudBlazor;
using CloudyWing.DesktopKit.Updates;
using CloudyWing.DesktopKit.Wpf;
using CloudyWing.SchemaExporter.Desktop.Hosting;
using CloudyWing.SchemaExporter.Desktop.State;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace CloudyWing.SchemaExporter.Desktop.Tests.Hosting;

[TestFixture]
public sealed class DesktopServiceCollectionExtensionsTests {
    [Test]
    public async Task AddSchemaExporterDesktop_WithHostRegistrations_ResolvesDesktopServicesAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        ServiceCollection services = new();
        // 儲存服務與 BlazorWebView 由 DesktopKit 的主機在呼叫端註冊之前提供。
        services.AddDesktopKitStorage("CloudyWing.SchemaExporter", options => options.RootOverride = directory.Path);
        services.AddDesktopKitWpf();

        services.AddSchemaExporterDesktop(new ConfigurationBuilder().Build(), directory.Path, usesIsolatedUpdates: false);
        // 正式引擎建立時會查詢本機的安裝資訊，註冊內容確認後換成替身，測試不讀寫暫存目錄以外的位置。
        bool registersOwnEngine = services.Any(x => x.ServiceType == typeof(IUpdateEngine) && x.ImplementationType == typeof(IsolatedUpdateEngine));
        services.Replace(ServiceDescriptor.Singleton(Substitute.For<IUpdateEngine>()));

        await using ServiceProvider provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }
        );
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        using (Assert.EnterMultipleScope()) {
            Assert.That(provider.GetRequiredService<ExportWorkspace>(), Is.Not.Null);
            Assert.That(provider.GetRequiredService<SettingsWorkspace>(), Is.Not.Null);
            Assert.That(provider.GetRequiredService<ThemeService>(), Is.Not.Null);
            Assert.That(provider.GetRequiredService<IThemePreferenceStore>(), Is.InstanceOf<FileThemePreferenceStore>());
            Assert.That(provider.GetRequiredService<IPromptService>(), Is.Not.Null);
            Assert.That(provider.GetRequiredService<IPromptPresenterRegistry>(), Is.Not.Null);
            Assert.That(provider.GetRequiredService<IFileDialogService>(), Is.Not.Null);
            Assert.That(provider.GetServices<IHostedService>().First(), Is.InstanceOf<LegacyDataMigrationService>());
            Assert.That(provider.GetServices<IHostedService>().OfType<ExportSleepPreventionService>(), Has.Exactly(1).Items);
            Assert.That(provider.GetRequiredService<IUpdateService>(), Is.Not.Null);
            Assert.That(provider.GetRequiredService<IUpdatePreferenceStore>(), Is.InstanceOf<FileUpdatePreferenceStore>());
            Assert.That(provider.GetRequiredService<IUpdateApplyGate>(), Is.InstanceOf<BusyCoordinatorUpdateApplyGate>());
            Assert.That(registersOwnEngine, Is.False);
        }
    }

    [Test]
    public async Task AddSchemaExporterDesktop_WhenUpdatesAreIsolated_NeverReportsAnUpdateAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        ServiceCollection services = new();
        services.AddDesktopKitStorage("CloudyWing.SchemaExporter", options => options.RootOverride = directory.Path);

        services.AddSchemaExporterDesktop(new ConfigurationBuilder().Build(), directory.Path, usesIsolatedUpdates: true);

        await using ServiceProvider provider = services.BuildServiceProvider();
        UpdateState state = await provider.GetRequiredService<IUpdateService>().CheckAsync();
        using (Assert.EnterMultipleScope()) {
            Assert.That(provider.GetRequiredService<IUpdateEngine>(), Is.InstanceOf<IsolatedUpdateEngine>());
            Assert.That(state.Phase, Is.EqualTo(UpdatePhase.NotInstalled));
        }
    }

    [Test]
    public async Task AddSchemaExporterDesktop_WhenInformationIsLogged_WritesFileUnderLogsDirectoryAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        ServiceCollection services = new();
        services.AddSchemaExporterDesktop(new ConfigurationBuilder().Build(), directory.Path, usesIsolatedUpdates: false);

        await using (ServiceProvider provider = services.BuildServiceProvider()) {
            ILogger logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Test");
            logger.Log(LogLevel.Information, default, "寫入檔案記錄", null, (message, _) => message);
            logger.Log(LogLevel.Debug, default, "低於最低等級", null, (message, _) => message);
        }

        string content = await File.ReadAllTextAsync(Path.Combine(directory.Path, "logs", "schema-exporter.log"));
        using (Assert.EnterMultipleScope()) {
            Assert.That(content, Does.Contain("寫入檔案記錄"));
            Assert.That(content, Does.Not.Contain("低於最低等級"));
        }
    }
}
