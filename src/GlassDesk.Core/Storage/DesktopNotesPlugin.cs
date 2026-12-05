namespace GlassDesk.Core.Storage;

public static class DesktopNotesPlugin
{
    public const string Id = "glassdesk.desktop-notes";
    public const string NewNoteArgument = "--new-note";
    public static Version ShortcutVersion { get; } = new(1, 1, 0);

    public static bool SupportsShortcut(LocalPluginInfo plugin) =>
        plugin.Id == Id && plugin.IsTool && plugin.Error is null
        && Version.TryParse(plugin.Version, out var version) && version >= ShortcutVersion;
}
