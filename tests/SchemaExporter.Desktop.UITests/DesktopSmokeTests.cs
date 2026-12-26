using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using CloudyWing.DesktopKit.Testing.Desktop;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;

namespace CloudyWing.SchemaExporter.Desktop.UITests;

/// <summary>
/// 以 FlaUI 驗證 Desktop 的啟動、引數、主題、舊資料轉換、原生對話框、單一執行個體、視窗位置、更新卡片與匯出中關閉、設定頁離開確認與關於頁。
/// </summary>
/// <remarks>
/// 需要 Windows 桌面 session 與 WebView2 Runtime，預設不執行，以
/// <c>dotnet test --filter "TestCategory=DesktopUi"</c> 指定執行。
/// </remarks>
[TestFixture]
[Explicit("需要 Windows 桌面 session，請以 TestCategory=DesktopUi 指定執行。")]
[Category(DesktopUiCategories.DesktopUi)]
[NonParallelizable]
[Platform(Include = "Win")]
public sealed class DesktopSmokeTests {
    private const string WindowTitle = "資料庫結構匯出工具";
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ClickDeliveryTimeout = TimeSpan.FromSeconds(3);

    private DesktopTestEnvironment? environment;

    private DesktopTestEnvironment Sandbox => environment ?? throw new InvalidOperationException("測試環境尚未建立。");

    [SetUp]
    public void SetUp() {
        environment = DesktopTestEnvironment.Create();
    }

    [TearDown]
    public void TearDown() {
        if (environment is null) {
            return;
        }

        try {
            if (TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed) {
                // 只記錄受測處理序視窗的元素名稱，不截圖，避免拍到使用者的其他視窗。
                TestContext.Out.WriteLine(environment.DescribeWindows());
                string logDirectory = Path.Combine(environment.DataDirectory, "logs");
                if (Directory.Exists(logDirectory)) {
                    TestContext.Out.WriteLine(ReadLogs().Replace(DesktopTestEnvironment.Password, "***"));
                }
            }
        } finally {
            environment.Dispose();
            environment = null;
        }
    }

    [Test]
    public void Launch_WithoutArguments_ShowsExportPageInsideWebView() {
        DesktopAppSession session = Sandbox.Launch();

        using (Assert.EnterMultipleScope()) {
            Assert.That(session.MainWindow.Title, Is.EqualTo(WindowTitle));
            Assert.That(session.MainWindow.WaitForName("匯出 Schema"), Is.Not.Null);
            Assert.That(session.MainWindow.WaitForEnabledButton("開始匯出"), Is.Not.Null);
        }

        Assert.That(Sandbox.Close(session), Is.True);
        using (Assert.EnterMultipleScope()) {
            Assert.That(Sandbox.ConfigFile, Does.Exist);
            Assert.That(Path.Combine(Sandbox.DataDirectory, "window.json"), Does.Exist);
            Assert.That(Path.Combine(Sandbox.DataDirectory, "logs"), Does.Exist);
            Assert.That(Path.Combine(Sandbox.DataDirectory, "webview2"), Does.Exist);
        }
    }

    [TestCase("export", "--connection", "Unreachable")]
    [TestCase("--start-minimized", "--unknown")]
    public void Launch_WithUnknownArgument_ExitsWithCodeOneWithoutWindow(params string[] arguments) {
        Process process = Sandbox.Start(arguments);
        bool hadWindow = false;
        Stopwatch elapsed = Stopwatch.StartNew();

        while (!process.WaitForExit(TimeSpan.FromMilliseconds(100)) && elapsed.Elapsed < ExitTimeout) {
            process.Refresh();
            hadWindow |= process.MainWindowHandle != IntPtr.Zero;
        }

        using (Assert.EnterMultipleScope()) {
            Assert.That(process.HasExited, Is.True, "帶不認得的引數啟動時應直接結束。");
            Assert.That(process.HasExited ? process.ExitCode : -1, Is.EqualTo(1));
            Assert.That(hadWindow, Is.False);
        }
    }

    [TestCase("--desktopkit-restart-after=")]
    [TestCase("--desktopkit-restart-trigger=exception")]
    public void Launch_WithAllowedArgument_KeepsRunning(string argument) {
        if (argument.EndsWith("after=", StringComparison.Ordinal)) {
            argument += Sandbox.CreateExitedProcessId();
        }

        DesktopAppSession session = Sandbox.Launch(argument);

        Assert.That(session.HasExited, Is.False);
    }

    // 視窗最小化時 WebView 不繪製畫面，啟動完成標記要到還原後才寫出，因此直接啟動處理序並觀察視窗。
    [Test]
    public void Launch_Minimized_KeepsRunningAndShowsPageAfterRestore() {
        Process process = Sandbox.Start("--start-minimized");
        using UIA3Automation automation = new();
        AutomationElement? element = null;
        WindowQueries.WaitUntil(
            () => {
                element = automation.GetDesktop().FindFirstChild(x => x.ByProcessId(process.Id).And(x.ByName(WindowTitle)));
                return element is not null;
            },
            "應出現主視窗。"
        );
        Window window = element!.AsWindow();

        Assert.That(window.Patterns.Window.Pattern.WindowVisualState.Value, Is.EqualTo(WindowVisualState.Minimized));
        Assert.That(process.HasExited, Is.False);

        window.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Normal);
        Assert.That(window.WaitForName("匯出 Schema"), Is.Not.Null);
        window.Close();
        Assert.That(process.WaitForExit(ExitTimeout), Is.True);
    }

    [Test]
    public async Task SettingsTheme_WhenDarkIsSelected_PersistsAcrossRestartAsync() {
        int port = GetFreePort();
        DesktopAppSession session = Sandbox.LaunchWithRemoteDebugging(port);
        session.MainWindow.WaitForEnabledButton("開始匯出");

        await OpenSettingsAsync(session, port);
        await InvokeDeliveringClickAsync(port, "深色", () => ToggleByName(session, "深色"));
        string themePath = Path.Combine(Sandbox.DataDirectory, "theme.json");
        WindowQueries.WaitUntil(() => ReadThemeMode(themePath) == "Dark", "theme.json 應記錄 Dark。");
        Assert.That(Sandbox.Close(session), Is.True);

        int restartedPort = GetFreePort();
        DesktopAppSession restarted = Sandbox.LaunchWithRemoteDebugging(restartedPort);
        restarted.MainWindow.WaitForEnabledButton("開始匯出");
        await OpenSettingsAsync(restarted, restartedPort);

        // 切換按鈕的文字永遠顯示，選取狀態只能從網頁讀取。
        restarted.MainWindow.WaitForName("深色");
        JsonNode? selected = await WebViewNavigator.EvaluateAsync(
            restartedPort,
            "document.querySelector('.mud-toggle-item-selected')?.textContent.trim()"
        );
        Assert.That(selected?.GetValue<string>(), Is.EqualTo("深色"), "重新啟動後應選取「深色」。");
        Assert.That(Sandbox.Close(restarted), Is.True);
        using (Assert.EnterMultipleScope()) {
            foreach (string file in new[] { "appsettings.json", "theme.json", "window.json" }) {
                Assert.That(Path.Combine(Sandbox.DataDirectory, file), Does.Exist);
            }

            Assert.That(Path.Combine(Sandbox.DataDirectory, "logs"), Does.Exist);
            Assert.That(Path.Combine(Sandbox.DataDirectory, "webview2"), Does.Exist);
        }
    }

    [Test]
    public async Task LeaveSettings_WithUnsavedChanges_AsksBeforeLeavingAsync() {
        int port = GetFreePort();
        DesktopAppSession session = Sandbox.LaunchWithRemoteDebugging(port);
        session.MainWindow.WaitForEnabledButton("開始匯出");
        await OpenSettingsAsync(session, port);
        session.WaitForElement("連線名稱", ControlType.Edit).Patterns.Value.Pattern.SetValue("Renamed");

        await OpenExportAsync(session, port);
        session.MainWindow.WaitForName("尚未儲存的修改會遺失。");
        session.MainWindow.WaitForEnabledButton("留在設定頁").Invoke();
        WindowQueries.WaitUntil(
            () => session.MainWindow.FindFirstDescendant(x => x.ByName("留在設定頁")) is null,
            "確認對話框應已關閉。"
        );
        Assert.That(
            session.WaitForElement("連線名稱", ControlType.Edit).Patterns.Value.Pattern.Value.Value,
            Is.EqualTo("Renamed")
        );

        await OpenExportAsync(session, port);
        session.MainWindow.WaitForEnabledButton("離開").Invoke();

        Assert.That(session.MainWindow.WaitForEnabledButton("開始匯出"), Is.Not.Null);
    }

    [Test]
    public void Launch_WithOnlyLegacyThemeFile_CreatesThemeFileAndKeepsLegacyFile() {
        string legacyPath = Path.Combine(Sandbox.DataDirectory, "desktop.json");
        File.WriteAllText(legacyPath, """{ "ThemeMode": "Dark" }""");
        byte[] before = SHA256.HashData(File.ReadAllBytes(legacyPath));

        DesktopAppSession session = Sandbox.Launch();

        using (Assert.EnterMultipleScope()) {
            Assert.That(ReadThemeMode(Path.Combine(Sandbox.DataDirectory, "theme.json")), Is.EqualTo("Dark"));
            Assert.That(SHA256.HashData(File.ReadAllBytes(legacyPath)), Is.EqualTo(before));
            Assert.That(session.HasExited, Is.False);
        }
    }

    [Test]
    public void Launch_WithCorruptLegacyThemeFile_OpensAndLogsOneWarning() {
        File.WriteAllText(Path.Combine(Sandbox.DataDirectory, "desktop.json"), "{ not json");

        DesktopAppSession session = Sandbox.Launch();
        session.MainWindow.WaitForName("匯出 Schema");
        Assert.That(Sandbox.Close(session), Is.True);

        int warnings = ReadLogs().Split('\n').Count(x => x.Contains("舊版資料轉換", StringComparison.Ordinal));
        Assert.That(warnings, Is.EqualTo(1));
    }

    [Test]
    public void Launch_WithCorruptUserConfig_ShowsReasonAndExitsWithCodeOne() {
        File.WriteAllText(Sandbox.ConfigFile, "{");

        Process process = Sandbox.Start();
        using UIA3Automation automation = new();
        AutomationElement? dialog = null;
        WindowQueries.WaitUntil(
            () => {
                dialog = automation.GetDesktop().FindFirstChild(x => x.ByProcessId(process.Id));
                return dialog?.Name == "啟動失敗";
            },
            "應顯示啟動失敗對話框。"
        );
        string message = string.Concat(dialog!.FindAllDescendants(x => x.ByControlType(ControlType.Text)).Select(x => x.Name));
        dialog.WaitForEnabledButton("確定").Invoke();

        using (Assert.EnterMultipleScope()) {
            Assert.That(message, Does.StartWith("應用程式啟動失敗："));
            Assert.That(message.Length, Is.GreaterThan("應用程式啟動失敗：".Length));
            Assert.That(process.WaitForExit(ExitTimeout), Is.True);
            Assert.That(process.HasExited ? process.ExitCode : -1, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task BrowseOutputFolder_WhenDialogIsCanceled_KeepsOutputPathAsync() {
        int port = GetFreePort();
        DesktopAppSession session = Sandbox.LaunchWithRemoteDebugging(port);
        session.MainWindow.WaitForEnabledButton("開始匯出");
        string before = ReadOutputPath(session);

        await InvokeButtonDeliveringClickAsync(session, port, "瀏覽");
        WindowQueries.WaitUntil(() => session.MainWindow.ModalWindows.Length > 0, "資料夾選擇對話框應出現。");
        Window dialog = session.MainWindow.ModalWindows[0];
        Assert.That(dialog.Title, Does.Contain("選擇匯出資料夾"));
        // 以 UI Automation 關閉對話框等同取消。
        dialog.Close();
        WindowQueries.WaitUntil(() => session.MainWindow.ModalWindows.Length == 0, "資料夾選擇對話框應已關閉。");

        using (Assert.EnterMultipleScope()) {
            Assert.That(ReadOutputPath(session), Is.EqualTo(before));
            Assert.That(session.MainWindow.WaitForEnabledButton("開始匯出"), Is.Not.Null);
        }
    }

    [Test]
    public async Task StartExport_WhenConnectionFails_ShowsRedactedDialogAndRecovers() {
        int port = GetFreePort();
        DesktopAppSession session = Sandbox.LaunchWithRemoteDebugging(port);

        await InvokeButtonDeliveringClickAsync(session, port, "開始匯出");
        session.MainWindow.WaitForName("連線錯誤");
        session.MainWindow.WaitForEnabledButton("確定", TimeSpan.FromSeconds(60));
        IReadOnlyList<string> dialogTexts = session.GetDialogTexts("連線錯誤");
        string names = session.MainWindow.CollectNames();

        using (Assert.EnterMultipleScope()) {
            Assert.That(dialogTexts, Is.Not.Empty);
            Assert.That(names, Does.Not.Contain(DesktopTestEnvironment.Password));
        }

        session.MainWindow.WaitForEnabledButton("確定").Invoke();
        WindowQueries.WaitUntil(
            () => session.MainWindow.FindFirstDescendant(x => x.ByName("確定")) is null,
            "錯誤對話框應已關閉。"
        );
        session.MainWindow.WaitForEnabledButton("開始匯出");
        Assert.That(Sandbox.Close(session), Is.True);
        Assert.That(ReadLogs(), Does.Not.Contain(DesktopTestEnvironment.Password));
    }

    [Test]
    public void Launch_WhenInstanceIsRunning_SecondProcessExitsWithCodeZero() {
        DesktopAppSession session = Sandbox.Launch();

        Process second = Sandbox.Start();

        using (Assert.EnterMultipleScope()) {
            Assert.That(second.WaitForExit(ExitTimeout), Is.True);
            Assert.That(second.HasExited ? second.ExitCode : -1, Is.EqualTo(0));
            Assert.That(session.HasExited, Is.False);
            Assert.That(
                session.Automation.GetDesktop().FindAllChildren(x => x.ByProcessId(session.ProcessId).And(x.ByName(WindowTitle))),
                Has.Length.EqualTo(1)
            );
        }
    }

    [Test]
    public void Restart_AfterWindowIsMovedAndResized_RestoresPlacement() {
        DesktopAppSession session = Sandbox.Launch();
        session.MainWindow.WaitForName("匯出 Schema");
        System.Drawing.Rectangle initial = session.MainWindow.BoundingRectangle;
        session.MainWindow.Patterns.Transform.Pattern.Resize(initial.Width - 40, initial.Height - 30);
        session.MainWindow.Patterns.Transform.Pattern.Move(initial.X + 60, initial.Y + 40);
        WindowQueries.WaitUntil(() => session.MainWindow.BoundingRectangle != initial, "視窗位置或大小應改變。");
        System.Drawing.Rectangle expected = session.MainWindow.BoundingRectangle;
        Assert.That(Sandbox.Close(session), Is.True);

        DesktopAppSession restarted = Sandbox.Launch();
        restarted.MainWindow.WaitForName("匯出 Schema");
        System.Drawing.Rectangle actual = restarted.MainWindow.BoundingRectangle;

        using (Assert.EnterMultipleScope()) {
            Assert.That(actual.X, Is.EqualTo(expected.X).Within(2));
            Assert.That(actual.Y, Is.EqualTo(expected.Y).Within(2));
            Assert.That(actual.Width, Is.EqualTo(expected.Width).Within(2));
            Assert.That(actual.Height, Is.EqualTo(expected.Height).Within(2));
        }
    }

    [Test]
    public async Task UpdateCard_WhenNavigatedByFragment_IsVisibleAndPersistsPreferenceAsync() {
        int port = GetFreePort();
        DesktopAppSession session = Sandbox.LaunchWithRemoteDebugging(port);
        session.MainWindow.WaitForEnabledButton("開始匯出");

        await WebViewNavigator.NavigateAsync(port, "settings#updates");

        // 開關與它的標籤同名，取支援切換的那一個。
        AutomationElement? toggle = null;
        WindowQueries.WaitUntil(
            () => {
                toggle = session.MainWindow
                    .FindAllDescendants(x => x.ByName("自動檢查更新"))
                    .FirstOrDefault(x => x.Patterns.Toggle.IsSupported);
                return toggle is not null;
            },
            "應出現「自動檢查更新」開關。"
        );
        WindowQueries.WaitUntil(() => !toggle!.IsOffscreen, "「自動檢查更新」應位於可視範圍。", TimeSpan.FromSeconds(10));
        toggle!.Patterns.Toggle.Pattern.Toggle();
        string preferencePath = Path.Combine(Sandbox.DataDirectory, "updates.json");
        WindowQueries.WaitUntil(
            () => File.Exists(preferencePath)
                && JsonNode.Parse(File.ReadAllText(preferencePath))?["AutoCheckEnabled"]?.GetValue<bool>() == false,
            "updates.json 應記錄停用自動檢查。"
        );
    }

    [Test]
    public async Task About_WhenOpenedFromNavigation_ShowsDiagnosticActionsAsync() {
        int port = GetFreePort();
        DesktopAppSession session = Sandbox.LaunchWithRemoteDebugging(port);
        session.MainWindow.WaitForEnabledButton("開始匯出");

        await OpenAboutAsync(session, port);

        using (Assert.EnterMultipleScope()) {
            Assert.That(session.MainWindow.WaitForEnabledButton("複製診斷資訊"), Is.Not.Null);
            Assert.That(session.MainWindow.WaitForName("開啟記錄資料夾"), Is.Not.Null);
            Assert.That(session.MainWindow.WaitForName("開啟資料資料夾"), Is.Not.Null);
        }
    }

    [Test]
    public async Task About_WhileExporting_CanBeOpenedAsync() {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        Sandbox.WriteUserConfig(((IPEndPoint)listener.LocalEndpoint).Port, connectTimeoutSeconds: 120);
        int port = GetFreePort();
        DesktopAppSession session = Sandbox.LaunchWithRemoteDebugging(port);
        session.WaitForElement("設定", ControlType.Hyperlink);
        await InvokeButtonDeliveringClickAsync(session, port, "開始匯出");
        WindowQueries.WaitUntil(listener.Pending, "匯出應連到測試監聽器。");
        using TcpClient client = listener.AcceptTcpClient();

        await OpenAboutAsync(session, port);

        Assert.That(session.MainWindow.WaitForEnabledButton("複製診斷資訊"), Is.Not.Null);
        Assert.That(Sandbox.Close(session), Is.True);
    }

    [Test]
    public async Task Close_WhileExporting_CancelsAndExitsAsync() {
        // 接受連線但不回應，讓匯出停在連線階段。
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        Sandbox.WriteUserConfig(((IPEndPoint)listener.LocalEndpoint).Port, connectTimeoutSeconds: 120);
        int port = GetFreePort();
        DesktopAppSession session = Sandbox.LaunchWithRemoteDebugging(port);
        session.WaitForElement("設定", ControlType.Hyperlink);
        await InvokeButtonDeliveringClickAsync(session, port, "開始匯出");
        WindowQueries.WaitUntil(listener.Pending, "匯出應連到測試監聽器。");
        using TcpClient client = listener.AcceptTcpClient();

        WindowQueries.WaitUntil(
            () => session.MainWindow.FindFirstDescendant(
                x => x.ByName("設定").And(x.ByControlType(ControlType.Hyperlink))
            ) is not { IsEnabled: true },
            "匯出中「設定」導覽應停用。"
        );
        session.MainWindow.WaitForName("設定");
        session.MainWindow.Close();
        bool exited = FlaUI.Core.Tools.Retry.WhileFalse(
            () => session.HasExited,
            TimeSpan.FromSeconds(40),
            TimeSpan.FromMilliseconds(250)
        ).Success;

        Assert.That(exited, Is.True, "匯出中關閉視窗後，程序應在時限內結束。");
    }

    // 啟動後不到一秒時，UI Automation 的 Invoke 偶爾沒有送進網頁（網頁收不到任何 click 事件）。此時畫面已穩定、
    // 按鈕已可按下，沒有可等待的就緒條件，因此只在確認網頁沒收到 click 時重送一次。網頁收到後沒有反應仍視為失敗。
    private static async Task InvokeDeliveringClickAsync(int port, string targetName, Action invoke) {
        await WebViewNavigator.EvaluateAsync(
            port,
            "window.receivedClicks = 0; document.addEventListener('click', () => window.receivedClicks++, true)"
        );
        invoke();

        Stopwatch wait = Stopwatch.StartNew();
        while (wait.Elapsed < ClickDeliveryTimeout) {
            if ((await WebViewNavigator.EvaluateAsync(port, "window.receivedClicks"))!.GetValue<int>() > 0) {
                return;
            }

            await Task.Delay(100);
        }

        TestContext.Out.WriteLine($"網頁沒有收到「{targetName}」的 click，重送一次。");
        invoke();
    }

    private static Task InvokeButtonDeliveringClickAsync(DesktopAppSession session, int port, string buttonName) {
        return InvokeDeliveringClickAsync(
            port, buttonName, () => session.MainWindow.WaitForEnabledButton(buttonName).Invoke()
        );
    }

    private static Task OpenSettingsAsync(DesktopAppSession session, int port) {
        return InvokeDeliveringClickAsync(
            port, "設定", () => session.WaitForElement("設定", ControlType.Hyperlink).Patterns.Invoke.Pattern.Invoke()
        );
    }

    private static Task OpenExportAsync(DesktopAppSession session, int port) {
        return InvokeDeliveringClickAsync(
            port, "匯出", () => session.WaitForElement("匯出", ControlType.Hyperlink).Patterns.Invoke.Pattern.Invoke()
        );
    }

    private static Task OpenAboutAsync(DesktopAppSession session, int port) {
        return InvokeDeliveringClickAsync(
            port, "關於", () => session.WaitForElement("關於", ControlType.Hyperlink).Patterns.Invoke.Pattern.Invoke()
        );
    }

    // 外觀區的切換按鈕在 UI Automation 中是支援 Toggle 模式的 CheckBox，不是 Button。
    private static void ToggleByName(DesktopAppSession session, string name) {
        AutomationElement? item = null;
        WindowQueries.WaitUntil(
            () => {
                item = session.MainWindow
                    .FindAllDescendants(x => x.ByName(name))
                    .FirstOrDefault(x => x.Patterns.Toggle.IsSupported);
                return item is not null;
            },
            $"應出現「{name}」切換按鈕。"
        );
        item!.Patterns.Toggle.Pattern.Toggle();
    }

    private static string ReadOutputPath(DesktopAppSession session) {
        return session.WaitForElement("輸出資料夾", ControlType.Edit).Patterns.Value.Pattern.Value.Value;
    }

    private static string? ReadThemeMode(string path) {
        return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path))?["Mode"]?.GetValue<string>() : null;
    }

    private static int GetFreePort() {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private string ReadLogs() {
        string[] files = Directory.GetFiles(Path.Combine(Sandbox.DataDirectory, "logs"));
        Assert.That(files, Is.Not.Empty);
        return string.Concat(files.Select(path => {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using StreamReader reader = new(stream);
            return reader.ReadToEnd();
        }));
    }
}
