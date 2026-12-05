using GlassDesk.Core.Storage;

namespace GlassDesk.AppServices.Tests;

public sealed class DesktopNoteShortcutLauncherTests
{
    [Fact]
    public async Task AResidentToolReceivesEveryRequestThroughItsExistingChannel()
    {
        using var workspace = new TempWorkspace();
        var plugins = new LocalPluginStore(workspace.DataPaths);
        var directory = plugins.GetToolRuntimeDirectory(DesktopNotesPlugin.Id);
        using var ready = new Semaphore(0, 10, DesktopNoteShortcutChannel.GetSessionName(directory) + ".New");

        await DesktopNoteShortcutLauncher.RequestAsync(plugins);
        await DesktopNoteShortcutLauncher.RequestAsync(plugins);

        Assert.True(ready.WaitOne(0));
        Assert.True(ready.WaitOne(0));
        Assert.False(ready.WaitOne(0));
        Assert.False(Directory.Exists(directory));
    }

    [Fact]
    public void ShowingResidentNotesSignalsTheExistingToolWithoutExtractingIt()
    {
        using var workspace = new TempWorkspace();
        var plugins = new LocalPluginStore(workspace.DataPaths);
        var directory = plugins.GetToolRuntimeDirectory(DesktopNotesPlugin.Id);
        Assert.False(DesktopNoteShortcutChannel.TryRequestShowNotes(directory));
        using var ready = new EventWaitHandle(false, EventResetMode.AutoReset,
            DesktopNoteShortcutChannel.GetSessionName(directory) + ".Show");

        Assert.True(DesktopNoteShortcutChannel.TryRequestShowNotes(directory));
        Assert.True(ready.WaitOne(0));
        Assert.False(Directory.Exists(directory));
    }
}
