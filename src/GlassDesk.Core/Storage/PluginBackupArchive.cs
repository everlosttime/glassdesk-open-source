using System.IO.Compression;
using System.Text.Json;

namespace GlassDesk.Core.Storage;

internal sealed record PluginBackupManifest(int FormatVersion, string? ActiveRulesId);
internal sealed record PluginBackupItem(PluginManifest Manifest, Stream Contents);

internal sealed class PluginBackupArchive : IDisposable
{
    internal const string Extension = ".gdplugins";
    private const int MaxPackages = 128;
    private const int MaxOtherPayloadBytes = 128 * 1024 * 1024;
    private const string ManifestName = "backup.json";
    private const int MaxArchiveBytes = MaxOtherPayloadBytes + NaiwaRecycleBinPlugin.MaxPackageBytes + 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly List<PluginBackupItem> _items = [];
    private long _otherBytes;

    internal string? ActiveRulesId { get; set; }
    internal IReadOnlyList<PluginBackupItem> Items => _items;

    internal void AddInstalledPackage(string path, PluginManifest expected)
    {
        var contents = File.OpenRead(path);
        try
        {
            CheckPackageSize(expected.Id, contents.Length);
            AddPackage(expected.Id, contents, expected);
        }
        catch
        {
            contents.Dispose();
            throw;
        }
    }

    internal void Write(string path)
    {
        var destination = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(destination)!;
        var temporary = Path.Combine(directory, $".glassdesk-plugins-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
                {
                    using (var header = zip.CreateEntry(ManifestName).Open())
                        JsonSerializer.Serialize(header, new PluginBackupManifest(1, ActiveRulesId), JsonOptions);

                    foreach (var item in Items.OrderBy(item => item.Manifest.Id, StringComparer.Ordinal))
                    {
                        // 每个插件已经是 ZIP，原样保存即可。
                        using var entry = zip.CreateEntry(item.Manifest.Id + LocalPluginPackage.Extension,
                            CompressionLevel.NoCompression).Open();
                        item.Contents.Position = 0;
                        item.Contents.CopyTo(entry);
                    }
                }
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            AtomicFile.TryDelete(temporary);
        }
    }

    internal static PluginBackupArchive Read(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length is <= 0 or > MaxArchiveBytes)
            throw new InvalidDataException("插件备份文件为空或超出大小限制。");

        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        if (zip.Entries.Count is < 2 or > MaxPackages + 1)
            throw new InvalidDataException("插件备份里的插件数量无效。");
        var manifest = LocalPluginPackage.ReadJson<PluginBackupManifest>(zip, ManifestName);
        if (manifest.FormatVersion != 1)
            throw new NotSupportedException("当前版本的 GlassDesk 不支持这个插件备份格式。");

        var backup = new PluginBackupArchive { ActiveRulesId = manifest.ActiveRulesId };
        var ids = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            foreach (var entry in zip.Entries)
            {
                if (entry.FullName == ManifestName) continue;
                if (!entry.FullName.EndsWith(LocalPluginPackage.Extension, StringComparison.Ordinal))
                    throw new InvalidDataException("插件备份中包含无法识别的文件。");
                var id = entry.FullName[..^LocalPluginPackage.Extension.Length];
                if (!LocalPluginPackage.IsId(id) || !ids.Add(id))
                    throw new InvalidDataException("插件备份中包含重复或无效的插件标识。");
                backup.AddPackedPackage(id, entry);
            }

            if (backup.ActiveRulesId is { } activeId && !backup.Items.Any(item =>
                    item.Manifest.Id == activeId && item.Manifest.Type == LocalPluginPackage.LauncherRulesType))
                throw new InvalidDataException("插件备份中的启用记录无效。");
            return backup;
        }
        catch
        {
            backup.Dispose();
            throw;
        }
    }

    private void AddPackedPackage(string id, ZipArchiveEntry entry)
    {
        CheckPackageSize(id, entry.Length);
        var path = Path.Combine(Path.GetTempPath(), $"glassdesk-plugin-{Guid.NewGuid():N}.tmp");
        var contents = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
            bufferSize: 128 * 1024, FileOptions.DeleteOnClose);
        try
        {
            using var input = entry.Open();
            LocalPluginPackage.CopyEntry(input, contents, entry.Length);
            contents.Position = 0;
            AddPackage(id, contents);
        }
        catch
        {
            contents.Dispose();
            throw;
        }
    }

    private void AddPackage(string id, Stream contents, PluginManifest? expected = null)
    {
        var manifest = LocalPluginPackage.Parse(contents, validatePayload: true).Manifest;
        if (expected is not null && manifest != expected)
            throw new IOException("插件目录正在变化，请稍后再导出。");
        if (manifest.Id != id)
            throw new InvalidDataException("插件备份中的文件名与插件标识不一致。");
        _items.Add(new(manifest, contents));
        if (id != NaiwaRecycleBinPlugin.Id) _otherBytes += contents.Length;
    }

    private void CheckPackageSize(string id, long length)
    {
        var limit = id == NaiwaRecycleBinPlugin.Id
            ? NaiwaRecycleBinPlugin.MaxPackageBytes : LocalPluginPackage.MaxPackageBytes;
        if (length <= 0 || length > limit || _items.Count >= MaxPackages)
            throw new InvalidDataException("插件备份中的插件数量或大小超出限制。");
        if (id != NaiwaRecycleBinPlugin.Id && _otherBytes + length > MaxOtherPayloadBytes)
            throw new InvalidDataException("除奶娃回收站外，插件备份的插件包合计最多 128 MB。");
    }

    public void Dispose()
    {
        foreach (var item in _items) item.Contents.Dispose();
        _items.Clear();
    }
}
