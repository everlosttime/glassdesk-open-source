using GlassDesk.Core.Storage;
using GlassDesk.Platform.Shell;

namespace GlassDesk.AppServices;

public static class DesktopNoteShortcutLauncher
{
    public static Task RequestAsync(LocalPluginStore plugins)
    {
        var runtime = plugins.GetToolRuntimeDirectory(DesktopNotesPlugin.Id);
        if (DesktopNoteShortcutChannel.TryRequestNewNote(runtime)) return Task.CompletedTask;

        return Task.Run(() =>
        {
            if (DesktopNoteShortcutChannel.TryRequestNewNote(runtime)) return;
            PluginToolLauncher.Start(
                plugins.PrepareTool(DesktopNotesPlugin.Id, DesktopNotesPlugin.ShortcutVersion),
                DesktopNotesPlugin.NewNoteArgument);
        });
    }
}
