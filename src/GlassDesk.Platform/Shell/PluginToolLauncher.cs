using System.Diagnostics;

namespace GlassDesk.Platform.Shell;

public static class PluginToolLauncher
{
    public static void Start(string executable, string? argument = null)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(executable)!,
        };
        if (argument is not null) start.ArgumentList.Add(argument);
        using var process = Process.Start(start);
    }
}
