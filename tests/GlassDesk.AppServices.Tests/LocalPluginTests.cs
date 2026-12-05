using System.IO.Compression;
using GlassDesk.Core.Models;
using GlassDesk.Core.Storage;

namespace GlassDesk.AppServices.Tests;

public sealed class LocalPluginTests
{
    [Fact]
    public async Task EnabledRulesSurviveReopeningAndOnlyApplyToUnmanagedApps()
    {
        using var temp = new TempWorkspace();
        var package = MakePackage(temp, "1.0.0");
        var data = temp.CreateStore();
        data.LoadAll();
        data.Settings.Current.Launcher.GroupModeEnabled = true;
        using (var host = new AppServiceHost(data))
        {
            host.Import.ImportItems([
                new() { Source = temp.CreateFile("Apps/Example Editor.exe") },
                new() { Source = temp.CreateFile("Docs/Example Notes.txt") },
                new() { Source = temp.CreateFile("Docs/Other.txt") },
            ]);
            var notes = host.Library.Items.Single(app => app.DisplayName.StartsWith("Example Notes"));
            Assert.True(host.Layouts.CommitLauncher(
                LauncherFilterRules.AddGroup(host.Layouts.Launcher, "mine", "我的分组", [notes.Id]),
                host.Layouts.LauncherVersion));
            host.Plugins.Import(package);
            Assert.False(Assert.Single(host.Plugins.List()).IsSelected);
            host.Plugins.Select("example.rules");
        }

        using var reopened = new AppServiceHost(data);
        var preview = await reopened.AutoOrganization.PreviewAsync();
        Assert.Equal("pdf", preview.Rows.Single(row => row.DisplayName == "Example Editor").Classification.CategoryId);
        Assert.Equal("text", preview.Rows.Single(row => row.DisplayName.StartsWith("Other")).Classification.CategoryId);
        Assert.True(preview.Rows.Single(row => row.DisplayName.StartsWith("Example Notes")).IsManual);
        Assert.Equal(2, reopened.AutoOrganization.Apply(preview).Applied);
        Assert.Single(reopened.Layouts.Launcher.FilterGroups.Single(group => group.Id == "mine").ItemIds);

        reopened.Plugins.Select(null);
        preview = await reopened.AutoOrganization.PreviewAsync();
        Assert.Equal("programs", preview.Rows.Single(row => row.DisplayName == "Example Editor").Classification.CategoryId);
        Assert.Contains(reopened.Layouts.Launcher.FilterGroups, group => group.CategoryId == "pdf");
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("development")]
    public void InvalidOrInterruptedUpdateKeepsTheActivePackage(string unavailableCategory)
    {
        using var temp = new TempWorkspace();
        var store = new LocalPluginStore(temp.DataPaths);
        store.Import(MakePackage(temp, "1.0.0"));
        store.Select("example.rules");
        Assert.Throws<InvalidDataException>(() => store.Import(MakePackage(temp, "2.0.0", category: unavailableCategory)));

        var directory = Path.Combine(temp.DataPaths.RootDirectory, "plugins");
        var installed = Assert.Single(Directory.GetFiles(directory, "*.gdplugin"));
        var replacement = MakePackage(temp, "2.0.0", category: "text");
        using (File.OpenRead(installed))
            Assert.Throws<StorageException>(() => store.Import(replacement));
        File.WriteAllText(installed + ".tmp", "unfinished");
        Assert.Equal("1.0.0", Assert.Single(new LocalPluginStore(temp.DataPaths).List()).Version);
        store.Import(replacement);
        var updated = Assert.Single(new LocalPluginStore(temp.DataPaths).List());
        Assert.Equal("2.0.0", updated.Version);
        Assert.True(updated.IsSelected);
        store.Remove(updated.Id);
        store.Import(MakePackage(temp, "3.0.0"));
        Assert.False(Assert.Single(store.List()).IsSelected);
    }

    [Fact]
    public void IncompatibleInstalledPackageIsPreservedAndCanBeRemoved()
    {
        using var temp = new TempWorkspace();
        var store = new LocalPluginStore(temp.DataPaths);
        store.Import(MakePackage(temp, "1.0.0"));
        store.Select("example.rules");
        var installed = Assert.Single(Directory.GetFiles(Path.Combine(temp.DataPaths.RootDirectory, "plugins"), "*.gdplugin"));
        File.Copy(MakePackage(temp, "2.0.0", formatVersion: 2), installed, overwrite: true);
        var plugin = Assert.Single(store.List());
        Assert.True(plugin.IsSelected);
        Assert.NotNull(plugin.Error);
        Assert.Null(store.ReadSelected());
        Assert.True(File.Exists(installed));
        store.Remove(plugin.Id);
        Assert.Empty(store.List());
    }

    [Fact]
    public void FindsCopiedPackageByItsManifestAndKeepsTheSelection()
    {
        using var temp = new TempWorkspace();
        var directory = Directory.CreateDirectory(temp.DataPaths.PluginsDirectory).FullName;
        File.Copy(MakePackage(temp, "1.0.0"), Path.Combine(directory, "本地分类.gdplugin"));
        var store = new LocalPluginStore(temp.DataPaths);

        Assert.Equal("example.rules", Assert.Single(store.List()).Id);
        store.Select("example.rules");

        var reopened = new LocalPluginStore(temp.DataPaths);
        Assert.True(Assert.Single(reopened.List()).IsSelected);
        Assert.Equal("pdf", reopened.ReadSelected()!("Example Reader")!.CategoryId);
    }

    [Fact]
    public void ExportedBackupRestoresPackagesAndActiveRulesInANewDataDirectory()
    {
        using var source = new TempWorkspace();
        using var destination = new TempWorkspace();
        var oldStore = new LocalPluginStore(source.DataPaths);
        oldStore.Import(MakePackage(source, "1.0.0"));
        oldStore.Import(MakePackage(source, "2.0.0", id: "example.extra"));
        oldStore.Select("example.rules");
        var archive = Path.Combine(source.Root, "我的插件.gdplugins");

        Assert.Equal(2, oldStore.ExportBackup(archive).Exported);
        Assert.Equal(2, new LocalPluginStore(destination.DataPaths).ImportBackup(archive).Imported);
        var reopened = new LocalPluginStore(destination.DataPaths);
        Assert.True(reopened.List().Single(plugin => plugin.Id == "example.rules").IsSelected);
        Assert.Equal("2.0.0", reopened.List().Single(plugin => plugin.Id == "example.extra").Version);
        Assert.Equal("pdf", reopened.ReadSelected()!("Example Reader")!.CategoryId);
    }

    [Fact]
    public void BackupImportKeepsExistingPackageAndRestoresMissingPackage()
    {
        using var source = new TempWorkspace();
        using var destination = new TempWorkspace();
        var oldStore = new LocalPluginStore(source.DataPaths);
        var newStore = new LocalPluginStore(destination.DataPaths);
        oldStore.Import(MakePackage(source, "1.0.0"));
        oldStore.Import(MakePackage(source, "1.0.0", id: "example.extra"));
        oldStore.Select("example.rules");
        newStore.Import(MakePackage(destination, "3.0.0", category: "text"));
        var archive = Path.Combine(source.Root, "plugins.gdplugins");
        oldStore.ExportBackup(archive);

        var result = newStore.ImportBackup(archive);

        Assert.Equal(1, result.Imported);
        Assert.Equal(1, result.Existing);
        Assert.Equal("3.0.0", newStore.List().Single(plugin => plugin.Id == "example.rules").Version);
        Assert.Null(newStore.ReadSelected());
        Assert.Contains(newStore.List(), plugin => plugin.Id == "example.extra");
    }

    [Fact]
    public void BackupWithAnUnexpectedEntryWritesNoPlugins()
    {
        using var source = new TempWorkspace();
        using var destination = new TempWorkspace();
        var oldStore = new LocalPluginStore(source.DataPaths);
        oldStore.Import(MakePackage(source, "1.0.0"));
        var archive = Path.Combine(source.Root, "plugins.gdplugins");
        oldStore.ExportBackup(archive);
        using (var stream = File.Open(archive, FileMode.Open))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update))
        using (var entry = new StreamWriter(zip.CreateEntry("../outside.txt").Open()))
            entry.Write("unexpected");
        var newStore = new LocalPluginStore(destination.DataPaths);

        Assert.Throws<InvalidDataException>(() => newStore.ImportBackup(archive));
        Assert.Empty(newStore.List());
        Assert.False(File.Exists(Path.Combine(destination.DataPaths.RootDirectory, "outside.txt")));
    }

    [Fact]
    public void FailedBackupWriteRollsBackPackagesFromThatImport()
    {
        using var source = new TempWorkspace();
        using var destination = new TempWorkspace();
        var oldStore = new LocalPluginStore(source.DataPaths);
        oldStore.Import(MakePackage(source, "1.0.0", id: "example.alpha"));
        oldStore.Import(MakePackage(source, "1.0.0", id: "example.zulu"));
        var archive = Path.Combine(source.Root, "plugins.gdplugins");
        oldStore.ExportBackup(archive);
        var newStore = new LocalPluginStore(destination.DataPaths);
        var obstruction = Path.Combine(destination.DataPaths.PluginsDirectory, "plugin-example.zulu.gdplugin");
        Directory.CreateDirectory(obstruction);

        Assert.Throws<StorageException>(() => newStore.ImportBackup(archive));
        Assert.Empty(newStore.List());
        Assert.True(Directory.Exists(obstruction));
    }

    [Fact]
    public void ToolPackageIsOnlyMaterializedWhenRequestedAndSurvivesBackup()
    {
        using var source = new TempWorkspace();
        using var destination = new TempWorkspace();
        var executable = File.ReadAllBytes(Environment.ProcessPath!);
        var packagePath = Path.Combine(source.Root, "test-tool.gdplugin");
        using (var stream = File.Create(packagePath))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            using (var manifest = new StreamWriter(zip.CreateEntry("manifest.json").Open()))
                manifest.Write("""{"formatVersion":1,"id":"example.tool","name":"测试工具","version":"1.0.0","type":"tool"}""");
            using var entry = zip.CreateEntry("tool.exe").Open();
            entry.Write(executable);
        }

        var archive = Path.Combine(source.Root, "plugins.gdplugins");
        var oldStore = new LocalPluginStore(source.DataPaths);
        oldStore.Import(packagePath);
        oldStore.ExportBackup(archive);
        var restored = new LocalPluginStore(destination.DataPaths);
        restored.ImportBackup(archive);

        Assert.True(Assert.Single(restored.List()).IsTool);
        Assert.Empty(Directory.GetFiles(destination.DataPaths.PluginsDirectory, "*.exe", SearchOption.AllDirectories));
        Assert.Equal(executable, File.ReadAllBytes(restored.PrepareTool("example.tool")));
    }


    [Fact]
    public void ImportLeavesALoosePackageAtAConflictingManagedFileNameIntact()
    {
        using var temp = new TempWorkspace();
        var directory = Directory.CreateDirectory(temp.DataPaths.PluginsDirectory).FullName;
        var loose = Path.Combine(directory, "plugin-example.rules.gdplugin");
        File.Copy(MakePackage(temp, "1.0.0", id: "example.other"), loose);
        var store = new LocalPluginStore(temp.DataPaths);
        var incoming = MakePackage(temp, "1.0.0");

        Assert.Throws<StorageException>(() => store.Import(incoming));
        Assert.Equal("example.other", Assert.Single(store.List()).Id);
    }

    [Fact]
    public void RecycleBinPluginIdCannotBeUsedByAClassificationPlugin()
    {
        using var temp = new TempWorkspace();
        var store = new LocalPluginStore(temp.DataPaths);
        var package = MakePackage(temp, "1.0.0", id: "glassdesk.naiwa-recycle-bin");

        Assert.Throws<InvalidDataException>(() => store.Import(package));
        Assert.Empty(store.List());
    }

    [Fact]
    public void RecycleBinPluginWithMissingResourcesIsRejected()
    {
        using var temp = new TempWorkspace();
        var store = new LocalPluginStore(temp.DataPaths);
        var package = Path.Combine(temp.Root, "yellow-recycle-bin.gdplugin");
        using (var stream = File.Create(package))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        using (var manifest = new StreamWriter(zip.CreateEntry("manifest.json").Open()))
            manifest.Write("""{"formatVersion":1,"id":"glassdesk.naiwa-recycle-bin","name":"黄色回收站","version":"1.0.0","type":"naiwa-recycle-bin"}""");

        Assert.Throws<InvalidDataException>(() => store.Import(package));
        Assert.Empty(store.List());
    }

    [Fact]
    public void StageManagerCanBeInstalledBackedUpAndRemovedAsAnIndependentPackage()
    {
        using var source = new TempWorkspace();
        using var destination = new TempWorkspace();
        var package = Path.Combine(source.Root, "stage-manager.gdplugin");
        using (var stream = File.Create(package))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            using (var manifest = new StreamWriter(zip.CreateEntry("manifest.json").Open()))
                manifest.Write("""{"formatVersion":1,"id":"glassdesk.stage-manager","name":"前台调度（测试版）","version":"1.0.0","type":"stage-manager"}""");
            using var profile = new StreamWriter(zip.CreateEntry("stage-manager.json").Open());
            profile.Write("""{"edgeRevealDelayMs":120}""");
        }

        var oldStore = new LocalPluginStore(source.DataPaths);
        Assert.Equal("glassdesk.stage-manager", oldStore.Import(package).Id);
        Assert.Equal(120, oldStore.ReadStageManagerProfile()?.EdgeRevealDelayMs);
        var backup = Path.Combine(source.Root, "plugin-backup.gdplugins");
        Assert.Equal(1, oldStore.ExportBackup(backup).Exported);
        var restored = new LocalPluginStore(destination.DataPaths);
        Assert.Equal(1, restored.ImportBackup(backup).Imported);
        Assert.Equal("前台调度（测试版）", Assert.Single(restored.List()).Name);
        Assert.Equal(120, restored.ReadStageManagerProfile()?.EdgeRevealDelayMs);
        restored.Remove("glassdesk.stage-manager");
        Assert.Empty(restored.List());
    }

    [Fact]
    public void EnabledStageManagerMigratesOnceAndStaysRemovedAfterRestart()
    {
        using var temp = new TempWorkspace();
        var data = new GlassDeskDataStore(temp.DataPaths);
        data.LoadAll();
        data.Plugins.MigrateLegacyStageManager(data.Settings);
        Assert.Null(data.Plugins.ReadStageManagerProfile());

        data.Settings.Current.StageManagerEnabled = true;
        data.Settings.Save();
        data.Plugins.MigrateLegacyStageManager(data.Settings);
        Assert.Equal(90, data.Plugins.ReadStageManagerProfile()?.EdgeRevealDelayMs);
        Assert.Equal("前台调度（测试版）", Assert.Single(data.Plugins.List()).Name);
        data.Plugins.Remove(StageManagerPlugin.Id);

        var restarted = new GlassDeskDataStore(temp.DataPaths);
        restarted.LoadAll();
        Assert.True(restarted.Settings.Current.StageManagerPluginMigrated);
        Assert.True(restarted.Settings.Current.StageManagerEnabled);
        restarted.Plugins.MigrateLegacyStageManager(restarted.Settings);
        Assert.Null(restarted.Plugins.ReadStageManagerProfile());
    }

    private static string MakePackage(TempWorkspace temp, string version, string category = "pdf", int formatVersion = 1, string id = "example.rules")
    {
        var path = temp.CreateFile($"packages/rules-{Guid.NewGuid():N}.gdplugin");
        using var stream = File.Open(path, FileMode.Create);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        using (var manifest = new StreamWriter(zip.CreateEntry("manifest.json").Open()))
            manifest.Write($$"""{"formatVersion":{{formatVersion}},"id":"{{id}}","name":"测试分类","version":"{{version}}","type":"launcher-rules"}""");
        using (var rules = new StreamWriter(zip.CreateEntry("rules.json").Open()))
            rules.Write($$"""[{"nameContains":"example","category":"{{category}}"}]""");
        return path;
    }
}
