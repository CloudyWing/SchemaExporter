using AngleSharp.Dom;
using Bunit;
using CloudyWing.DesktopKit.Updates;
using CloudyWing.SchemaExporter.Core;
using CloudyWing.SchemaExporter.Core.SchemaProviders;
using CloudyWing.SchemaExporter.Desktop.Components.Layout;
using CloudyWing.SchemaExporter.Desktop.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace CloudyWing.SchemaExporter.Desktop.Tests.Components;

[TestFixture]
public sealed class MainLayoutTests {
    [Test]
    public async Task Render_WhenExportStateChanges_TogglesSettingsLinkAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(directory.Path));
        BlockExport(host);
        ExportWorkspace workspace = host.Context.Services.GetRequiredService<ExportWorkspace>();
        await workspace.InitializeAsync();
        IRenderedComponent<MainLayout> cut = host.Context.Render<MainLayout>();
        bool disabledBefore = IsSettingsLinkDisabled(cut);

        Task export = cut.InvokeAsync(workspace.ExportAsync);
        cut.WaitForState(() => IsSettingsLinkDisabled(cut));
        await cut.InvokeAsync(workspace.CancelExport);
        await export.WaitAsync(TimeSpan.FromSeconds(10));
        cut.WaitForState(() => !IsSettingsLinkDisabled(cut));

        Assert.That(disabledBefore, Is.False);
    }

    [Test]
    public void Render_Always_ShowsTitleNavigationThemeMenuAndVersionLink() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));

        IRenderedComponent<MainLayout> cut = host.Context.Render<MainLayout>();

        using (Assert.EnterMultipleScope()) {
            Assert.That(cut.Find(".app-title").TextContent.Trim(), Is.EqualTo("資料庫結構匯出工具"));
            Assert.That(
                cut.FindAll(".mud-nav-link").Select(x => x.TextContent.Trim()),
                Is.EqualTo(new[] { "匯出", "設定", "關於" })
            );
            Assert.That(cut.FindAll(".dk-theme-menu"), Is.Not.Empty);
            Assert.That(cut.FindAll(".dk-busy-indicator"), Is.Empty);
        }

        cut.Find("button.dk-drawer-version").Click();

        NavigationManager navigation = host.Context.Services.GetRequiredService<NavigationManager>();
        Assert.That(navigation.Uri, Does.EndWith("/about"));
    }

    [Test]
    public async Task Render_WhileExporting_ShowsBusyIndicatorAndKeepsAboutEnabledAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(directory.Path));
        BlockExport(host);
        ExportWorkspace workspace = host.Context.Services.GetRequiredService<ExportWorkspace>();
        await workspace.InitializeAsync();
        IRenderedComponent<MainLayout> cut = host.Context.Render<MainLayout>();

        Task export = cut.InvokeAsync(workspace.ExportAsync);
        cut.WaitForState(() => cut.FindAll(".dk-busy-indicator").Count == 1);
        string busyText = cut.Find(".dk-busy-indicator").TextContent.Trim();
        bool isAboutDisabled = cut.FindAll(".mud-nav-link")
            .Single(x => x.TextContent.Contains("關於", StringComparison.Ordinal))
            .ClassList.Contains("mud-nav-link-disabled");
        await cut.InvokeAsync(workspace.CancelExport);
        await export.WaitAsync(TimeSpan.FromSeconds(10));
        cut.WaitForState(() => cut.FindAll(".dk-busy-indicator").Count == 0);

        using (Assert.EnterMultipleScope()) {
            Assert.That(busyText, Does.Contain("匯出資料庫結構"));
            Assert.That(isAboutDisabled, Is.False);
        }
    }

    [Test]
    public async Task Render_WhenUpdateIsAvailableInManualMode_ShowsIndicatorAsync() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        host.UpdateEngine.IsInstalled.Returns(true);
        host.UpdateEngine.CheckAsync(Arg.Any<UpdateSourceSelection>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<UpdateOffer?>(new UpdateOffer { Version = "9.9.9" }));
        IUpdateService service = host.Context.Services.GetRequiredService<IUpdateService>();
        await service.SetDownloadModeAsync(UpdateDownloadMode.Manual);
        UpdateState state = await service.CheckAsync();

        IRenderedComponent<MainLayout> cut = host.Context.Render<MainLayout>();

        using (Assert.EnterMultipleScope()) {
            Assert.That(state.Phase, Is.EqualTo(UpdatePhase.Available));
            Assert.That(cut.FindAll(".dk-update-indicator"), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task Render_WhenUpdateIsReady_ShowsIndicatorLinkingToUpdateCardAsync() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        await host.PrepareReadyUpdateAsync();
        IRenderedComponent<MainLayout> cut = host.Context.Render<MainLayout>();

        cut.Find(".dk-update-indicator").Click();

        NavigationManager navigation = host.Context.Services.GetRequiredService<NavigationManager>();
        Assert.That(navigation.Uri, Does.EndWith("/settings#updates"));
    }

    [Test]
    public async Task Render_WhenExportingWithReadyUpdate_HidesIndicatorAsync() {
        using TemporaryDirectory directory = TemporaryDirectory.Create();
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(directory.Path));
        BlockExport(host);
        await host.PrepareReadyUpdateAsync();
        ExportWorkspace workspace = host.Context.Services.GetRequiredService<ExportWorkspace>();
        await workspace.InitializeAsync();
        IRenderedComponent<MainLayout> cut = host.Context.Render<MainLayout>();
        int indicatorsBefore = cut.FindAll(".dk-update-indicator").Count;

        Task export = cut.InvokeAsync(workspace.ExportAsync);
        cut.WaitForState(() => cut.FindAll(".dk-update-indicator").Count == 0);
        await cut.InvokeAsync(workspace.CancelExport);
        await export.WaitAsync(TimeSpan.FromSeconds(10));
        cut.WaitForState(() => cut.FindAll(".dk-update-indicator").Count == 1);

        Assert.That(indicatorsBefore, Is.EqualTo(1));
    }

    private static void BlockExport(ComponentTestHost host) {
        host.ProviderFactory.LoadObjectsAsync(Arg.Any<DatabaseType>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(async callInfo => {
                await Task.Delay(Timeout.Infinite, callInfo.Arg<CancellationToken>());
                return (IReadOnlyList<DatabaseObjectSchema>)[];
            });
    }

    private static bool IsSettingsLinkDisabled(IRenderedComponent<MainLayout> cut) {
        return cut.FindAll(".mud-nav-link")
            .Single(x => x.TextContent.Contains("設定", StringComparison.Ordinal))
            .ClassList.Contains("mud-nav-link-disabled");
    }
}
