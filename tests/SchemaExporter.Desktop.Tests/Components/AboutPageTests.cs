using Bunit;
using CloudyWing.SchemaExporter.Core;
using CloudyWing.SchemaExporter.Desktop.Components.Pages;
using CloudyWing.SchemaExporter.Desktop.Models;

namespace CloudyWing.SchemaExporter.Desktop.Tests.Components;

[TestFixture]
public sealed class AboutPageTests {
    [Test]
    public void Render_Always_ShowsDiagnosticActions() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));

        IRenderedComponent<About> cut = host.Context.Render<About>();

        Assert.That(
            cut.FindAll("button").Select(x => x.TextContent.Trim()),
            Is.SupersetOf(new[] { "複製診斷資訊", "開啟記錄資料夾", "開啟資料資料夾" })
        );
    }

    [Test]
    public void Render_Always_ListsEveryNoticeGroupAndShowsTextWhenExpanded() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IReadOnlyList<ThirdPartyNoticeGroup> groups = ThirdPartyNoticeCatalog.Load();

        IRenderedComponent<About> cut = host.Context.Render<About>();
        cut.FindAll(".mud-expand-panel-header")
            .Single(x => x.TextContent.Contains("Oracle", StringComparison.Ordinal))
            .Click();

        using (Assert.EnterMultipleScope()) {
            Assert.That(cut.FindAll(".mud-expand-panel"), Has.Count.EqualTo(groups.Count));
            cut.WaitForAssertion(() => Assert.That(cut.Markup, Does.Contain("Oracle Free Distribution")));
        }
    }

    [Test]
    public void Render_WhenConnectionHasPassword_MarkupContainsNoConnectionData() {
        SchemaConnection connection = new() {
            Name = "Primary",
            ConnectionString = "Server=db.example.test;User Id=app;Password=AboutPageSecret;"
        };
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports", connection));

        IRenderedComponent<About> cut = host.Context.Render<About>();

        using (Assert.EnterMultipleScope()) {
            Assert.That(cut.Markup, Does.Not.Contain("AboutPageSecret"));
            Assert.That(cut.Markup, Does.Not.Contain("db.example.test"));
        }
    }
}
