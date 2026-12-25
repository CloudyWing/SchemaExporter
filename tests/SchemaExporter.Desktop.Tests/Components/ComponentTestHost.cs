using Bunit;
using CloudyWing.DesktopKit.Core;
using CloudyWing.DesktopKit.MudBlazor;
using CloudyWing.DesktopKit.Updates;
using CloudyWing.SchemaExporter.Core;
using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Core.Exporting.Snapshots;
using CloudyWing.SchemaExporter.Core.SchemaProviders;
using CloudyWing.SchemaExporter.Desktop.Hosting;
using CloudyWing.SchemaExporter.Desktop.State;
using CloudyWing.SchemaExporter.Infrastructure.Configuration;
using CloudyWing.SchemaExporter.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace CloudyWing.SchemaExporter.Desktop.Tests.Components;

/// <summary>
/// 建立 bUnit 元件測試環境：MudBlazor 服務、真正的 State 類別，以及以替身取代的檔案、對話框與資料庫依賴。
/// </summary>
internal sealed class ComponentTestHost : ComponentTestBase, IDisposable {
    private readonly TemporaryDirectory directory = TemporaryDirectory.Create();

    public ComponentTestHost(SchemaOptions options) {
        SettingsService = Substitute.For<ISettingsService>();
        SettingsService.LoadAsync().Returns(_ => Task.FromResult(options));
        SettingsService.ReadAsync().Returns(_ => Task.FromResult(options));
        SettingsService.StubUpdate(SavedOptions.Add);
        ProviderFactory = Substitute.For<IDatabaseSchemaProviderFactory>();
        Prompt = Substitute.For<IPromptService>();
        Protector = Substitute.For<IConnectionStringProtector>();
        Protector.Protect(Arg.Any<string>()).Returns(callInfo => "dpapi:" + callInfo.Arg<string>());
        IOutputFolderLauncher launcher = Substitute.For<IOutputFolderLauncher>();

        SetUpContext();
        SchemaExportOrchestrator orchestrator = new(
            ProviderFactory,
            Substitute.For<ILogger<SchemaExportOrchestrator>>(),
            new SchemaSnapshotBuilder(),
            new SchemaSnapshotDiffService(),
            launcher
        );
        UpdateEngine = Substitute.For<IUpdateEngine>();
        UpdateEngine.CurrentVersion.Returns("1.0.0");
        Context.Services.AddSingleton(new AtomicFileStore(directory.Path));
        Context.Services.AddSingleton(UpdateEngine);
        Context.Services.AddSingleton(Prompt);
        Context.Services.AddSingleton(new UserDataDirectory(
            "CloudyWing.SchemaExporter",
            new UserDataDirectoryOptions { RootOverride = directory.Path }
        ));
        Context.Services.AddSingleton(Substitute.For<IClipboardService>());
        Context.Services.AddSingleton(Substitute.For<IExternalLauncher>());
        // 更新與忙碌協調沿用正式註冊，只把引擎換成替身，避免測試連網。
        Context.Services.AddSchemaExporterUpdates();
        Context.Services.AddSingleton(provider => new ExportWorkspace(
            SettingsService,
            orchestrator,
            new SchemaExportRequestResolver(),
            Prompt,
            Substitute.For<IFileDialogService>(),
            launcher,
            provider.GetRequiredService<IBusyCoordinator>(),
            provider.GetRequiredService<IOperationTracker>()
        ));
        Context.Services.AddSingleton(new SettingsWorkspace(SettingsService, Protector));
        ThemeFilePath = Path.Combine(directory.Path, "theme.json");
        ThemeService = new ThemeService(new FileThemePreferenceStore(new AtomicFileStore(directory.Path)));
        Context.Services.AddSingleton(ThemeService);
    }

    public new BunitContext Context => base.Context;

    public ISettingsService SettingsService { get; }

    public List<SchemaOptions> SavedOptions { get; } = [];

    public IDatabaseSchemaProviderFactory ProviderFactory { get; }

    public IPromptService Prompt { get; }

    public IConnectionStringProtector Protector { get; }

    public ThemeService ThemeService { get; }

    public IUpdateEngine UpdateEngine { get; }

    public string UpdatePreferenceFilePath => Path.Combine(directory.Path, "updates.json");

    public string ThemeFilePath { get; }

    // 讓更新服務走到「已下載、等待套用」的狀態；引擎須在第一次解析服務之前設定。
    public async Task<IUpdateService> PrepareReadyUpdateAsync() {
        UpdateEngine.IsInstalled.Returns(true);
        UpdateEngine.CheckAsync(Arg.Any<UpdateSourceSelection>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<UpdateOffer?>(new UpdateOffer { Version = "9.9.9" }));
        IUpdateService service = Context.Services.GetRequiredService<IUpdateService>();
        await service.CheckAsync();

        return service;
    }

    public static SchemaOptions CreateOptions(string exportPath, params SchemaConnection[] connections) {
        return new SchemaOptions {
            ExportPath = exportPath,
            Connections = connections.Length > 0
                ? connections
                : [new SchemaConnection { Name = "Primary", ConnectionString = "Server=.;Database=App;" }],
            ExportProfiles = [new ExportProfile { Name = "Default" }],
            ExportResultOptions = new ExportResultOptions { GenerateManifest = true, UseTimestamp = false }
        };
    }

    public void Dispose() {
        // MudBlazor 部分服務只實作 IAsyncDisposable，必須以非同步方式釋放容器。
        TearDownContextAsync().AsTask().GetAwaiter().GetResult();
        directory.Dispose();
    }
}
