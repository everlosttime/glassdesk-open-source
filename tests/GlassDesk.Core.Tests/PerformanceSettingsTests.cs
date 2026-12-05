using GlassDesk.Core.Models.Settings;
using GlassDesk.Core.Storage;

namespace GlassDesk.Core.Tests;

public sealed class PerformanceSettingsTests
{
    [Theory]
    [InlineData("{\"schemaVersion\":1,\"appearance\":{\"accentColor\":\"#123456\"}}")]
    [InlineData("{\"schemaVersion\":1,\"performance\":null,\"appearance\":{\"accentColor\":\"#123456\"}}")]
    [InlineData("{\"schemaVersion\":1,\"performance\":{\"autoSuspendWhenFullscreen\":true},\"appearance\":{\"accentColor\":\"#123456\"}}")]
    public void LegacyAndNullPerformanceSectionsDefaultToAutomaticSleepWithoutChangingSchema(string json)
    {
        using var temp = new TempDataDirectory();
        File.WriteAllText(temp.Paths.SettingsFile, json);
        var store = new SettingsStore(temp.Paths.SettingsFile);
        store.Load();
        Assert.True(store.Current.Performance.AutoSuspendWhenFullscreen);
        Assert.True(store.Current.Performance.AutoReleaseLauncherOnIdle);
        Assert.Equal(1, store.Current.SchemaVersion);
        Assert.Equal("#123456", store.Current.Appearance.AccentColor);
    }

    [Fact]
    public void DisableSurvivesSaveCloneAndUnrelatedResetAndPerformanceResetRestoresOnlyItsOwnPage()
    {
        using var temp = new TempDataDirectory();
        File.WriteAllText(temp.Paths.SettingsFile,
            "{\"schemaVersion\":1,\"performance\":{\"autoSuspendWhenFullscreen\":false,\"autoReleaseLauncherOnIdle\":false},\"dock\":{\"offsetX\":25}}");
        var store = new SettingsStore(temp.Paths.SettingsFile);
        store.Load();
        Assert.False(store.Current.Performance.AutoSuspendWhenFullscreen);
        store.Save();
        var reloaded = new SettingsStore(temp.Paths.SettingsFile);
        reloaded.Load();
        Assert.False(reloaded.Current.Performance.AutoSuspendWhenFullscreen);
        Assert.False(reloaded.Current.Performance.AutoReleaseLauncherOnIdle);
        var clone = SettingsPageEditor.Clone(reloaded.Current);
        Assert.False(clone.Performance.AutoSuspendWhenFullscreen);
        var appearanceReset = SettingsPageEditor.ResetPage(clone, "外观");
        Assert.False(appearanceReset.Performance.AutoSuspendWhenFullscreen);
        Assert.False(appearanceReset.Performance.AutoReleaseLauncherOnIdle);
        var performanceReset = SettingsPageEditor.ResetPage(clone, "性能");
        Assert.True(performanceReset.Performance.AutoSuspendWhenFullscreen);
        Assert.Equal(25, performanceReset.Dock.OffsetX);
        SettingsPageEditor.Apply(clone, performanceReset);
        Assert.True(clone.Performance.AutoSuspendWhenFullscreen);
        Assert.True(clone.Performance.AutoReleaseLauncherOnIdle);
    }
}
