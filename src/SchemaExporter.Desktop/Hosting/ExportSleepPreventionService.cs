using CloudyWing.DesktopKit.Core;
using CloudyWing.DesktopKit.Wpf;
using CloudyWing.SchemaExporter.Desktop.State;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CloudyWing.SchemaExporter.Desktop.Hosting;

/// <summary>
/// 匯出進行中阻止系統進入睡眠，匯出結束即恢復。螢幕仍依系統設定關閉。
/// </summary>
internal sealed class ExportSleepPreventionService : IHostedService, IDisposable {
    private readonly IOperationKeyMonitor monitor;
    private readonly ILogger<SleepPreventionGuard> logger;
    private SleepPreventionGuard? guard;

    /// <summary>
    /// 初始化 <see cref="ExportSleepPreventionService"/> 類別的新執行個體。
    /// </summary>
    /// <param name="monitor">作業鍵狀態來源。</param>
    /// <param name="logger">記錄防止睡眠失敗的記錄器。</param>
    public ExportSleepPreventionService(IOperationKeyMonitor monitor, ILogger<SleepPreventionGuard> logger) {
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(logger);

        this.monitor = monitor;
        this.logger = logger;
    }

    /// <summary>
    /// 取得一個值，用以指出目前是否正在阻止系統睡眠。
    /// </summary>
    public bool IsPreventingSleep => guard?.IsPreventingSleep ?? false;

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken) {
        guard ??= new SleepPreventionGuard(
            monitor,
            new SleepPreventionOptions { Keys = [ExportWorkspace.ExportOperationKey], KeepDisplayOn = false },
            logger
        );

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) {
        Dispose();

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose() {
        guard?.Dispose();
        guard = null;
    }
}
