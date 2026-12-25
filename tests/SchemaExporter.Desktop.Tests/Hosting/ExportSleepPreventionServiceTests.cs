using CloudyWing.DesktopKit.Core;
using CloudyWing.DesktopKit.Wpf;
using CloudyWing.SchemaExporter.Desktop.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace CloudyWing.SchemaExporter.Desktop.Tests.Hosting;

[TestFixture]
public sealed class ExportSleepPreventionServiceTests {
    [Test]
    public async Task StartAsync_WhenExportKeyIsActive_PreventsSleepUntilOperationEndsAsync() {
        BusyCoordinator coordinator = new();
        using ExportSleepPreventionService sut = CreateService(coordinator);
        await sut.StartAsync(CancellationToken.None);
        bool before = sut.IsPreventingSleep;
        bool during;

        await using (await BeginExportAsync(coordinator)) {
            during = sut.IsPreventingSleep;
        }

        using (Assert.EnterMultipleScope()) {
            Assert.That(before, Is.False);
            Assert.That(during, Is.True);
            Assert.That(sut.IsPreventingSleep, Is.False);
        }
    }

    [Test]
    public async Task StopAsync_WhenOperationStartsAfterwards_DoesNotPreventSleepAsync() {
        BusyCoordinator coordinator = new();
        using ExportSleepPreventionService sut = CreateService(coordinator);
        await sut.StartAsync(CancellationToken.None);

        await sut.StopAsync(CancellationToken.None);
        await using ITrackedOperation operation = await BeginExportAsync(coordinator);

        Assert.That(sut.IsPreventingSleep, Is.False);
    }

    [Test]
    public async Task StartAsync_WhenOtherKeyIsActive_DoesNotPreventSleepAsync() {
        BusyCoordinator coordinator = new();
        using ExportSleepPreventionService sut = CreateService(coordinator);
        await sut.StartAsync(CancellationToken.None);

        await using ITrackedOperation operation = await coordinator.BeginTrackedOperationAsync(
            "其他作業",
            new TrackedOperationOptions { Key = "other" }
        );

        Assert.That(sut.IsPreventingSleep, Is.False);
    }

    private static ExportSleepPreventionService CreateService(BusyCoordinator coordinator) {
        return new ExportSleepPreventionService(coordinator, NullLogger<SleepPreventionGuard>.Instance);
    }

    private static ValueTask<ITrackedOperation> BeginExportAsync(BusyCoordinator coordinator) {
        return coordinator.BeginTrackedOperationAsync("匯出資料庫結構", new TrackedOperationOptions { Key = "export" });
    }
}
