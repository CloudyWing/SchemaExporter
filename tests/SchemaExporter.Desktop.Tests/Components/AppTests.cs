using Bunit;
using CloudyWing.DesktopKit.Core;
using CloudyWing.SchemaExporter.Desktop.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;

namespace CloudyWing.SchemaExporter.Desktop.Tests.Components;

[TestFixture]
public sealed class AppTests {
    [Test]
    public void Render_WhenRouteDoesNotExist_ShowsNotFoundMessage() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        host.Context.Services.AddDesktopKitPrompts();
        host.Context.Services.GetRequiredService<NavigationManager>().NavigateTo("missing-page");

        IRenderedComponent<Desktop.Components.App> cut = host.Context.Render<Desktop.Components.App>();

        Assert.That(cut.Find(".mud-alert").TextContent.Trim(), Is.EqualTo("找不到這個頁面，請回到匯出頁。"));
    }

    [Test]
    public void Render_Always_UsesLightAndDarkPalette() {
        MudTheme theme = RenderTheme();

        using (Assert.EnterMultipleScope()) {
            Assert.That(
                Colors(theme.PaletteLight),
                Is.EqualTo(Expected(
                    "#ffffff", "#f6f6f7", "#f8f8f8", "#ffffff", "#1f2937", "#1f2937", "#4b5563",
                    "rgba(176, 33, 33, .15)", "#c2c2c4", "#c2c2c4", "#dc2626", "#ffffff", "#b02121", "#d97706"
                ))
            );
            Assert.That(
                Colors(theme.PaletteDark),
                Is.EqualTo(Expected(
                    "#1c1b1f", "#161618", "#26242a", "#202127", "#f8fafc", "#f8fafc", "#a8a29e",
                    "rgba(248, 250, 252, .12)", "#3c3f44", "#3c3f44", "#fb923c", "#111827", "#f97316", "#d97706"
                ))
            );
        }
    }

    [Test]
    public void Render_Always_UsesTraditionalChineseFontsForEveryTextLevel() {
        Typography typography = RenderTheme().Typography;

        using (Assert.EnterMultipleScope()) {
            foreach (BaseTypography level in new BaseTypography[] {
                typography.Default, typography.H1, typography.H2, typography.H3, typography.H4, typography.H5,
                typography.H6, typography.Subtitle1, typography.Subtitle2, typography.Body1, typography.Body2,
                typography.Button, typography.Caption, typography.Overline
            }) {
                Assert.That(level.FontFamily, Does.Contain("Microsoft JhengHei UI"), level.GetType().Name);
            }
        }
    }

    private static MudTheme RenderTheme() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        host.Context.Services.AddDesktopKitPrompts();
        IRenderedComponent<Desktop.Components.App> cut = host.Context.Render<Desktop.Components.App>();

        return cut.FindComponent<MudThemeProvider>().Instance.Theme!;
    }

    private static string[] Colors(MudBlazor.Palette palette) {
        return [.. new[] {
            palette.Background, palette.Surface, palette.DrawerBackground, palette.AppbarBackground, palette.AppbarText,
            palette.TextPrimary, palette.TextSecondary, palette.Divider, palette.LinesDefault, palette.LinesInputs,
            palette.Primary, palette.PrimaryContrastText, palette.Secondary, palette.Tertiary
        }.Select(x => x.ToString(MudBlazor.Utilities.MudColorOutputFormats.RGBA))];
    }

    private static string[] Expected(params string[] values) {
        return [.. values.Select(x => new MudBlazor.Utilities.MudColor(x).ToString(MudBlazor.Utilities.MudColorOutputFormats.RGBA))];
    }
}
