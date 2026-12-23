using CloudyWing.SchemaExporter.Core.Exporting;
using CloudyWing.SchemaExporter.Core.Tests.Infrastructure;

namespace CloudyWing.SchemaExporter.Core.Tests.Exporting;

[TestFixture]
public sealed class AtomicFileWriterTests {
    [Test]
    public async Task WriteAsync_WhenWriteSucceeds_ReplacesTargetAndLeavesNoTemporaryFile() {
        using TempDirectoryScope directory = new();
        string target = CreateExistingFile(directory);

        await AtomicFileWriter.WriteAsync(target, x => File.WriteAllTextAsync(x, "new"), CancellationToken.None);

        Assert.That(File.ReadAllText(target), Is.EqualTo("new"));
        Assert.That(Directory.GetFiles(directory.Path), Is.EqualTo(new[] { target }));
    }

    [Test]
    public async Task WriteTextAsync_WhenWriteSucceeds_WritesUtf8WithByteOrderMark() {
        using TempDirectoryScope directory = new();
        string target = Path.Combine(directory.Path, "target.txt");

        await AtomicFileWriter.WriteTextAsync(target, "中", CancellationToken.None);

        Assert.That(File.ReadAllBytes(target), Is.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF, 0xE4, 0xB8, 0xAD }));
    }

    [Test]
    public void Write_WhenWriteFailsPartway_KeepsExistingFileAndLeavesNoTemporaryFile() {
        using TempDirectoryScope directory = new();
        string target = CreateExistingFile(directory);

        Assert.Throws<IOException>(() => AtomicFileWriter.Write(target, x => {
            File.WriteAllText(x, "partial");
            throw new IOException("disk full");
        }, CancellationToken.None));

        AssertUnchanged(directory, target);
    }

    [Test]
    public void WriteAsync_WhenCanceledDuringWrite_KeepsExistingFileAndLeavesNoTemporaryFile() {
        using TempDirectoryScope directory = new();
        using CancellationTokenSource cancellation = new();
        string target = CreateExistingFile(directory);

        Assert.ThrowsAsync<OperationCanceledException>(async () => await AtomicFileWriter.WriteAsync(target, async x => {
            await File.WriteAllTextAsync(x, "new");
            await cancellation.CancelAsync();
        }, cancellation.Token));

        AssertUnchanged(directory, target);
    }

    [Test]
    public void Write_WhenTargetIsLocked_KeepsExistingFileAndLeavesNoTemporaryFile() {
        using TempDirectoryScope directory = new();
        string target = CreateExistingFile(directory);

        using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.None)) {
            Assert.That(
                () => AtomicFileWriter.Write(target, x => File.WriteAllText(x, "new"), CancellationToken.None),
                Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>()
            );
        }

        AssertUnchanged(directory, target);
    }

    // 255 是 NTFS 與多數檔案系統單一名稱的長度上限。
    [Test]
    public async Task WriteTextAsync_WhenTargetNameIsAtLengthLimit_WritesTarget() {
        using TempDirectoryScope directory = new();
        string target = Path.Combine(directory.Path, new string('a', 251) + ".txt");

        await AtomicFileWriter.WriteTextAsync(target, "new", CancellationToken.None);

        Assert.That(File.ReadAllText(target), Is.EqualTo("new"));
        Assert.That(Directory.GetFiles(directory.Path), Is.EqualTo(new[] { target }));
    }

    private static string CreateExistingFile(TempDirectoryScope directory) {
        string path = Path.Combine(directory.Path, "target.txt");
        File.WriteAllText(path, "old");
        return path;
    }

    private static void AssertUnchanged(TempDirectoryScope directory, string target) {
        Assert.That(File.ReadAllText(target), Is.EqualTo("old"));
        Assert.That(Directory.GetFiles(directory.Path), Is.EqualTo(new[] { target }));
    }
}
