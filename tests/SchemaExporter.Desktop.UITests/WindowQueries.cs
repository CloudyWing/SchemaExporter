using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;

namespace CloudyWing.SchemaExporter.Desktop.UITests;

/// <summary>
/// 套件工作階段沒有提供的等待與查詢。只使用 UI Automation，不送出實體滑鼠或鍵盤輸入。
/// </summary>
internal static class WindowQueries {
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    public static AutomationElement WaitForName(this AutomationElement root, string name, TimeSpan? timeout = null) {
        AutomationElement? element = Retry.WhileNull(
            () => root.FindFirstDescendant(x => x.ByName(name)),
            timeout ?? DefaultTimeout,
            PollInterval,
            ignoreException: true
        ).Result;

        return element ?? throw new AssertionException($"找不到名稱為「{name}」的元素。");
    }

    public static Button WaitForEnabledButton(this AutomationElement root, string name, TimeSpan? timeout = null) {
        AutomationElement? element = Retry.WhileNull(
            () => root
                .FindAllDescendants(x => x.ByControlType(ControlType.Button))
                .FirstOrDefault(x => x.Name.Contains(name, StringComparison.Ordinal) && x.IsEnabled),
            timeout ?? DefaultTimeout,
            PollInterval,
            ignoreException: true
        ).Result;

        return element?.AsButton() ?? throw new AssertionException($"找不到可按下的按鈕「{name}」。");
    }

    public static void WaitUntil(Func<bool> condition, string message, TimeSpan? timeout = null) {
        bool succeeded = Retry.WhileFalse(condition, timeout ?? DefaultTimeout, PollInterval, ignoreException: true).Success;
        Assert.That(succeeded, Is.True, message);
    }

    public static string CollectNames(this AutomationElement root) {
        return string.Join(" ", root.FindAllDescendants().Select(x => x.Properties.Name.ValueOrDefault));
    }
}
