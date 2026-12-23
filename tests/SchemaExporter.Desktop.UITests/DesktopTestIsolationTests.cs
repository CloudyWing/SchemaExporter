using System.Diagnostics;
using CloudyWing.DesktopKit.Core;
using CloudyWing.DesktopKit.Testing.Desktop;

namespace CloudyWing.SchemaExporter.Desktop.UITests;

/// <summary>
/// 驗證啟動前的隔離檢查。本類別不啟動任何程式，隨方案一般測試執行。
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class DesktopTestIsolationTests {
    private const string Temporary = @"C:\Users\someone\AppData\Local\Temp\";
    private const string Real = @"C:\Users\someone\AppData\Local";
    private const string Root = @"C:\Users\someone\AppData\Local\Temp\SchemaExporter.Desktop.UITests\case";

    [Test]
    public void ValidateDirectories_WhenPathsAreInsideTestRoot_Passes() {
        Assert.DoesNotThrow(() => Validate(Root, Root, Root + @"\SchemaExporter", Root + @"\exports"));
    }

    [TestCase(Real, Root + @"\data", Root + @"\exports")]
    [TestCase(Root, Real + @"\SchemaExporter", Root + @"\exports")]
    [TestCase(Root, Root + @"\data", @"D:\SchemaExports")]
    [TestCase(Root, "data", Root + @"\exports")]
    [TestCase(Root, Root + @"\..\other", Root + @"\exports")]
    [TestCase(Root, Root, Root + @"\exports")]
    public void ValidateDirectories_WhenAnyPathEscapesTestRoot_Throws(string localAppData, string data, string export) {
        Assert.Throws<InvalidOperationException>(() => Validate(Root, localAppData, data, export));
    }

    [TestCase(Real + @"\SchemaExporter")]
    [TestCase(Temporary + "SchemaExporter.Desktop.UITests")]
    public void ValidateDirectories_WhenTestRootIsNotItsOwnTemporaryDirectory_Throws(string testRoot) {
        Assert.Throws<InvalidOperationException>(
            () => Validate(testRoot, testRoot, testRoot + @"\data", testRoot + @"\exports")
        );
    }

    [Test]
    public void ValidateDirectories_WhenTemporaryDirectoryContainsUserData_Throws() {
        const string root = Real + @"\SchemaExporter.Desktop.UITests\case";

        Assert.Throws<InvalidOperationException>(
            () => DesktopTestIsolation.ValidateDirectories(root, root, root + @"\data", root + @"\exports", Real, Real)
        );
    }

    [TestCase(Real + @"\SchemaExporter")]
    [TestCase(@"D:\SchemaExports")]
    public void ValidateDirectories_WhenTemporaryDirectoryIsInsideUserData_Throws(string temporary) {
        string root = temporary + @"\SchemaExporter.Desktop.UITests\case";

        Assert.Throws<InvalidOperationException>(
            () => DesktopTestIsolation.ValidateDirectories(root, root, root + @"\data", root + @"\exports", temporary, Real)
        );
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Create_WhenTemporaryDirectoryGoesThroughJunctionIntoUserData_ThrowsWithoutWriting(bool junctionIsParent) {
        string sandbox = CreateSandboxPath();
        string real = Path.Combine(sandbox, "Local");
        string target = Path.Combine(real, "SchemaExporter");
        string junction = Path.Combine(sandbox, "link");
        Directory.CreateDirectory(target);
        try {
            CreateJunction(junction, target);
            string temporary = junctionIsParent ? Path.Combine(junction, "temp") : junction;

            using (Assert.EnterMultipleScope()) {
                Assert.Throws<InvalidOperationException>(() => DesktopTestEnvironment.Create(temporary, real));
                Assert.That(Directory.EnumerateFileSystemEntries(target), Is.Empty);
            }
        } finally {
            DeleteSandbox(sandbox, junction);
        }
    }

    [Test]
    public void Create_WhenTestRootParentIsJunctionIntoExportDirectory_ThrowsWithoutWriting() {
        string sandbox = CreateSandboxPath();
        string temporary = Path.Combine(sandbox, "temp");
        string export = Path.Combine(sandbox, "exports");
        string junction = Path.Combine(temporary, DesktopTestIsolation.TemporaryRootName);
        Directory.CreateDirectory(temporary);
        Directory.CreateDirectory(export);
        try {
            CreateJunction(junction, export);

            using (Assert.EnterMultipleScope()) {
                Assert.Throws<InvalidOperationException>(
                    () => DesktopTestEnvironment.Create(temporary, Path.Combine(sandbox, "Local"), export)
                );
                Assert.That(Directory.EnumerateFileSystemEntries(export), Is.Empty);
            }
        } finally {
            DeleteSandbox(sandbox, junction);
        }
    }

    [TestCase("Schema__ExportPath")]
    [TestCase("WEBVIEW2_USER_DATA_FOLDER")]
    public void ValidateInheritedEnvironment_WhenOverrideVariableIsSet_Throws(string name) {
        Assert.Throws<InvalidOperationException>(() => DesktopTestIsolation.ValidateInheritedEnvironment(["PATH", name]));
    }

    [TestCase(@"C:\Users\someone\AppData\Local\CloudyWing.SchemaExporter\current\CloudyWing.SchemaExporter.exe")]
    [TestCase(@"D:\other\src\SchemaExporter.Desktop\bin\Debug\CloudyWing.SchemaExporter.exe")]
    public void ValidateExecutablePath_WhenExecutableIsOutsideWorktreeOutput_Throws(string path) {
        Assert.Throws<InvalidOperationException>(() => DesktopTestIsolation.ValidateExecutablePath(path, @"D:\repo"));
    }

    [Test]
    public void CreateStartInfo_AndLaunchOptions_CarryBothRedirectionVariables() {
        using DesktopTestEnvironment environment = DesktopTestEnvironment.Create();

        ProcessStartInfo startInfo = environment.CreateStartInfo("export");
        DesktopAppLaunchOptions options = environment.CreateLaunchOptions();

        using (Assert.EnterMultipleScope()) {
            Assert.That(startInfo.Environment["LOCALAPPDATA"], Is.EqualTo(environment.RootDirectory));
            Assert.That(startInfo.Environment[DesktopKitEnvironmentVariables.UserDataDirectory], Is.EqualTo(environment.DataDirectory));
            Assert.That(options.EnvironmentVariables["LOCALAPPDATA"], Is.EqualTo(environment.RootDirectory));
            Assert.That(options.EnvironmentVariables[DesktopKitEnvironmentVariables.UserDataDirectory], Is.EqualTo(environment.DataDirectory));
        }
    }

    [TestCase(null)]
    [TestCase("""{ "Schema": { "ExportPath": "D:\\SchemaExports" } }""")]
    [TestCase("""{ "Schema": { "ExportPath": "D:\\SchemaExports", }, } // comment""")]
    public void CreateStartInfo_WhenUserConfigCouldExportOutsideTestRoot_Throws(string? content) {
        using DesktopTestEnvironment environment = DesktopTestEnvironment.Create();
        if (content is null) {
            File.Delete(environment.ConfigFile);
        } else {
            File.WriteAllText(environment.ConfigFile, content);
        }

        Assert.Throws<InvalidOperationException>(() => environment.CreateStartInfo());
    }

    [Test]
    public void GetDescendants_ForCurrentProcess_ReadsProcessSnapshot() {
        using Process current = Process.GetCurrentProcess();

        Assert.DoesNotThrow(() => {
            foreach (Process child in ProcessTree.GetDescendants(current)) {
                child.Dispose();
            }
        });
    }

    private static string CreateSandboxPath() {
        string temporary = Path.GetTempPath();
        string sandbox = Path.Combine(temporary, DesktopTestIsolation.TemporaryRootName, Guid.NewGuid().ToString("N"));
        // 在暫存目錄寫入任何內容之前，先以受測的檢查確認它安全。
        DesktopTestIsolation.ValidateDirectories(
            sandbox,
            sandbox,
            Path.Combine(sandbox, "data"),
            Path.Combine(sandbox, "exports"),
            temporary,
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        );
        return sandbox;
    }

    private static void DeleteSandbox(string sandbox, string junction) {
        // 先以非遞迴方式移除連結本身，遞迴刪除才不會走進連結目標。
        if (Directory.Exists(junction)) {
            Directory.Delete(junction);
        }

        Directory.Delete(sandbox, recursive: true);
    }

    private static void CreateJunction(string junction, string target) {
        // 建立 junction 不需要系統管理員權限，symbolic link 則需要。
        ProcessStartInfo startInfo = new("cmd.exe") {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true
        };
        foreach (string argument in (string[])["/c", "mklink", "/J", junction, target]) {
            startInfo.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(startInfo)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.That(process.ExitCode, Is.Zero, "無法建立 junction。");
    }

    private static void Validate(string testRoot, string localAppData, string data, string export) {
        DesktopTestIsolation.ValidateDirectories(testRoot, localAppData, data, export, Temporary, Real);
    }
}
