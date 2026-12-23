using System.Reflection;
using CloudyWing.DesktopKit.Updates;

namespace CloudyWing.SchemaExporter.Desktop.Hosting;

/// <summary>
/// 資料目錄導向到其他位置時使用的更新引擎，視同未安裝，不連網也不套用任何更新。
/// </summary>
internal sealed class IsolatedUpdateEngine : IUpdateEngine {
    /// <inheritdoc/>
    public bool IsInstalled => false;

    /// <inheritdoc/>
    public string CurrentVersion { get; } = typeof(IsolatedUpdateEngine).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "";

    /// <inheritdoc/>
    public bool HasPendingUpdate => false;

    /// <inheritdoc/>
    public Task<UpdateOffer?> CheckAsync(UpdateSourceSelection source, CancellationToken cancellationToken) {
        return Task.FromResult<UpdateOffer?>(null);
    }

    /// <inheritdoc/>
    public Task DownloadAsync(UpdateOffer offer, IProgress<int> progress, CancellationToken cancellationToken) {
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public void ApplyAndRestart(UpdateOffer offer) {
    }

    /// <inheritdoc/>
    public void ApplyOnExit(UpdateOffer? offer) {
    }
}
