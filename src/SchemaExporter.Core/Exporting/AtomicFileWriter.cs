using System.Text;

namespace CloudyWing.SchemaExporter.Core.Exporting;

/// <summary>
/// 先寫入目標檔同一資料夾的暫存檔再取代目標檔，寫入失敗或取消時既有檔案保持不變。
/// </summary>
internal static class AtomicFileWriter {
    public static void Write(string targetPath, Action<string> writeFile, CancellationToken cancellationToken) {
        string temporaryPath = BuildTemporaryPath(targetPath);
        try {
            writeFile(temporaryPath);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, targetPath, overwrite: true);
        } finally {
            DeleteIfExists(temporaryPath);
        }
    }

    public static async Task WriteAsync(string targetPath, Func<string, Task> writeFileAsync, CancellationToken cancellationToken) {
        string temporaryPath = BuildTemporaryPath(targetPath);
        try {
            await writeFileAsync(temporaryPath).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, targetPath, overwrite: true);
        } finally {
            DeleteIfExists(temporaryPath);
        }
    }

    public static Task WriteTextAsync(string targetPath, string content, CancellationToken cancellationToken) {
        return WriteAsync(
            targetPath, x => File.WriteAllTextAsync(x, content, Encoding.UTF8, cancellationToken), cancellationToken
        );
    }

    internal static string BuildTemporaryPath(string targetPath) {
        // 暫存檔名不沿用目標檔名，避免目標檔名接近檔案系統長度上限時寫入失敗。
        return Path.Combine(Path.GetDirectoryName(targetPath) ?? "", $"{Path.GetRandomFileName()}.tmp");
    }

    private static void DeleteIfExists(string path) {
        try {
            File.Delete(path);
        } catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException) {
            // 清理失敗不得蓋掉原本的寫入例外。
        }
    }
}
