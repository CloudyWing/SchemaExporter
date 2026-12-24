using System.Windows;
using CloudyWing.DesktopKit.Core;
using CloudyWing.DesktopKit.Hosting;
using CloudyWing.SchemaExporter.Desktop.Hosting;

namespace CloudyWing.SchemaExporter.Desktop;

/// <summary>
/// Desktop 的進入點；啟動流程與主視窗生命週期由 DesktopKit 處理。
/// </summary>
public partial class App : Application {
    /// <summary>
    /// 初始化 <see cref="App"/> 類別的新執行個體，並掛上 DesktopKit 的啟動流程。
    /// </summary>
    public App() {
        // 安裝與更新的掛勾必須在任何 UI 初始化之前處理，Attach 會在這裡執行。
        DesktopApp.Attach(
            this,
            DesktopAppOptionsFactory.Create(Environment.GetEnvironmentVariable(DesktopKitEnvironmentVariables.UserDataDirectory))
        );
    }

    protected override void OnStartup(StartupEventArgs e) {
        // CLI 已移至 tools\CloudyWing.SchemaExporter.Cli.exe。帶不認得的引數啟動時不開視窗，
        // 避免舊版 Agent Skill 或排程呼叫時開出沒人操作的桌面視窗而卡住流程。
        // 不呼叫 base.OnStartup，Startup 事件不觸發，啟動流程因此不執行。
        if (!StartupArguments.AreSupported(e.Args)) {
            Shutdown(1);
            return;
        }

        base.OnStartup(e);
    }
}
