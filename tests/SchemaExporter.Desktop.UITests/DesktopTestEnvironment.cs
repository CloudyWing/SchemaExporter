using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using CloudyWing.DesktopKit.Core;
using CloudyWing.DesktopKit.Testing.Desktop;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;

namespace CloudyWing.SchemaExporter.Desktop.UITests;

/// <summary>
/// 單一測試的隔離環境：自有的暫存根目錄、設定檔、環境變數與啟動過的處理序。
/// </summary>
/// <remarks>
/// 受測程式只能經由本類別啟動，兩個導向用的環境變數只在這裡產生。結束時只處理本類別啟動的處理序與其子處理序。
/// </remarks>
internal sealed class DesktopTestEnvironment : IDisposable {
    /// <summary>
    /// 測試用連線字串中的密碼，用於斷言畫面與記錄檔沒有外洩。
    /// </summary>
    public const string Password = "UiTestSecret";

    private const string LocalAppDataVariable = "LOCALAPPDATA";
    private const string BrowserArgumentsVariable = "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS";
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(10);

    private readonly List<DesktopAppSession> sessions = [];
    private readonly List<Process> processes = [];
    private readonly List<Process> exitedProcesses = [];

    private DesktopTestEnvironment(string rootDirectory) {
        RootDirectory = rootDirectory;
        DataDirectory = Path.Combine(rootDirectory, "SchemaExporter");
        ExportDirectory = Path.Combine(rootDirectory, "exports");
    }

    public string RootDirectory { get; }

    public string DataDirectory { get; }

    public string ExportDirectory { get; }

    public string ConfigFile => Path.Combine(DataDirectory, "appsettings.json");

    /// <summary>
    /// 列出本測試啟動且仍在執行的處理序其頂層視窗與元素名稱，供失敗時查因。
    /// </summary>
    public string DescribeWindows() {
        using UIA3Automation automation = new();
        StringBuilder result = new();
        foreach (Process process in processes) {
            try {
                if (process.HasExited) {
                    continue;
                }

                foreach (AutomationElement window in automation.GetDesktop().FindAllChildren(x => x.ByProcessId(process.Id))) {
                    result.AppendLine($"[{process.Id}] {window.Properties.Name.ValueOrDefault}");
                    result.AppendLine(window.CollectNames());
                }
            } catch (Exception ex) {
                result.AppendLine($"[{process.Id}] 無法讀取視窗：{ex.Message}");
            }
        }

        return result.Replace(Password, "***").ToString();
    }

    /// <summary>
    /// 建立暫存根目錄並寫入設定檔；連線指向本機第 1 埠，會立即失敗，不需要資料庫。
    /// </summary>
    public static DesktopTestEnvironment Create() {
        return Create(Path.GetTempPath(), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
    }

    /// <summary>
    /// 以指定的暫存目錄與受保護位置建立測試環境，供隔離測試確認檢查失敗時沒有寫入任何內容。
    /// </summary>
    internal static DesktopTestEnvironment Create(
        string temporaryDirectory,
        string realLocalAppData,
        string defaultExportDirectory = DesktopTestIsolation.DefaultExportDirectory
    ) {
        string rootDirectory = Path.Combine(temporaryDirectory, DesktopTestIsolation.TemporaryRootName, Guid.NewGuid().ToString("N"));
        DesktopTestEnvironment environment = new(rootDirectory);
        // 檢查通過後才建立目錄與寫檔。
        environment.ValidateDirectories(temporaryDirectory, realLocalAppData, defaultExportDirectory);
        Directory.CreateDirectory(environment.DataDirectory);
        Directory.CreateDirectory(environment.ExportDirectory);
        environment.WriteUserConfig(port: 1, connectTimeoutSeconds: 2);
        return environment;
    }

    public void WriteUserConfig(int port, int connectTimeoutSeconds) {
        var config = new {
            Schema = new {
                ExportPath = ExportDirectory,
                Connections = new[] {
                    new {
                        Name = "Unreachable",
                        DatabaseType = "SqlServer",
                        ConnectionString = $"Server=tcp:127.0.0.1,{port};Database=None;User Id=sa;Password={Password};Connect Timeout={connectTimeoutSeconds};TrustServerCertificate=True",
                        ExportProfileName = "Default"
                    }
                },
                ExportProfiles = new[] {
                    new { Name = "Default", IncludeViews = true }
                },
                ExportResultOptions = new {
                    UseTimestamp = false,
                    GenerateManifest = true
                }
            }
        };
        File.WriteAllText(ConfigFile, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
    }

    public DesktopAppLaunchOptions CreateLaunchOptions(params string[] arguments) {
        DesktopAppLaunchOptions options = new() {
            ExecutablePath = ResolveExecutablePath(),
            Arguments = arguments,
            TemporaryRootName = DesktopTestIsolation.TemporaryRootName
        };
        foreach (KeyValuePair<string, string> variable in CreateEnvironmentVariables()) {
            options.EnvironmentVariables[variable.Key] = variable.Value;
        }

        return options;
    }

    public ProcessStartInfo CreateStartInfo(params string[] arguments) {
        return CreateStartInfo(ResolveExecutablePath(), arguments);
    }

    /// <summary>
    /// 啟動受測程式並等待主畫面完成載入。
    /// </summary>
    public DesktopAppSession Launch(params string[] arguments) {
        return Launch(CreateLaunchOptions(arguments));
    }

    /// <summary>
    /// 啟動受測程式，並在指定的本機埠開啟 WebView2 的遠端偵錯，供沒有畫面入口的導覽使用。
    /// </summary>
    public DesktopAppSession LaunchWithRemoteDebugging(int port) {
        DesktopAppLaunchOptions options = CreateLaunchOptions();
        options.EnvironmentVariables[BrowserArgumentsVariable] = $"--remote-debugging-port={port}";
        return Launch(options);
    }

    /// <summary>
    /// 直接啟動受測程式，不等待主畫面；用於預期立即結束或只顯示原生對話框的情境。
    /// </summary>
    public Process Start(params string[] arguments) {
        ProcessStartInfo startInfo = CreateStartInfo(arguments);
        ValidateRedirection(startInfo.Environment);
        Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("無法啟動受測程式。");
        Track(process);
        return process;
    }

    /// <summary>
    /// 取得一個已經結束的處理序識別碼。
    /// </summary>
    public int CreateExitedProcessId() {
        ProcessStartInfo startInfo = CreateStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/c", "exit"]);
        startInfo.CreateNoWindow = true;
        ValidateRedirection(startInfo.Environment);
        Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("無法啟動 cmd。");
        // 保留控制代碼到測試結束，這個識別碼不會在測試期間配給其他處理序。
        _ = process.SafeHandle;
        exitedProcesses.Add(process);
        if (!process.WaitForExit(ExitTimeout)) {
            process.Kill();
            throw new InvalidOperationException("cmd 未在時限內結束。");
        }

        return process.Id;
    }

    /// <summary>
    /// 正常關閉受測程式，回傳是否在時限內自行結束；之後確認它與它的子處理序沒有殘留。
    /// </summary>
    public bool Close(DesktopAppSession session) {
        List<Process> tree = processes.Where(x => x.Id == session.ProcessId).ToList();
        foreach (Process root in tree.ToArray()) {
            tree.AddRange(TrackDescendants(root));
        }

        bool exited = session.CloseAndWaitForExit();
        session.Dispose();
        sessions.Remove(session);
        List<string> errors = [];
        EnsureExited(tree, errors);
        ThrowIfAny(errors);
        return exited;
    }

    // 每一步、每一個處理序各自攔截例外，任何一項失敗都不會讓其餘的清理略過。
    public void Dispose() {
        List<string> errors = [];
        foreach (Process root in processes.ToArray()) {
            Attempt(() => TrackDescendants(root), $"列出 {root.Id} 的子處理序", errors);
        }

        foreach (DesktopAppSession session in sessions) {
            Attempt(session.Dispose, "釋放工作階段", errors);
        }

        sessions.Clear();
        EnsureExited(processes, errors);
        string processIds = string.Join(", ", processes.Select(x => x.Id));
        TestContext.Out.WriteLine($"啟動的處理序與子處理序：{processIds}；清理錯誤 {errors.Count} 項。");
        Attempt(WriteDataDirectoryListing, "列出資料目錄", errors);
        foreach (Process process in processes.Concat(exitedProcesses)) {
            process.Dispose();
        }

        processes.Clear();
        exitedProcesses.Clear();
        // WebView2 結束後短暫占用檔案時由套件重試；仍刪不掉時保留在暫存目錄。
        if (!DirectoryCleanup.TryDelete(RootDirectory)) {
            TestContext.Out.WriteLine($"暫存目錄未能刪除：{RootDirectory}");
        }

        ThrowIfAny(errors);
    }

    // WebView2 的資料目錄只列目錄本身，其內容由瀏覽器元件管理。
    private void WriteDataDirectoryListing() {
        if (!Directory.Exists(DataDirectory)) {
            return;
        }

        IEnumerable<string> entries = Directory.EnumerateFileSystemEntries(DataDirectory)
            .Concat(Directory.EnumerateDirectories(DataDirectory, "logs").SelectMany(Directory.EnumerateFiles))
            .Select(x => Path.GetRelativePath(DataDirectory, x))
            .Order(StringComparer.Ordinal);
        TestContext.Out.WriteLine($"資料目錄：{string.Join(", ", entries)}");
    }

    // 以實際交給受測程式的值檢查，而不是只檢查預期的值。
    private void ValidateRedirection(IEnumerable<KeyValuePair<string, string?>> variables) {
        Dictionary<string, string?> values = new(variables, StringComparer.OrdinalIgnoreCase);
        DesktopTestIsolation.ValidateDirectories(
            RootDirectory,
            values.GetValueOrDefault(LocalAppDataVariable) ?? "",
            values.GetValueOrDefault(DesktopKitEnvironmentVariables.UserDataDirectory) ?? "",
            ExportDirectory,
            Path.GetTempPath(),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        );
    }

    private static void Attempt(Action action, string description, List<string> errors) {
        try {
            action();
        } catch (Exception ex) {
            errors.Add($"{description}失敗：{ex.Message}");
        }
    }

    private static void ThrowIfAny(List<string> errors) {
        if (errors.Count > 0) {
            throw new InvalidOperationException($"清理受測處理序時發生錯誤：{string.Join("；", errors)}");
        }
    }

    private void ValidateDirectories(
        string temporaryDirectory,
        string realLocalAppData,
        string defaultExportDirectory = DesktopTestIsolation.DefaultExportDirectory
    ) {
        DesktopTestIsolation.ValidateDirectories(
            RootDirectory,
            RootDirectory,
            DataDirectory,
            ExportDirectory,
            temporaryDirectory,
            realLocalAppData,
            defaultExportDirectory
        );
    }

    private IReadOnlyDictionary<string, string> CreateEnvironmentVariables() {
        ValidateDirectories(Path.GetTempPath(), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        DesktopTestIsolation.ValidateInheritedEnvironment(Environment.GetEnvironmentVariables().Keys.Cast<string>());
        DesktopTestIsolation.ValidateUserConfig(ConfigFile, RootDirectory);

        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            [LocalAppDataVariable] = RootDirectory,
            [DesktopKitEnvironmentVariables.UserDataDirectory] = DataDirectory
        };
    }

    private ProcessStartInfo CreateStartInfo(string executablePath, string[] arguments) {
        ProcessStartInfo startInfo = new(executablePath) {
            UseShellExecute = false,
            WorkingDirectory = RootDirectory
        };
        foreach (string argument in arguments) {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment.Remove(DesktopKitEnvironmentVariables.StartupMarker);
        foreach (KeyValuePair<string, string> variable in CreateEnvironmentVariables()) {
            startInfo.Environment[variable.Key] = variable.Value;
        }

        return startInfo;
    }

    private DesktopAppSession Launch(DesktopAppLaunchOptions options) {
        ValidateRedirection(options.EnvironmentVariables.Select(x => KeyValuePair.Create(x.Key, (string?)x.Value)));
        DesktopAppSession session = DesktopAppSession.Launch(options);
        sessions.Add(session);
        Track(Process.GetProcessById(session.ProcessId));
        return session;
    }

    // 取得控制代碼後，處理序結束前後識別碼都不會被系統重新配給其他處理序。
    private void Track(Process process) {
        _ = process.SafeHandle;
        processes.Add(process);
    }

    private IReadOnlyList<Process> TrackDescendants(Process root) {
        List<Process> added = [];
        foreach (Process child in ProcessTree.GetDescendants(root)) {
            Process? known = processes.Find(x => x.Id == child.Id);
            if (known is null) {
                processes.Add(child);
                added.Add(child);
            } else {
                child.Dispose();
                added.Add(known);
            }
        }

        return added;
    }

    private static void EnsureExited(IEnumerable<Process> targets, List<string> errors) {
        foreach (Process process in targets.ToArray()) {
            Attempt(
                () => {
                    if (process.WaitForExit(ExitTimeout)) {
                        return;
                    }

                    process.Kill(entireProcessTree: true);
                    if (!process.WaitForExit(ExitTimeout)) {
                        throw new TimeoutException("結束處理序逾時。");
                    }
                },
                $"結束處理序 {process.Id} ",
                errors
            );
        }
    }

    private static string ResolveExecutablePath() {
        string path = typeof(DesktopTestEnvironment).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .First(x => x.Key == "DesktopExePath").Value!;
        string executablePath = Path.GetFullPath(path);
        DesktopTestIsolation.ValidateExecutablePath(executablePath, FindRepositoryRoot());
        if (!File.Exists(executablePath)) {
            throw new FileNotFoundException("找不到 Desktop 執行檔，請先建置 SchemaExporter.Desktop。", executablePath);
        }

        return executablePath;
    }

    private static string FindRepositoryRoot() {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent) {
            if (File.Exists(Path.Combine(directory.FullName, "SchemaExporter.slnx"))) {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("找不到測試組件所在的工作樹根目錄。");
    }
}
