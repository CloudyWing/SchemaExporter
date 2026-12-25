using System.Security.Cryptography;
using AngleSharp.Dom;
using Bunit;
using CloudyWing.DesktopKit.MudBlazor;
using CloudyWing.DesktopKit.Updates;
using CloudyWing.SchemaExporter.Core;
using CloudyWing.DesktopKit.Core;
using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Desktop.Components.Pages;
using CloudyWing.SchemaExporter.Desktop.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace CloudyWing.SchemaExporter.Desktop.Tests.Components;

[TestFixture]
public sealed class SettingsPageTests {
    [Test]
    public void Render_WhenConnectionIsEnvironmentReference_DisablesEncryptionOption() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(
            @"C:\Exports",
            new SchemaConnection { Name = "Ci", ConnectionString = "${env:CI_DB}" }
        ));

        IRenderedComponent<Settings> cut = RenderLoaded(host);

        using (Assert.EnterMultipleScope()) {
            Assert.That(FindEncryptionCheckbox(cut).HasAttribute("disabled"), Is.True);
            Assert.That(cut.Markup, Does.Contain("環境變數參照不需加密"));
        }
    }

    [Test]
    public void Render_WhenConnectionIsPlainText_EnablesEncryptionOption() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));

        IRenderedComponent<Settings> cut = RenderLoaded(host);

        IElement checkbox = FindEncryptionCheckbox(cut);
        using (Assert.EnterMultipleScope()) {
            Assert.That(checkbox.HasAttribute("disabled"), Is.False);
            Assert.That(checkbox.HasAttribute("checked"), Is.False);
        }
    }

    [Test]
    public void Render_WhenEncryptedValueCannotBeDecrypted_ShowsReentryWarning() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(
            @"C:\Exports",
            new SchemaConnection { Name = "Prod", ConnectionString = "dpapi:FOREIGN" }
        ));
        host.Protector.Unprotect("dpapi:FOREIGN").Throws(new CryptographicException("key not valid"));

        IRenderedComponent<Settings> cut = RenderLoaded(host);

        Assert.That(cut.Markup, Does.Contain("無法解開，請重新輸入"));
    }

    [Test]
    public void Render_WhenConnectionStringIsShown_MasksItByDefault() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));

        IRenderedComponent<Settings> cut = RenderLoaded(host);

        Assert.That(cut.FindAll("input[type=password]"), Has.Count.EqualTo(1));
    }

    [Test]
    public void SelectTheme_WhenDarkIsChosen_AppliesAndPersistsWithoutSavingSettings() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<Settings> cut = RenderLoaded(host);

        FindThemeOption(cut, "深色").Click();
        string preferencePath = host.ThemeFilePath;
        cut.WaitForState(() => File.Exists(preferencePath));

        using (Assert.EnterMultipleScope()) {
            Assert.That(host.ThemeService.Mode, Is.EqualTo(ThemeMode.Dark));
            Assert.That(File.ReadAllText(preferencePath), Does.Contain("Dark"));
            host.SettingsService.DidNotReceive().UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>());
        }
    }

    [Test]
    public void Render_WhenThemePreferenceCannotBeSaved_ShowsWarning() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        // 偏好檔路徑已被資料夾佔用時寫入會失敗，用來觸發儲存錯誤。
        Directory.CreateDirectory(host.ThemeFilePath);
        IRenderedComponent<Settings> cut = RenderLoaded(host);

        FindThemeOption(cut, "深色").Click();
        cut.WaitForState(() => host.ThemeService.SaveErrorMessage is not null && cut.FindAll(".mud-alert").Count > 0);

        Assert.That(cut.Find(".mud-alert").TextContent, Does.Contain(host.ThemeService.SaveErrorMessage!));
    }

    [Test]
    public void Render_WhenLoaded_ShowsFourTabsWithExcelStyleLast() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));

        IRenderedComponent<Settings> cut = RenderLoaded(host);

        Assert.That(
            cut.FindAll(".mud-tab").Select(x => x.TextContent.Trim()),
            Is.EqualTo(new[] { "連線", "匯出設定檔", "敏感資料遮罩", "Excel 樣式" })
        );
    }

    [Test]
    public void ExcelStyleTab_WhenActivated_ShowsPresetButtonsAndAllSeventeenControls() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);

        string[] labels = [
            "標題列底色", "標題列字色", "標題列粗體", "標籤格底色", "標籤格字色", "標籤格粗體",
            "啟用隔行底色", "隔行底色", "隔行字色", "主鍵列底色", "主鍵列字色", "主鍵列粗體",
            "字型名稱", "字級", "框線", "凍結標題列", "自動篩選"
        ];
        using (Assert.EnterMultipleScope()) {
            Assert.That(
                cut.FindAll("button").Select(x => x.TextContent.Trim()).Where(x => x is "紅橘" or "淺藍" or "深藍" or "黑白"),
                Is.EqualTo(new[] { "紅橘", "淺藍", "深藍", "黑白" })
            );
            foreach (string label in labels) {
                Assert.That(FindControl(cut, label), Is.Not.Null, label);
            }

            Assert.That(
                cut.FindAll(".option-grid[role=group]").Select(x => x.GetAttribute("aria-label")),
                Is.EqualTo(new[] { "字型", "標題列", "標籤格", "隔行底色", "主鍵列", "工作表" })
            );
        }
    }

    [Test]
    public void ExcelStyleTab_WhenRedOrangeIsClicked_FillsColorFieldsAndKeepsFontAndDoesNotSave() {
        // 先載入與紅橘不同的配色，點擊前後的值才會不同，按鈕綁定失效時測試會失敗。
        SchemaOptions options = ComponentTestHost.CreateOptions(@"C:\Exports");
        ExcelStylePresets.Apply(options.ExcelStyle, ExcelStylePresetKind.Monochrome);
        using ComponentTestHost host = new(options);
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);

        Assert.That(FindControl(cut, "啟用隔行底色").HasAttribute("checked"), Is.False);

        FindButton(cut, "紅橘").Click();

        using (Assert.EnterMultipleScope()) {
            Assert.That(FindControl(cut, "標題列底色").GetAttribute("value"), Is.EqualTo("#C00000"));
            Assert.That(FindControl(cut, "標題列字色").GetAttribute("value"), Is.EqualTo("#FFFFFF"));
            Assert.That(FindControl(cut, "標籤格底色").GetAttribute("value"), Is.EqualTo("#FCE4D6"));
            Assert.That(FindControl(cut, "標籤格字色").GetAttribute("value"), Is.EqualTo("#C00000"));
            Assert.That(FindControl(cut, "隔行底色").GetAttribute("value"), Is.EqualTo("#FCE4D6"));
            Assert.That(FindControl(cut, "主鍵列底色").GetAttribute("value"), Is.EqualTo("#F4B183"));
            Assert.That(FindControl(cut, "啟用隔行底色").HasAttribute("checked"), Is.True);
            Assert.That(FindControl(cut, "字型名稱").GetAttribute("value"), Is.EqualTo("微軟正黑體"));
            Assert.That(FindControl(cut, "字級").GetAttribute("value"), Is.EqualTo("11"));
            host.SettingsService.DidNotReceive().UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>());
        }
    }

    [Test]
    public void ExcelStyleTab_WhenActivated_PlacesFontSectionFirstAndSheetSectionLast() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);

        string[] headings = cut.FindAll(".mud-tabs-panels h6").Select(x => x.TextContent.Trim()).ToArray();
        IElement[] groups = cut.FindAll(".option-grid[role=group]").ToArray();
        IElement fontGroup = groups.Single(x => x.GetAttribute("aria-label") == "字型");
        IElement firstColorGroup = groups.Single(x => x.GetAttribute("aria-label") == "標題列");

        using (Assert.EnterMultipleScope()) {
            Assert.That(headings, Is.EqualTo(new[] { "字型", "內建樣式", "上色區域", "工作表" }));
            Assert.That(Array.IndexOf(groups, fontGroup), Is.LessThan(Array.IndexOf(groups, firstColorGroup)));
        }
    }

    [Test]
    public void ExcelStyleTab_WhenFontNameIsOpened_ListsFourFontsInOrder() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<MudPopoverProvider> popover = host.Context.Render<MudPopoverProvider>();
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);

        OpenFontNameList(cut, popover);

        using (Assert.EnterMultipleScope()) {
            Assert.That(
                popover.FindAll(".mud-list-item").Select(x => x.TextContent.Trim()),
                Is.EqualTo(new[] { "微軟正黑體", "新細明體", "Calibri", "Arial" })
            );
            Assert.That(popover.Markup, Does.Not.Contain("No items"));
        }
    }

    [Test]
    public void ExcelStyleTab_WhenFontIsPickedFromList_SavesPickedFontName() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<MudPopoverProvider> popover = host.Context.Render<MudPopoverProvider>();
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);
        OpenFontNameList(cut, popover);

        popover.FindAll(".mud-list-item")
            .Single(x => x.TextContent.Trim() == "Arial")
            .TriggerEvent("onclick", new MouseEventArgs());
        FindButton(cut, "儲存").Click();

        Assert.That(host.SavedOptions.Select(x => x.ExcelStyle.FontName), Is.EqualTo(new[] { "Arial" }));
    }

    [Test]
    public void ExcelStyleTab_WhenListedFontIsTyped_ListsTypedFontFirst() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<MudPopoverProvider> popover = host.Context.Render<MudPopoverProvider>();
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);
        FindControl(cut, "字型名稱").Input("Arial");

        OpenFontNameList(cut, popover);

        // 按 Enter 時會選取清單第一項，已輸入的字型排在第一項才不會被換掉。
        Assert.That(
            popover.FindAll(".mud-list-item").Select(x => x.TextContent.Trim()),
            Is.EqualTo(new[] { "Arial", "微軟正黑體", "新細明體", "Calibri" })
        );
    }

    [Test]
    public void ExcelStyleTab_WhenFontNameOutsideListIsTyped_SavesTypedFontName() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);

        FindControl(cut, "字型名稱").Input("標楷體");
        FindButton(cut, "儲存").Click();

        Assert.That(host.SavedOptions.Select(x => x.ExcelStyle.FontName), Is.EqualTo(new[] { "標楷體" }));
    }

    [Test]
    public void ExcelStyleTab_WhenFontNameIsCleared_ShowsErrorAndDoesNotSave() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);
        NavigationManager navigation = cut.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("settings");
        const string ErrorText = "請輸入字型名稱。";
        bool initialHasError = cut.Markup.Contains(ErrorText, StringComparison.Ordinal);

        FindControl(cut, "字型名稱").Input("");
        FindControl(cut, "字型名稱").Blur();
        bool hasErrorAfterClear = cut.Markup.Contains(ErrorText, StringComparison.Ordinal);
        FindButton(cut, "儲存").Click();
        cut.WaitForState(() => cut.FindAll(".settings-actions .mud-alert").Count > 0);

        using (Assert.EnterMultipleScope()) {
            Assert.That(initialHasError, Is.False);
            Assert.That(hasErrorAfterClear, Is.True);
            Assert.That(cut.Find(".settings-actions .mud-alert").TextContent.Trim(), Is.EqualTo(ErrorText));
            Assert.That(navigation.Uri, Does.EndWith("/settings"));
            host.SettingsService.DidNotReceive().UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>());
        }
    }

    [TestCase("標題列底色")]
    [TestCase("標題列字色")]
    [TestCase("標籤格底色")]
    [TestCase("標籤格字色")]
    [TestCase("隔行底色")]
    [TestCase("隔行字色")]
    [TestCase("主鍵列底色")]
    [TestCase("主鍵列字色")]
    public void ExcelStyleTab_WhenColorIsInvalidAndSaveIsClicked_ShowsFieldLabelAndDoesNotSave(string label) {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);

        FindControl(cut, label).Input("red");
        FindButton(cut, "儲存").Click();
        cut.WaitForState(() => cut.FindAll(".settings-actions .mud-alert").Count > 0);

        using (Assert.EnterMultipleScope()) {
            Assert.That(cut.Find(".settings-actions .mud-alert").TextContent.Trim(), Is.EqualTo($"「{label}」請輸入 #RRGGBB 色碼，或留空。"));
            host.SettingsService.DidNotReceive().UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>());
        }
    }

    [Test]
    public void ExcelStyleTab_WhenColorIsInvalid_ShowsErrorTextAndClearsItWhenValidOrEmpty() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);
        const string ErrorText = "請輸入 #RRGGBB 色碼，或留空。";
        bool initialHasError = cut.Markup.Contains(ErrorText, StringComparison.Ordinal);

        FindControl(cut, "標題列底色").Input("red");
        bool hasErrorAfterInvalid = cut.Markup.Contains(ErrorText, StringComparison.Ordinal);
        FindControl(cut, "標題列底色").Input("#DDEBF7");
        bool hasErrorAfterValid = cut.Markup.Contains(ErrorText, StringComparison.Ordinal);
        FindControl(cut, "標題列底色").Input("");
        bool hasErrorAfterEmpty = cut.Markup.Contains(ErrorText, StringComparison.Ordinal);

        using (Assert.EnterMultipleScope()) {
            Assert.That(initialHasError, Is.False);
            Assert.That(hasErrorAfterInvalid, Is.True);
            Assert.That(hasErrorAfterValid, Is.False);
            Assert.That(hasErrorAfterEmpty, Is.False);
        }
    }

    [Test]
    public void ExcelStyleTab_WhenZebraIsNotEnabled_DisablesZebraColorFields() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);

        using (Assert.EnterMultipleScope()) {
            Assert.That(FindControl(cut, "隔行底色").HasAttribute("disabled"), Is.False);
            Assert.That(FindControl(cut, "隔行字色").HasAttribute("disabled"), Is.False);
        }

        FindControl(cut, "啟用隔行底色").Change(false);

        using (Assert.EnterMultipleScope()) {
            Assert.That(FindControl(cut, "隔行底色").HasAttribute("disabled"), Is.True);
            Assert.That(FindControl(cut, "隔行字色").HasAttribute("disabled"), Is.True);
            Assert.That(cut.Markup, Does.Contain("勾選啟用後才能設定"));
        }

        FindControl(cut, "啟用隔行底色").Change(true);

        using (Assert.EnterMultipleScope()) {
            Assert.That(FindControl(cut, "隔行底色").HasAttribute("disabled"), Is.False);
            Assert.That(FindControl(cut, "隔行字色").HasAttribute("disabled"), Is.False);
        }
    }

    [Test]
    public void ExcelStyleTab_WhenZebraIsNotEnabled_DoesNotShowErrorForInvalidZebraColors() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);
        const string ErrorText = "請輸入 #RRGGBB 色碼，或留空。";

        FindControl(cut, "隔行底色").Input("red");
        FindControl(cut, "隔行字色").Input("blue");
        bool hasErrorWhileEnabled = cut.Markup.Contains(ErrorText, StringComparison.Ordinal);
        FindControl(cut, "啟用隔行底色").Change(false);
        bool hasErrorWhileDisabled = cut.Markup.Contains(ErrorText, StringComparison.Ordinal);
        string backgroundWhileDisabled = FindControl(cut, "隔行底色").GetAttribute("value") ?? string.Empty;
        FindControl(cut, "啟用隔行底色").Change(true);
        bool hasErrorAfterReEnabled = cut.Markup.Contains(ErrorText, StringComparison.Ordinal);

        using (Assert.EnterMultipleScope()) {
            Assert.That(hasErrorWhileEnabled, Is.True);
            Assert.That(hasErrorWhileDisabled, Is.False);
            Assert.That(backgroundWhileDisabled, Is.EqualTo("red"));
            Assert.That(hasErrorAfterReEnabled, Is.True);
        }
    }

    [Test]
    public void ExcelStyleTab_WhenSaveFailsValidation_ShowsMessageInAlertAndStaysOnPage() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        const string Message = "Schema.ExcelStyle.HeaderBackgroundColor 必須是 #RRGGBB 格式的色碼，或留空表示無色：red";
        host.SettingsService.UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>())
            .Returns(Task.FromException<SchemaOptions>(new ExportValidationException(Message)));
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);
        NavigationManager navigation = cut.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("settings");

        FindButton(cut, "儲存").Click();
        cut.WaitForState(() => cut.Markup.Contains(Message, StringComparison.Ordinal));

        using (Assert.EnterMultipleScope()) {
            Assert.That(cut.Find(".settings-actions .mud-alert").TextContent, Does.Contain(Message));
            Assert.That(navigation.Uri, Does.EndWith("/settings"));
        }
    }

    [Test]
    public void Render_WhenLoaded_OrdersTabsAppearanceUpdatesAndActions() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));

        IRenderedComponent<Settings> cut = RenderLoaded(host);

        IElement actions = cut.Find(".settings-actions");
        string markup = cut.Markup;
        using (Assert.EnterMultipleScope()) {
            Assert.That(markup.IndexOf("settings-tabs", StringComparison.Ordinal),
                Is.LessThan(markup.IndexOf("mud-toggle-group", StringComparison.Ordinal)));
            Assert.That(markup.IndexOf("mud-toggle-group", StringComparison.Ordinal),
                Is.LessThan(markup.IndexOf("id=\"updates\"", StringComparison.Ordinal)));
            Assert.That(actions.NextElementSibling, Is.Null);
            Assert.That(actions.PreviousElementSibling!.Id, Is.EqualTo("updates"));
            Assert.That(
                actions.QuerySelectorAll("button").Select(x => x.TextContent.Trim()),
                Is.EqualTo(new[] { "取消", "儲存" })
            );
            Assert.That(cut.FindAll("button").Count(x => x.TextContent.Trim() is "取消" or "儲存"), Is.EqualTo(2));
        }
    }

    [Test]
    public void Render_WhenSettingsCannotBeLoaded_HasNoActionBarButShowsAppearanceAndUpdates() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        host.SettingsService.ReadAsync().Returns(Task.FromException<SchemaOptions>(new InvalidOperationException("格式無效")));

        IRenderedComponent<Settings> cut = host.Context.Render<Settings>();
        cut.WaitForState(() => cut.Markup.Contains("重新讀取", StringComparison.Ordinal));

        using (Assert.EnterMultipleScope()) {
            Assert.That(cut.FindAll(".settings-actions"), Is.Empty);
            Assert.That(cut.FindAll(".mud-toggle-item"), Has.Count.EqualTo(3));
            Assert.That(cut.FindAll("#updates"), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public void ExcelStyleTab_WhenRendered_ShowsEightColorSwatchesWithoutInlineStyle() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));

        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);

        IReadOnlyList<IElement> swatches = cut.FindAll("input[type=color]");
        using (Assert.EnterMultipleScope()) {
            Assert.That(swatches, Has.Count.EqualTo(8));
            Assert.That(swatches.Select(x => x.GetAttribute("style")), Has.All.Null);
            Assert.That(swatches.Select(x => x.GetAttribute("aria-label")), Has.Member("選擇標題列底色"));
        }
    }

    [TestCase("#1f4e79", "#1f4e79", false)]
    [TestCase("", "#ffffff", true)]
    [TestCase("red", "#ffffff", true)]
    public void ExcelStyleTab_WhenColorTextChanges_UpdatesSwatch(string text, string swatchValue, bool isEmpty) {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);

        FindControl(cut, "標題列底色").Input(text);

        IElement swatch = FindSwatch(cut, "標題列底色");
        using (Assert.EnterMultipleScope()) {
            Assert.That(swatch.GetAttribute("value"), Is.EqualTo(swatchValue));
            Assert.That(swatch.ClassList.Contains("is-empty"), Is.EqualTo(isEmpty));
        }
    }

    [Test]
    public void ExcelStyleTab_WhenSwatchIsPicked_WritesUppercaseColorToTextField() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);

        FindSwatch(cut, "標題列底色").Change("#abcdef");

        Assert.That(FindControl(cut, "標題列底色").GetAttribute("value"), Is.EqualTo("#ABCDEF"));
    }

    [Test]
    public void ExcelStyleTab_WhenDarkBlueIsApplied_SynchronizesSwatchesWithFields() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<Settings> cut = RenderExcelStyleTab(host);

        FindButton(cut, "深藍").Click();

        string[] labels = [
            "標題列底色", "標題列字色", "標籤格底色", "標籤格字色", "隔行底色", "隔行字色", "主鍵列底色", "主鍵列字色"
        ];
        using (Assert.EnterMultipleScope()) {
            foreach (string label in labels) {
                string text = FindControl(cut, label).GetAttribute("value") ?? "";
                Assert.That(
                    FindSwatch(cut, label).GetAttribute("value"),
                    Is.EqualTo(text.Length == 0 ? "#ffffff" : text.ToLowerInvariant()),
                    label
                );
            }

            Assert.That(FindSwatch(cut, "隔行底色").HasAttribute("disabled"), Is.True);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Leave_WhenThereAreUnsavedChanges_AsksOnceAndHonorsAnswer(bool leave) {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        host.Prompt.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<ConfirmOptions?>())
            .Returns(Task.FromResult(leave));
        IRenderedComponent<Settings> cut = RenderAtSettings(host, out NavigationManager navigation);
        FindControl(cut, "連線名稱").Input("Renamed");

        navigation.NavigateTo("");

        using (Assert.EnterMultipleScope()) {
            host.Prompt.Received(1).ConfirmAsync("離開設定頁？", "尚未儲存的修改會遺失。", Arg.Any<ConfirmOptions?>());
            Assert.That(navigation.Uri.EndsWith("/settings", StringComparison.Ordinal), Is.EqualTo(!leave));
            Assert.That(FindControl(cut, "連線名稱").GetAttribute("value"), Is.EqualTo("Renamed"));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Leave_WhenNavigatingAgainWhileAsking_AsksOnceAndHonorsAnswer(bool leave) {
        TaskCompletionSource<bool> pendingAnswer = new();
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        host.Prompt.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<ConfirmOptions?>())
            .Returns(_ => pendingAnswer.Task);
        IRenderedComponent<Settings> cut = RenderAtSettings(host, out NavigationManager navigation);
        FindControl(cut, "連線名稱").Input("Renamed");

        navigation.NavigateTo("");
        navigation.NavigateTo("about");
        pendingAnswer.SetResult(leave);

        using (Assert.EnterMultipleScope()) {
            host.Prompt.Received(1).ConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<ConfirmOptions?>());
            cut.WaitForAssertion(() => Assert.That(navigation.Uri, Does.EndWith(leave ? "/about" : "/settings")));
        }
    }

    [Test]
    public void Leave_AfterDiscarding_ShowsStoredContentOnNextVisit() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        host.Prompt.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<ConfirmOptions?>())
            .Returns(Task.FromResult(true));
        IRenderedComponent<Settings> cut = RenderAtSettings(host, out NavigationManager navigation);
        string original = FindControl(cut, "連線名稱").GetAttribute("value")!;
        FindControl(cut, "連線名稱").Input("Renamed");
        navigation.NavigateTo("");

        IRenderedComponent<Settings> revisited = RenderLoaded(host);

        Assert.That(FindControl(revisited, "連線名稱").GetAttribute("value"), Is.EqualTo(original));
    }

    [Test]
    public void Leave_WhileSaving_IsBlockedWithoutAsking() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        TaskCompletionSource<SchemaOptions> pendingSave = new();
        host.SettingsService.UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>()).Returns(pendingSave.Task);
        IRenderedComponent<Settings> cut = RenderAtSettings(host, out NavigationManager navigation);
        FindControl(cut, "連線名稱").Input("Renamed");
        FindButton(cut, "儲存").Click();

        navigation.NavigateTo("");

        using (Assert.EnterMultipleScope()) {
            host.Prompt.DidNotReceive().ConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<ConfirmOptions?>());
            Assert.That(navigation.Uri, Does.EndWith("/settings"));
        }
    }

    [Test]
    public async Task Leave_BeforeSettingsFinishLoading_DoesNotAskAsync() {
        SchemaOptions options = ComponentTestHost.CreateOptions(
            @"C:\Exports",
            new SchemaConnection { Name = "First", ConnectionString = "Server=a;" }
        );
        using ComponentTestHost host = new(options);
        // 上一次離開時捨棄的修改仍留在工作區，下次載入完成才會被覆蓋。
        SettingsWorkspace workspace = host.Context.Services.GetRequiredService<SettingsWorkspace>();
        await workspace.LoadAsync();
        workspace.Connections[0].Name = "Renamed";
        TaskCompletionSource<SchemaOptions> pendingRead = new();
        host.SettingsService.ReadAsync().Returns(pendingRead.Task);
        NavigationManager navigation = host.Context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("settings");
        host.Context.Render<Settings>();

        navigation.NavigateTo("");

        using (Assert.EnterMultipleScope()) {
            _ = host.Prompt.DidNotReceive().ConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<ConfirmOptions?>());
            Assert.That(navigation.Uri, Is.EqualTo(navigation.BaseUri));
        }
    }

    [TestCase("unchanged")]
    [TestCase("saved")]
    [TestCase("cancelled")]
    [TestCase("selection")]
    [TestCase("fragment")]
    public void Leave_WhenNothingWouldBeLost_DoesNotAsk(string scenario) {
        SchemaOptions options = ComponentTestHost.CreateOptions(
            @"C:\Exports",
            new SchemaConnection { Name = "First", ConnectionString = "Server=a;" },
            new SchemaConnection { Name = "Second", ConnectionString = "Server=b;" }
        );
        using ComponentTestHost host = new(options);
        IRenderedComponent<Settings> cut = RenderAtSettings(host, out NavigationManager navigation);

        switch (scenario) {
            case "saved":
                FindControl(cut, "連線名稱").Input("Renamed");
                FindButton(cut, "儲存").Click();
                break;
            case "cancelled":
                FindControl(cut, "連線名稱").Input("Renamed");
                FindButton(cut, "取消").Click();
                break;
            case "selection":
                cut.FindAll(".list-box .mud-list-item")[1].Click();
                navigation.NavigateTo("");
                break;
            case "fragment":
                FindControl(cut, "連線名稱").Input("Renamed");
                navigation.NavigateTo("settings#updates");
                break;
            default:
                navigation.NavigateTo("");
                break;
        }

        using (Assert.EnterMultipleScope()) {
            host.Prompt.DidNotReceive().ConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<ConfirmOptions?>());
            Assert.That(
                navigation.Uri,
                Does.EndWith(scenario == "fragment" ? "settings#updates" : navigation.BaseUri)
            );
        }
    }

    [Test]
    public void SelectTheme_InTitleBarMenu_IsReflectedOnSettingsPage() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<MudPopoverProvider> popover = host.Context.Render<MudPopoverProvider>();
        IRenderedComponent<ThemeModeMenu> menu = host.Context.Render<ThemeModeMenu>();
        IRenderedComponent<Settings> cut = RenderLoaded(host);

        menu.Find("button").Click();
        popover.WaitForState(() => popover.FindAll("[role=menuitemradio]").Count == 3);
        popover.FindAll("[role=menuitemradio]").Single(x => x.TextContent.Trim() == "深色").Click();

        cut.WaitForState(() => FindThemeOption(cut, "深色").ClassList.Contains("mud-toggle-item-selected"));
        Assert.That(host.ThemeService.Mode, Is.EqualTo(ThemeMode.Dark));
    }

    [Test]
    public void UpdateCard_WhenAutoCheckIsTurnedOffAndManualIsChosen_WritesUpdatePreference() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IRenderedComponent<Settings> cut = RenderLoaded(host);

        FindControl(cut.Find("#updates"), "input[type=checkbox]").Change(false);
        cut.FindAll("#updates input[type=radio]")[1].Click();
        cut.WaitForState(() => ReadSavedPreference(host.UpdatePreferenceFilePath).Contains("Manual", StringComparison.Ordinal));

        Assert.That(File.ReadAllText(host.UpdatePreferenceFilePath), Does.Contain("\"AutoCheckEnabled\": false"));
    }

    [Test]
    public void UpdateCard_WhenSettingsCannotBeLoaded_IsStillShown() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        host.SettingsService.ReadAsync().Returns(Task.FromException<SchemaOptions>(new InvalidOperationException("格式無效")));

        IRenderedComponent<Settings> cut = host.Context.Render<Settings>();
        cut.WaitForState(() => cut.Markup.Contains("重新讀取", StringComparison.Ordinal));

        Assert.That(cut.FindAll("#updates input[type=checkbox]"), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task UpdateCard_WhenExportIsRunning_DisablesApplyWithReasonAsync() {
        using ComponentTestHost host = new(ComponentTestHost.CreateOptions(@"C:\Exports"));
        IUpdateService service = await host.PrepareReadyUpdateAsync();
        IRenderedComponent<Settings> cut = RenderLoaded(host);
        IBusyCoordinator coordinator = host.Context.Services.GetRequiredService<IBusyCoordinator>();
        bool disabledWhileIdle = FindApplyButton(cut).HasAttribute("disabled");

        bool disabledWhileBusy;
        string? reason;
        await using (await coordinator.BeginOperationAsync(new BusyOperationOptions { Key = "export" })) {
            cut.WaitForState(() => FindApplyButton(cut).HasAttribute("disabled"));
            disabledWhileBusy = FindApplyButton(cut).HasAttribute("disabled");
            reason = service.GetApplyAvailability().Reason;
            Assert.That(cut.Find("#updates").TextContent, Does.Contain("匯出進行中，請完成後再更新。"));
        }

        using (Assert.EnterMultipleScope()) {
            Assert.That(disabledWhileIdle, Is.False);
            Assert.That(disabledWhileBusy, Is.True);
            Assert.That(reason, Is.EqualTo("匯出進行中，請完成後再更新。"));
            Assert.That(cut.Find("#updates").TextContent, Does.Contain("尚未儲存的設定會遺失，請先儲存。"));
        }
    }

    // 偏好檔以暫存檔置換寫入，置換當下讀取會失敗，視為尚未寫完。
    private static string ReadSavedPreference(string path) {
        try {
            return File.ReadAllText(path);
        } catch (IOException) {
            return "";
        }
    }

    private static IElement FindControl(IElement container, string selector) {
        return container.QuerySelector(selector) ?? throw new AssertionException($"找不到 {selector}。");
    }

    private static IElement FindSwatch(IRenderedComponent<Settings> cut, string label) {
        return cut.Find($"input[type=color][aria-label='選擇{label}']");
    }

    // 離開確認以目前網址判斷是否離開本頁，因此先導覽到設定頁。
    private static IRenderedComponent<Settings> RenderAtSettings(ComponentTestHost host, out NavigationManager navigation) {
        navigation = host.Context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("settings");

        return RenderLoaded(host);
    }

    private static IElement FindApplyButton(IRenderedComponent<Settings> cut) {
        return cut.FindAll("#updates .dk-action-row button").Single();
    }

    private static IRenderedComponent<Settings> RenderExcelStyleTab(ComponentTestHost host) {
        IRenderedComponent<Settings> cut = RenderLoaded(host);
        cut.FindAll(".mud-tab").Single(x => x.TextContent.Contains("Excel 樣式", StringComparison.Ordinal)).Click();
        cut.WaitForState(() => cut.Markup.Contains("標題列底色", StringComparison.Ordinal));

        return cut;
    }

    private static void OpenFontNameList(IRenderedComponent<Settings> cut, IRenderedComponent<MudPopoverProvider> popover) {
        FindControl(cut, "字型名稱").Focus();
        popover.WaitForState(() => popover.FindAll(".mud-list-item").Count > 0);
    }

    private static IElement FindButton(IRenderedComponent<Settings> cut, string text) {
        return cut.FindAll("button").Single(x => x.TextContent.Trim() == text);
    }

    private static IElement FindControl(IRenderedComponent<Settings> cut, string label) {
        // 文字欄位與數字欄位以 label 的 for 屬性對應 input；核取方塊的 input 包在 label 內。
        IElement? textLabel = cut.FindAll("label.mud-input-label")
            .FirstOrDefault(x => x.TextContent.Trim() == label);
        if (textLabel is not null) {
            return cut.Find("#" + textLabel.GetAttribute("for"));
        }

        IElement checkboxLabel = cut.FindAll("label")
            .First(x => x.QuerySelector("input[type=checkbox]") is not null
                && x.TextContent.Trim().StartsWith(label, StringComparison.Ordinal));

        return checkboxLabel.QuerySelector("input[type=checkbox]")!;
    }

    // bUnit 的 WaitForAssertion 會重試失敗的斷言，但 NUnit 4 會記錄每次失敗，因此改以 WaitForState 等待載入完成後再斷言。
    private static IRenderedComponent<Settings> RenderLoaded(ComponentTestHost host) {
        IRenderedComponent<Settings> cut = host.Context.Render<Settings>();
        cut.WaitForState(() => cut.Markup.Contains("加密儲存", StringComparison.Ordinal));
        return cut;
    }

    private static IElement FindEncryptionCheckbox(IRenderedComponent<Settings> cut) {
        IElement label = cut.FindAll("label").Single(x => x.TextContent.Contains("加密儲存", StringComparison.Ordinal));
        return label.QuerySelector("input[type=checkbox]")
            ?? throw new AssertionException("找不到加密儲存的核取方塊。");
    }

    private static IElement FindThemeOption(IRenderedComponent<IComponent> cut, string label) {
        return cut.FindAll(".mud-toggle-item").Single(x => x.TextContent.Trim() == label);
    }
}
