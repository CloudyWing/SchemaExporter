using System.IO;
using System.Text.Json;
using CloudyWing.SchemaExporter.Desktop.Models;

namespace CloudyWing.SchemaExporter.Desktop.Tests.Models;

[TestFixture]
public sealed class ThirdPartyNoticeCatalogTests {
    private const string OwnPackagePrefix = "CloudyWing.";
    private const string NetCoreRuntime = "Microsoft.NETCore.App.Runtime.win-x64";
    private const string WindowsDesktopRuntime = "Microsoft.WindowsDesktop.App.Runtime.win-x64";
    private const string WindowsSdk = "Microsoft.Windows.SDK.NET.Ref";

    private const string ValidContent = """
        # 標題

        ## Sample

        - License: MIT
        - Packages:
          - Sample.Package 1.0.0

        ~~~~text
        ## 圍欄內的標題不分群
        ~~~~
        """;

    [Test]
    public void Load_Always_MatchesPackagesOfBothApplications() {
        ExpectedPackages expected = ExpectedPackages.FromSolution();
        IReadOnlyList<ThirdPartyPackage> actual = LoadPackages();

        Assert.That(expected.Differences(actual), Is.Empty);
    }

    [Test]
    public void Load_Always_ListsRuntimeItemsWithWildcardVersions() {
        Dictionary<string, string> versions = LoadPackages().ToDictionary(x => x.Name, x => x.Version);

        using (Assert.EnterMultipleScope()) {
            Assert.That(versions[NetCoreRuntime], Is.EqualTo("10.0.x"));
            Assert.That(versions[WindowsDesktopRuntime], Is.EqualTo("10.0.x"));
            Assert.That(versions[WindowsSdk], Is.EqualTo("10.0.17763.x"));
            Assert.That(LoadPackages(), Has.None.Matches<ThirdPartyPackage>(
                x => x.Name.StartsWith(OwnPackagePrefix, StringComparison.Ordinal)
            ));
        }
    }

    [Test]
    public void Differences_WhenListDeviates_ReportsEachDeviation() {
        ExpectedPackages expected = ExpectedPackages.FromSolution();
        List<ThirdPartyPackage> actual = [.. LoadPackages()];
        ThirdPartyPackage nuget = actual.First(x => x.Name == "MudBlazor");
        List<List<ThirdPartyPackage>> mutations = [
            [.. actual.Where(x => x != nuget)],
            [.. actual, new ThirdPartyPackage("Added.Package", "1.0.0")],
            [.. actual.Select(x => x == nuget ? x with { Version = "0.0.1" } : x)],
            [.. actual.Select(x => x == nuget ? x with { Version = "9.16.x" } : x)],
            [.. actual.Select(x => x.Name == NetCoreRuntime ? x with { Version = "9.0.x" } : x)],
            [.. actual.Where(x => x.Name != NetCoreRuntime)],
            [.. actual.Where(x => x.Name != WindowsDesktopRuntime)],
            [.. actual.Where(x => x.Name != WindowsSdk)]
        ];

        using (Assert.EnterMultipleScope()) {
            for (int i = 0; i < mutations.Count; i++) {
                Assert.That(expected.Differences(mutations[i]), Is.Not.Empty, $"第 {i + 1} 種變更應被偵測。");
            }
        }
    }

    [TestCase("Oracle.ManagedDataAccess.Core", "LICENSE.txt")]
    [TestCase("Microsoft.Web.WebView2", "LICENSE.txt")]
    [TestCase("Microsoft.Web.WebView2", "NOTICE.txt")]
    [TestCase("Microsoft.Data.SqlClient.SNI.runtime", "LICENSE.txt")]
    public void Load_ForPackageWithOwnTerms_ContainsPackageFileText(string packageName, string fileName) {
        ThirdPartyNoticeGroup group = ThirdPartyNoticeCatalog.Load().Single(
            x => x.Packages.Any(package => package.Name == packageName)
        );
        string version = group.Packages.Single(x => x.Name == packageName).Version;
        string path = ExpectedPackages.FindPackageFile(packageName, version, fileName);

        string source = File.ReadAllText(path).ReplaceLineEndings("\n").Trim('\n');

        Assert.That(group.Text, Does.Contain(source));
    }

    [Test]
    public void Parse_WhenContentIsValid_IgnoresHeadingsInsideFence() {
        IReadOnlyList<ThirdPartyNoticeGroup> groups = ThirdPartyNoticeCatalog.Parse(ValidContent);

        using (Assert.EnterMultipleScope()) {
            Assert.That(groups, Has.Count.EqualTo(1));
            Assert.That(groups[0].Text, Is.EqualTo("## 圍欄內的標題不分群"));
            Assert.That(groups[0].ToNotice().Version, Is.EqualTo("1.0.0"));
            Assert.That(groups[0].ToNotice().NoticeText, Does.StartWith("Sample.Package 1.0.0\n\n"));
        }
    }

    [TestCase("- License: MIT", "")]
    [TestCase("- Packages:", "")]
    [TestCase("  - Sample.Package 1.0.0", "")]
    [TestCase("  - Sample.Package 1.0.0", "  - Sample.Package")]
    [TestCase("~~~~text", "")]
    [TestCase("\n~~~~", "")]
    public void Parse_WhenContentIsIncomplete_ThrowsInvalidData(string target, string replacement) {
        string content = ValidContent.ReplaceLineEndings("\n");
        int position = content.LastIndexOf(target, StringComparison.Ordinal);
        string broken = content[..position] + replacement + content[(position + target.Length)..];

        Assert.That(() => ThirdPartyNoticeCatalog.Parse(broken), Throws.TypeOf<InvalidDataException>());
    }

    [Test]
    public void Parse_WhenThereIsNoGroup_ThrowsInvalidData() {
        Assert.That(() => ThirdPartyNoticeCatalog.Parse("# 標題"), Throws.TypeOf<InvalidDataException>());
    }

    private static IReadOnlyList<ThirdPartyPackage> LoadPackages() {
        return [.. ThirdPartyNoticeCatalog.Load().SelectMany(x => x.Packages)];
    }

    private sealed class ExpectedPackages {
        private static readonly string[] RuntimeFileGroups = ["runtime", "native", "resource", "runtimeTargets"];
        private readonly HashSet<ThirdPartyPackage> packages;

        private ExpectedPackages(HashSet<ThirdPartyPackage> packages) {
            this.packages = packages;
        }

        public static ExpectedPackages FromSolution() {
            HashSet<ThirdPartyPackage> packages = [];
            List<string> netVersions = [];
            foreach (string project in new[] { "SchemaExporter.Desktop", "SchemaExporter.Cli" }) {
                using JsonDocument assets = ReadAssets(project);
                AddNuGetPackages(assets.RootElement, packages);
                netVersions.Add(AddRuntimeItems(assets.RootElement, packages));
            }

            Assert.That(netVersions.Distinct(), Has.Exactly(1).Items, "兩個專案的 .NET 主次版本應相同。");

            return new ExpectedPackages(packages);
        }

        public static string FindPackageFile(string packageName, string version, string fileName) {
            using JsonDocument assets = ReadAssets("SchemaExporter.Desktop");
            string relative = Path.Combine(packageName.ToLowerInvariant(), version.ToLowerInvariant(), fileName);

            return assets.RootElement.GetProperty("packageFolders")
                .EnumerateObject()
                .Select(x => Path.Combine(x.Name, relative))
                .First(File.Exists);
        }

        public IReadOnlyList<string> Differences(IEnumerable<ThirdPartyPackage> actual) {
            HashSet<ThirdPartyPackage> listed = [.. actual];

            return [
                .. packages.Except(listed).Select(x => $"清單缺少 {x.Name} {x.Version}"),
                .. listed.Except(packages).Select(x => $"清單多出 {x.Name} {x.Version}")
            ];
        }

        private static JsonDocument ReadAssets(string project) {
            DirectoryInfo? directory = new(TestContext.CurrentContext.TestDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SchemaExporter.slnx"))) {
                directory = directory.Parent;
            }

            Assert.That(directory, Is.Not.Null, "找不到方案根目錄。");
            string path = Path.Combine(directory!.FullName, "src", project, "obj", "project.assets.json");
            Assert.That(path, Does.Exist, "找不到還原結果，請先執行 dotnet restore ./SchemaExporter.slnx。");

            return JsonDocument.Parse(File.ReadAllText(path));
        }

        private static void AddNuGetPackages(JsonElement assets, HashSet<ThirdPartyPackage> packages) {
            // 名稱含 / 的 target 是帶執行階段識別碼的複本，發佈後才會出現。
            foreach (JsonProperty target in assets.GetProperty("targets").EnumerateObject().Where(x => !x.Name.Contains('/'))) {
                foreach (JsonProperty library in target.Value.EnumerateObject()) {
                    string[] identity = library.Name.Split('/');
                    if (library.Value.GetProperty("type").GetString() == "package"
                        && !identity[0].StartsWith(OwnPackagePrefix, StringComparison.Ordinal)
                        && HasRuntimeFile(library.Value)
                    ) {
                        packages.Add(new ThirdPartyPackage(identity[0], identity[1]));
                    }
                }
            }
        }

        private static bool HasRuntimeFile(JsonElement library) {
            return RuntimeFileGroups.Any(group =>
                library.TryGetProperty(group, out JsonElement files)
                && files.EnumerateObject().Any(x => !x.Name.EndsWith("_._", StringComparison.Ordinal))
            );
        }

        private static string AddRuntimeItems(JsonElement assets, HashSet<ThirdPartyPackage> packages) {
            JsonElement project = assets.GetProperty("project");
            string targetFramework = project.GetProperty("restore").GetProperty("originalTargetFrameworks")[0].GetString()!;
            string[] monikerParts = targetFramework.Split("-windows");
            string netVersion = monikerParts[0]["net".Length..];
            HashSet<string> references = [
                .. project.GetProperty("frameworks")
                    .EnumerateObject()
                    .SelectMany(x => x.Value.GetProperty("frameworkReferences").EnumerateObject())
                    .Select(x => x.Name)
            ];

            if (references.Contains("Microsoft.NETCore.App")) {
                packages.Add(new ThirdPartyPackage(NetCoreRuntime, $"{netVersion}.x"));
            }

            if (references.Contains("Microsoft.WindowsDesktop.App.WPF")) {
                packages.Add(new ThirdPartyPackage(WindowsDesktopRuntime, $"{netVersion}.x"));
            }

            if (references.Contains("Microsoft.Windows.SDK.NET.Ref.Windows")) {
                string platformVersion = monikerParts[1][..monikerParts[1].LastIndexOf('.')];
                packages.Add(new ThirdPartyPackage(WindowsSdk, $"{platformVersion}.x"));
            }

            return netVersion;
        }
    }
}
