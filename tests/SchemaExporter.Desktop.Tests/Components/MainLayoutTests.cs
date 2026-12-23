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
    public void Render_Always_ShowsTitleAndTwoNavigationItemsWithoutThemeMenu() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));

        IRenderedComponent<MainLayout> cut = host.Context.Render<MainLayout>();

        using (Assert.EnterMultipleScope()) {
            Assert.That(cut.Find(".app-title").TextContent.Trim(), Is.EqualTo("資料庫結構匯出工具"));
            Assert.That(cut.FindAll(".mud-nav-link").Select(x => x.TextContent.Trim()), Is.EqualTo(new[] { "匯出", "設定" }));
            Assert.That(cut.FindAll(".dk-theme-menu"), Is.Empty);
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
