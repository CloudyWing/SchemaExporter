using System.Text.Json;
using CloudyWing.SchemaExporter.Core;
using CloudyWing.SchemaExporter.Infrastructure.Configuration;
using NSubstitute;

namespace CloudyWing.SchemaExporter.Desktop.Tests;

/// <summary>
/// 讓設定服務替身的 <see cref="ISettingsService.UpdateAsync"/> 實際呼叫傳入的委派。
/// </summary>
internal static class SettingsServiceStub {
    /// <summary>
    /// 委派收到的是 <see cref="ISettingsService.ReadAsync"/> 內容的複本，與正式服務每次重新讀檔相同。
    /// </summary>
    public static void StubUpdate(this ISettingsService service, Action<SchemaOptions> saved) {
        service.UpdateAsync(Arg.Any<Func<SchemaOptions, SchemaOptions>>()).Returns(async call => {
            Func<SchemaOptions, SchemaOptions> update = call.Arg<Func<SchemaOptions, SchemaOptions>>();
            SchemaOptions updated = update(Clone(await service.ReadAsync()));
            saved(updated);
            return updated;
        });
    }

    public static SchemaOptions Clone(SchemaOptions options) {
        return JsonSerializer.Deserialize<SchemaOptions>(JsonSerializer.Serialize(options))
            ?? throw new InvalidOperationException("無法複製設定。");
    }
}
