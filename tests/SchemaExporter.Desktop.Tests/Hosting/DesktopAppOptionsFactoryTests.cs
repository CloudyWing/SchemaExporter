using System.Windows;
using CloudyWing.DesktopKit.Core;
using CloudyWing.DesktopKit.Hosting;
using CloudyWing.DesktopKit.Wpf;
using CloudyWing.SchemaExporter.Desktop.Hosting;
using CloudyWing.SchemaExporter.Desktop.State;
using CloudyWing.SchemaExporter.Infrastructure.Configuration;
using Microsoft.Extensions.Hosting;

namespace CloudyWing.SchemaExporter.Desktop.Tests.Hosting;

[TestFixture]
public sealed class DesktopAppOptionsFactoryTests {
    [TestCase(null)]
    [TestCase("relative\\data")]
    public void Create_WithoutRedirection_UsesDefaultDataDirectory(string? redirected) {
        string expected = AppPaths.ResolveUserConfigDirectory(null);

        DesktopAppOptions options = DesktopAppOptionsFactory.Create(redirected);

        using (Assert.EnterMultipleScope()) {
            Assert.That(ResolveDataDirectory(options), Is.EqualTo(expected));
            Assert.That(ComposeWebView(options).UserDataFolder, Is.EqualTo(Path.Combine(expected, "webview2")));
            Assert.That(options.SingleInstance.Configure, Is.Null);
            Assert.That(options.Velopack.Replacement, Is.Null);
        }
    }

    [Test]
    public void Create_Always_KeepsWindowAndUpdateBehavior() {
        DesktopAppOptions options = DesktopAppOptionsFactory.Create(null);

        using (Assert.EnterMultipleScope()) {
            Assert.That(options.AppId, Is.EqualTo("CloudyWing.SchemaExporter"));
            Assert.That(options.UICulture?.Name, Is.EqualTo("zh-Hant"));
            Assert.That(options.ApplyUpdateOnExit, Is.False);
            Assert.That(options.StartUpdateServiceOnStartup, Is.True);
            Assert.That(options.MainWindow.Title, Is.EqualTo("資料庫結構匯出工具"));
            Assert.That(options.MainWindow.IconUri?.OriginalString, Is.EqualTo("/Assets/SchemaExporter.ico"));
            Assert.That(options.MainWindow.StartupLocation, Is.EqualTo(WindowStartupLocation.CenterScreen));
            Assert.That(options.MainWindow.Width, Is.EqualTo(1100));
            Assert.That(options.MainWindow.Height, Is.EqualTo(760));
            Assert.That(options.MainWindow.MinWidth, Is.EqualTo(900));
            Assert.That(options.MainWindow.MinHeight, Is.EqualTo(600));
            Assert.That(options.MainWindow.Tray.IsEnabled, Is.False);
            Assert.That(ComposeWebView(options).ExternalLinks, Is.EqualTo(ExternalLinkMode.Cancel));
        }
    }

    [Test]
    public void Create_Always_LimitsSessionEndingShutdownToFourSeconds() {
        DesktopAppOptions options = DesktopAppOptionsFactory.Create(null);
        WindowCloseOptions close = new();

        options.MainWindow.CloseController.Configure!(close, null!);

        using (Assert.EnterMultipleScope()) {
            Assert.That(close.SessionEndingShutdownTimeout, Is.EqualTo(TimeSpan.FromSeconds(4)));
            Assert.That(close.ShutdownTimeout, Is.EqualTo(TimeSpan.FromSeconds(30)));
        }
    }

    [Test]
    public void Create_WhenRedirected_IsolatesDirectoryInstanceNameAndVelopack() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();

        DesktopAppOptions options = DesktopAppOptionsFactory.Create(directory.Path);

        string appId = ResolveInstanceAppId(options);
        using (Assert.EnterMultipleScope()) {
            Assert.That(ResolveDataDirectory(options), Is.EqualTo(directory.Path));
            Assert.That(ComposeWebView(options).UserDataFolder, Is.EqualTo(Path.Combine(directory.Path, "webview2")));
            Assert.That(ComposeWebView(options).ExternalLinks, Is.EqualTo(ExternalLinkMode.Cancel));
            Assert.That(options.ApplyUpdateOnExit, Is.False);
            Assert.That(options.Velopack.Replacement, Is.Not.Null);
            Assert.That(appId, Does.Match("^CloudyWing\\.SchemaExporter\\.[0-9A-F]{16}$"));
        }
    }

    [Test]
    public void Create_WhenRedirected_DerivesInstanceNameFromDirectoryIgnoringCase() {
        using TemporaryDirectory first = TemporaryDirectory.Create();
        using TemporaryDirectory second = TemporaryDirectory.Create();

        string original = ResolveInstanceAppId(DesktopAppOptionsFactory.Create(first.Path));
        string upperCased = ResolveInstanceAppId(DesktopAppOptionsFactory.Create(first.Path.ToUpperInvariant() + "\\"));
        string other = ResolveInstanceAppId(DesktopAppOptionsFactory.Create(second.Path));

        using (Assert.EnterMultipleScope()) {
            Assert.That(upperCased, Is.EqualTo(original));
            Assert.That(other, Is.Not.EqualTo(original));
        }
    }

    [Test]
    public async Task OnBeforeServices_WhenSettingsAreValid_AllowsHostConfigurationAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "appsettings.json"), "{}");
        DesktopAppOptions options = DesktopAppOptionsFactory.Create(directory.Path);
        HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());

        await options.OnBeforeServices!(null!, CancellationToken.None);
        options.ConfigureHost!(builder, null!);

        Assert.That(builder.Services.Select(x => x.ServiceType), Does.Contain(typeof(ExportWorkspace)));
    }

    [Test]
    public async Task OnBeforeServices_WhenSettingsAreCorrupted_SetsFailureMessageAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "appsettings.json"), "{");
        DesktopAppOptions options = DesktopAppOptionsFactory.Create(directory.Path);
        StartupGuardOptions guard = new();
        options.StartupGuard.Configure!(guard, null!);

        InvalidDataException? exception = Assert.ThrowsAsync<InvalidDataException>(
            () => options.OnBeforeServices!(null!, CancellationToken.None)
        );

        using (Assert.EnterMultipleScope()) {
            Assert.That(guard.FailureTitle, Is.EqualTo("啟動失敗"));
            Assert.That(guard.FailureMessage, Is.EqualTo($"應用程式啟動失敗：{exception?.Message}"));
        }
    }

    private static string ResolveDataDirectory(DesktopAppOptions options) {
        UserDataDirectoryOptions directoryOptions = new();
        options.ConfigureDataDirectory!(directoryOptions);
        return directoryOptions.RootOverride!;
    }

    private static WebViewHostOptions ComposeWebView(DesktopAppOptions options) {
        WebViewHostOptions webViewOptions = new();
        options.MainWindow.ConfigureWebView!(webViewOptions, null!);
        return webViewOptions;
    }

    private static string ResolveInstanceAppId(DesktopAppOptions options) {
        SingleInstanceOptions instanceOptions = new() { AppId = options.AppId };
        options.SingleInstance.Configure!(instanceOptions, null!);
        return instanceOptions.AppId;
    }
}
