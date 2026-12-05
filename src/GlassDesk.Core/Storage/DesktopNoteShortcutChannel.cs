using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace GlassDesk.Core.Storage;

public static class DesktopNoteShortcutChannel
{
    public static string GetSessionName(string directory)
    {
        var normalized = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        var nameBytes = Encoding.UTF8.GetBytes(normalized.ToUpperInvariant());
#if NETFRAMEWORK
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(nameBytes);
#else
        var hash = SHA256.HashData(nameBytes);
#endif
        var token = Convert.ToBase64String(hash).Replace('/', '_');
        return @"Local\GlassDesk.DesktopNotes." + token;
    }

    public static bool TryRequestNewNote(string directory)
    {
#if !NETFRAMEWORK
        if (!OperatingSystem.IsWindows()) return false;
#endif
        if (!Semaphore.TryOpenExisting(GetSessionName(directory) + ".New", out var request)) return false;
        using (request) request.Release();
        return true;
    }

    public static bool TryRequestShowNotes(string directory)
    {
#if !NETFRAMEWORK
        if (!OperatingSystem.IsWindows()) return false;
#endif
        if (!EventWaitHandle.TryOpenExisting(GetSessionName(directory) + ".Show", out var request)) return false;
        using (request) return request.Set();
    }
}
