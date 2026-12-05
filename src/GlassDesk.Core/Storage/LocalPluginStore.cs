using System.Security.Cryptography;
using GlassDesk.Core.Models;

namespace GlassDesk.Core.Storage;

public sealed record LocalPluginInfo(string Id, string Name, string? Version, bool IsSelected, string? Error)
{
    public bool IsTool { get; init; }
    public bool IsNaiwaRecycleBin { get; init; }
    public StageManagerPluginProfile? StageManagerProfile { get; init; }
    public bool CanRemove { get; init; }
}

public sealed record PluginExportResult(int Exported, int Unavailable);
public sealed record PluginImportResult(int Imported, int Existing);

public sealed class LocalPluginStore(AppPaths paths)
{
    private const string Prefix = "plugin-";
    private readonly object _gate = new();
    private readonly object _naiwaAssetsGate = new();
    public string DirectoryPath => paths.PluginsDirectory;
    private string SelectionPath => Path.Combine(DirectoryPath, "active.txt");
    private string NaiwaCachePath => Path.Combine(DirectoryPath, ".naiwa", NaiwaRecycleBinPlugin.AssetsDirectoryName);

    public void EnsureDirectory()
    {
        RejectLink(paths.RootDirectory);
        RejectLink(DirectoryPath);
        Directory.CreateDirectory(DirectoryPath);
    }

    public IReadOnlyList<LocalPluginInfo> List()
    {
        lock (_gate)
        {
            var selected = ReadSelection();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            return Discover()
                .Select(plugin => Describe(plugin, selected, plugin.Id.Length != 0 && !seen.Add(plugin.Id)))
                .OrderBy(plugin => plugin.Name, StringComparer.CurrentCulture)
                .ToArray();
        }
    }

    public LocalPluginInfo Import(string source)
    {
        using var contents = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var package = LocalPluginPackage.Parse(contents, validatePayload: true);
        var manifest = package.Manifest;
        lock (_gate)
        {
            EnsureDirectory();
            var existing = Discover().FirstOrDefault(plugin => plugin.Id == manifest.Id);
            var selected = ReadSelection();
            if (existing?.Package is { Manifest: var installed })
            {
                if (manifest.Type != installed.Type)
                    throw new InvalidDataException("同一标识的插件类型不同，请保留其中一个。");
                if (Version.Parse(manifest.Version) < Version.Parse(installed.Version))
                    throw new InvalidDataException("本机已有这个插件的更新版本。");
            }

            var destination = existing?.Path ?? PackagePath(manifest.Id);
            if (selected == manifest.Id && (existing is null || package.LauncherRules is null))
            {
                ClearSelection();
                selected = null;
            }
            WritePackage(destination, contents, overwrite: existing is not null);
            return Describe(new(destination, manifest.Id, package, null), selected);
        }
    }

    public PluginExportResult ExportBackup(string destination)
    {
        var output = Path.GetFullPath(destination);
        var relative = Path.GetRelativePath(paths.RootDirectory, output);
        if (!string.Equals(Path.GetExtension(output), PluginBackupArchive.Extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请选择 .gdplugins 作为插件备份文件后缀。");
        if (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException("请选择 GlassDesk 数据目录以外的位置保存插件备份。");

        lock (_gate)
        {
            var found = Discover();
            using var backup = new PluginBackupArchive();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var plugin in found)
            {
                if (plugin.Package is null || !seen.Add(plugin.Id)) continue;
                RejectLink(plugin.Path);
                backup.AddInstalledPackage(plugin.Path, plugin.Package.Manifest);
            }

            if (backup.Items.Count == 0) throw new InvalidDataException("还没有可导出的插件。");
            var selected = ReadSelection();
            backup.ActiveRulesId = backup.Items.Any(item => item.Manifest.Id == selected && item.Manifest.Type == LocalPluginPackage.LauncherRulesType)
                ? selected : null;
            backup.Write(output);
            return new(backup.Items.Count, found.Length - backup.Items.Count);
        }
    }

    public PluginImportResult ImportBackup(string source)
    {
        using var backup = PluginBackupArchive.Read(source);
        lock (_gate)
        {
            EnsureDirectory();
            var existing = Discover();
            var existingIds = existing.Select(plugin => plugin.Id).ToHashSet(StringComparer.Ordinal);
            var additions = backup.Items.Where(item => !existingIds.Contains(item.Manifest.Id)).ToArray();
            var created = new List<string>();
            try
            {
                foreach (var item in additions)
                {
                    var destination = PackagePath(item.Manifest.Id);
                    WritePackage(destination, item.Contents, overwrite: false);
                    created.Add(destination);
                }

                var active = ReadSelection();
                if (backup.ActiveRulesId is { } activeId
                    && additions.Any(item => item.Manifest.Id == activeId)
                    && !existing.Any(plugin => plugin.Id == active && plugin.Package?.LauncherRules is not null))
                {
                    SaveSelection(activeId);
                }
            }
            catch
            {
                foreach (var file in created) AtomicFile.TryDelete(file);
                throw;
            }
            return new(additions.Length, backup.Items.Count - additions.Length);
        }
    }

    public void Select(string? id)
    {
        lock (_gate)
        {
            EnsureDirectory();
            if (id is null)
            {
                ClearSelection();
                return;
            }

            var plugin = Discover().FirstOrDefault(plugin => plugin.Id == id);
            if (plugin?.Package?.LauncherRules is null)
                throw new InvalidDataException(plugin?.Error ?? "找不到可启用的启动台分类插件。");
            SaveSelection(id);
        }
    }

    public void Remove(string id)
    {
        lock (_gate)
        {
            if (!LocalPluginPackage.IsId(id)) throw new InvalidDataException("插件标识无效。");
            var plugin = Discover().FirstOrDefault(plugin => plugin.Id == id);
            if (plugin is null) return;
            RejectLink(plugin.Path);
            File.Delete(plugin.Path);
            if (ReadSelection() == id) ClearSelection();
            AtomicFile.TryDelete(plugin.Path + AtomicFile.BackupSuffix);
        }
    }

    public Func<string, LauncherClassificationResult?>? ReadSelected()
    {
        lock (_gate)
        {
            var id = ReadSelection();
            if (id is null) return null;
            try
            {
                return Discover().FirstOrDefault(plugin => plugin.Id == id)?.Package?.LauncherRules is { } rules
                    ? rules.Classify : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    public string GetToolRuntimeDirectory(string id)
    {
        if (!LocalPluginPackage.IsId(id)) throw new ArgumentException("插件标识无效。", nameof(id));
        return Path.Combine(DirectoryPath, ".tools", Prefix + id);
    }

    public bool HasNaiwaRecycleBin() => FindNaiwaPlugin() is not null;

    public StageManagerPluginProfile? ReadStageManagerProfile()
    {
        lock (_gate)
            return Discover().FirstOrDefault(plugin => plugin.Id == StageManagerPlugin.Id)?.Package?.StageManagerProfile;
    }

    public void MigrateLegacyStageManager(SettingsStore settings)
    {
        lock (_gate)
        {
            var current = settings.Current;
            if (!current.StageManagerEnabled || current.StageManagerPluginMigrated) return;
            var plugin = Discover().FirstOrDefault(plugin => plugin.Id == StageManagerPlugin.Id);
            if (plugin is null)
            {
                EnsureDirectory();
                using var package = StageManagerPlugin.CreateBundledPackage();
                WritePackage(PackagePath(StageManagerPlugin.Id), package, overwrite: false);
            }
            else if (plugin.Package?.StageManagerProfile is null)
                throw new InvalidDataException(plugin.Error ?? "无法迁移前台调度插件。");

            current.StageManagerPluginMigrated = true;
            try { settings.Save(); }
            catch
            {
                current.StageManagerPluginMigrated = false;
                throw;
            }
        }
    }

    public string PrepareNaiwaAssets()
    {
        lock (_naiwaAssetsGate)
        {
            var installed = FindNaiwaPlugin() ?? throw new InvalidDataException("找不到奶娃回收站插件。");
            var directory = NaiwaCachePath;
            RejectLink(Path.GetDirectoryName(directory)!);
            RejectLink(directory);
            if (NaiwaRecycleBinPlugin.HasCachedAssets(directory)) return directory;

            RejectLink(installed.Path);
            using var contents = new FileStream(installed.Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (LocalPluginPackage.Parse(contents).Manifest != installed.Package!.Manifest)
                throw new IOException("奶娃回收站插件正在更新，请重试。");

            var stage = directory + ".tmp-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(stage);
            try
            {
                contents.Position = 0;
                NaiwaRecycleBinPlugin.ExtractAssets(contents, stage);
                NaiwaRecycleBinPlugin.RemoveCachedAssets(directory);
                Directory.Move(stage, directory);
                return directory;
            }
            finally
            {
                NaiwaRecycleBinPlugin.RemoveCachedAssets(stage);
            }
        }
    }

    public void ClearUnusedNaiwaAssets()
    {
        lock (_naiwaAssetsGate)
        {
            if (HasNaiwaRecycleBin()) return;
            var directory = NaiwaCachePath;
            RejectLink(Path.GetDirectoryName(directory)!);
            RejectLink(directory);
            NaiwaRecycleBinPlugin.RemoveCachedAssets(directory);
        }
    }

    public string PrepareTool(string id, Version? minimumVersion = null)
    {
        lock (_gate)
        {
            var plugin = Discover().FirstOrDefault(plugin => plugin.Id == id);
            if (plugin?.Package?.Manifest.Type != LocalPluginPackage.ToolType)
                throw new InvalidDataException("找不到可运行的独立工具。");
            if (minimumVersion is not null && Version.Parse(plugin.Package.Manifest.Version) < minimumVersion)
                throw new InvalidDataException("请导入支持此操作的新版桌面便签。");
            RejectLink(plugin.Path);
            using var package = File.OpenRead(plugin.Path);
            if (LocalPluginPackage.Parse(package).Manifest != plugin.Package.Manifest)
                throw new IOException("插件已变化，请重新运行。");
            package.Position = 0;
            var executable = LocalPluginPackage.ReadTool(package);
            var directory = GetToolRuntimeDirectory(id);
            RejectLink(Path.GetDirectoryName(directory)!);
            RejectLink(directory);
            Directory.CreateDirectory(directory);

            var destination = Path.Combine(directory, "tool.exe");
            RejectLink(destination);
            if (!HasSameContent(destination, executable))
            {
                WritePackage(destination, executable);
                AtomicFile.TryDelete(destination + AtomicFile.BackupSuffix);
            }
            MarkAsExternalExecutable(destination);
            return destination;
        }
    }

    private InstalledPlugin? FindNaiwaPlugin()
    {
        lock (_gate)
            return Discover().FirstOrDefault(plugin => plugin.Package?.Manifest.Type == NaiwaRecycleBinPlugin.PackageType);
    }

    private InstalledPlugin[] Discover()
    {
        RejectLink(paths.RootDirectory);
        RejectLink(DirectoryPath);
        if (!Directory.Exists(DirectoryPath)) return [];
        return Directory.EnumerateFiles(DirectoryPath, "*" + LocalPluginPackage.Extension)
            .Select(ReadInstalled)
            .OrderByDescending(plugin => plugin.Package is not null)
            .ThenByDescending(plugin => plugin.Id.Length > 0
                && string.Equals(plugin.Path, PackagePath(plugin.Id), StringComparison.OrdinalIgnoreCase))
            .ThenBy(plugin => plugin.Path, StringComparer.Ordinal)
            .ToArray();
    }

    private static InstalledPlugin ReadInstalled(string path)
    {
        string error;
        try
        {
            RejectLink(path);
            using var file = File.OpenRead(path);
            var package = LocalPluginPackage.Parse(file);
            return new(path, package.Manifest.Id, package, null);
        }
        catch (NotSupportedException ex) { error = ex.Message; }
        catch (InvalidDataException ex) { error = ex.Message; }
        catch (IOException) { error = "无法读取插件文件，请检查文件后重试。"; }
        catch (UnauthorizedAccessException) { error = "没有权限读取插件文件。"; }

        var name = Path.GetFileNameWithoutExtension(path);
        var candidate = name.StartsWith(Prefix, StringComparison.Ordinal) ? name[Prefix.Length..] : null;
        return new(path, LocalPluginPackage.IsId(candidate) ? candidate! : string.Empty, null, error);
    }

    private static LocalPluginInfo Describe(InstalledPlugin plugin, string? selected, bool duplicate = false)
    {
        var manifest = plugin.Package?.Manifest;
        var error = duplicate ? "已有相同标识的插件，已跳过。" : plugin.Error;
        return new(plugin.Id, manifest?.Name ?? Path.GetFileName(plugin.Path), manifest?.Version,
            !duplicate && plugin.Id == selected, error)
        {
            IsTool = manifest?.Type == LocalPluginPackage.ToolType,
            IsNaiwaRecycleBin = manifest?.Type == NaiwaRecycleBinPlugin.PackageType,
            StageManagerProfile = duplicate ? null : plugin.Package?.StageManagerProfile,
            CanRemove = !duplicate && plugin.Id.Length != 0,
        };
    }

    private string? ReadSelection()
    {
        try
        {
            RejectLink(paths.RootDirectory);
            RejectLink(DirectoryPath);
            RejectLink(SelectionPath);
            var file = new FileInfo(SelectionPath);
            if (!file.Exists || file.Length > 64) return null;
            var id = File.ReadAllText(SelectionPath);
            return LocalPluginPackage.IsId(id) ? id : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private void SaveSelection(string id)
    {
        CheckAtomicPaths(SelectionPath);
        AtomicFile.WriteAllText(SelectionPath, id);
    }

    private void ClearSelection()
    {
        if (Directory.Exists(DirectoryPath)) File.Delete(SelectionPath);
        AtomicFile.TryDelete(SelectionPath + AtomicFile.BackupSuffix);
    }

    private string PackagePath(string id) => Path.Combine(DirectoryPath, Prefix + id + LocalPluginPackage.Extension);

    private static void WritePackage(string destination, byte[] bytes, bool overwrite = true)
    {
        CheckAtomicPaths(destination);
        AtomicFile.WriteAllBytes(destination, bytes, overwrite);
    }

    private static void WritePackage(string destination, Stream contents, bool overwrite)
    {
        CheckAtomicPaths(destination);
        contents.Position = 0;
        AtomicFile.WriteFromStream(destination, contents, overwrite);
    }

    private static void CheckAtomicPaths(string path)
    {
        RejectLink(path);
        RejectLink(path + AtomicFile.TempSuffix);
        RejectLink(path + AtomicFile.BackupSuffix);
    }

    private static void RejectLink(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("GlassDesk 插件目录及其中的文件不能使用链接或联接点。");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }

    private static bool HasSameContent(string path, byte[] bytes)
    {
        if (!File.Exists(path)) return false;
        using var file = File.OpenRead(path);
        return file.Length == bytes.Length && SHA256.HashData(file).AsSpan().SequenceEqual(SHA256.HashData(bytes));
    }

    private static void MarkAsExternalExecutable(string path)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            // ZIP 备份可能没有保留原来的来源标记，交由 Windows 对外部程序执行检查。
            File.WriteAllText(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        }
        catch (IOException ex) when ((ex.HResult & 0xffff) is 1 or 50 or 123)
        {
            // 例如 FAT32 不支持备用数据流。
        }
    }

    private sealed record InstalledPlugin(string Path, string Id, LocalPluginPackage? Package, string? Error);
}
