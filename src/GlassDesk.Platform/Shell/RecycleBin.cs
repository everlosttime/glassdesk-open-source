using System.Runtime.InteropServices;
using NaiwaDesktop;

namespace GlassDesk.Platform.Shell;

/// <summary>Access to the current user's Windows Recycle Bin.</summary>
public static class RecycleBin
{
    private static readonly Guid FolderId = new("b7534046-3ecb-4c18-be4e-64cd4cb7d6ac");

    public static bool IsFilePathCandidate(string path) => RecycleService.HasDrivePathShape(path);

    public static (int Recycled, IReadOnlyList<(string Path, string Reason)> Failures) Recycle(string[] paths)
    {
        var failures = new List<(string Path, string Reason)>();
        var count = RecycleService.RecycleWithResults(paths, (path, result) =>
        {
            if (result == RecycleService.Result.Recycled) return;
            var reason = result switch
            {
                RecycleService.Result.Unsupported => "当前仅支持本地固定磁盘上的文件和文件夹",
                RecycleService.Result.Missing => "原位置找不到该项目",
                RecycleService.Result.AccessDenied => "没有访问权限",
                RecycleService.Result.InUse => "项目正在使用",
                _ => "Windows 未确认回收，请检查该磁盘的回收设置和剩余容量",
            };
            failures.Add((path, reason));
        });
        return (count, failures);
    }

    public static long? QueryItemCount()
    {
        var info = new RecycleBinInfo { Size = (uint)Marshal.SizeOf<RecycleBinInfo>() };
        return SHQueryRecycleBinW("", ref info) == 0 ? info.Items : null;
    }

    // The caller owns the single confirmation shown before invoking this command.
    public static bool EmptyAfterConfirmation(nint owner) => SHEmptyRecycleBinW(owner, null, 1) == 0;

    public static uint RegisterNotifications(nint window, uint message)
    {
        var id = FolderId;
        if (SHGetKnownFolderIDList(ref id, 0, 0, out var pidl) != 0 || pidl == 0) return 0;
        try
        {
            const int shellAndInterrupt = 0x0003;
            const int diskEvents = 0x0002381f;
            var entry = new ChangeEntry { Pidl = pidl, Recursive = true };
            return SHChangeNotifyRegister(window, shellAndInterrupt, diskEvents, message, 1, ref entry);
        }
        finally { Marshal.FreeCoTaskMem(pidl); }
    }

    public static void UnregisterNotifications(uint registration)
    {
        if (registration != 0) _ = SHChangeNotifyDeregister(registration);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RecycleBinInfo
    {
        public uint Size;
        public long Bytes;
        public long Items;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ChangeEntry
    {
        public nint Pidl;
        [MarshalAs(UnmanagedType.Bool)] public bool Recursive;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHQueryRecycleBinW(string root, ref RecycleBinInfo info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHEmptyRecycleBinW(nint owner, string? root, uint flags);

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetKnownFolderIDList(ref Guid folder, uint flags, nint token, out nint pidl);

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern uint SHChangeNotifyRegister(nint window, int sources, int events, uint message, int entries, ref ChangeEntry entry);

    [DllImport("shell32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SHChangeNotifyDeregister(uint registration);
}
