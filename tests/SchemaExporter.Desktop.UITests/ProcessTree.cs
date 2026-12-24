using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CloudyWing.SchemaExporter.Desktop.UITests;

/// <summary>
/// 列出處理序的子孫處理序，用於確認受測程式開出的 WebView2 處理序沒有殘留。
/// </summary>
internal static class ProcessTree {
    private const uint SnapshotProcesses = 0x2;

    public static IReadOnlyList<Process> GetDescendants(Process root) {
        List<(int Id, int ParentId)> entries = Snapshot();
        DateTime rootStartTime = root.StartTime;
        List<Process> result = [];
        Queue<int> parents = new([root.Id]);
        HashSet<int> visited = [root.Id];
        while (parents.TryDequeue(out int parentId)) {
            foreach ((int id, _) in entries.Where(x => x.ParentId == parentId)) {
                if (!visited.Add(id)) {
                    continue;
                }

                Process? child = TryOpen(id, rootStartTime);
                if (child is not null) {
                    result.Add(child);
                    parents.Enqueue(id);
                }
            }
        }

        return result;
    }

    // 父處理序識別碼可能是重複使用的舊值，只收啟動時間不早於根處理序者。
    private static Process? TryOpen(int id, DateTime rootStartTime) {
        Process? process = null;
        try {
            process = Process.GetProcessById(id);
            _ = process.SafeHandle;
            if (process.StartTime >= rootStartTime) {
                return process;
            }
        } catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception) {
            // 處理序已結束或無權存取，不屬於受測程式。
        }

        process?.Dispose();
        return null;
    }

    private static List<(int Id, int ParentId)> Snapshot() {
        IntPtr snapshot = CreateToolhelp32Snapshot(SnapshotProcesses, 0);
        if (snapshot == new IntPtr(-1)) {
            throw new Win32Exception();
        }

        try {
            List<(int, int)> result = [];
            ProcessEntry entry = new() { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
            for (bool found = Process32FirstW(snapshot, ref entry); found; found = Process32NextW(snapshot, ref entry)) {
                result.Add(((int)entry.ProcessId, (int)entry.ParentProcessId));
            }

            return result;
        } finally {
            CloseHandle(snapshot);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public IntPtr DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int PriorityClassBase;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(IntPtr snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(IntPtr snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
