using System.Buffers;
using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Text.Json;

namespace GlassDesk.Core.Storage;

internal sealed record PluginManifest(int FormatVersion, string Id, string Name, string Version, string Type);

internal sealed record LocalPluginPackage(PluginManifest Manifest, LauncherRulePackage? LauncherRules,
    StageManagerPluginProfile? StageManagerProfile = null)
{
    internal const string Extension = ".gdplugin";
    internal const int MaxPackageBytes = 32 * 1024 * 1024;
    private const int MaxRulePackageBytes = 128 * 1024;
    private const string ManifestName = "manifest.json";
    private const string ToolName = "tool.exe";
    internal const string LauncherRulesType = "launcher-rules";
    internal const string ToolType = "tool";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 8,
    };

    internal static bool IsId(string? id) => id is { Length: >= 3 and <= 64 }
        && char.IsAsciiLetterLower(id[0])
        && id.Split('.').All(part => part.Length > 0
            && part.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-'));

    internal static LocalPluginPackage Parse(Stream stream, bool validatePayload = false)
    {
        if (stream.Length is <= 0 or > NaiwaRecycleBinPlugin.MaxPackageBytes)
            throw new InvalidDataException("插件包为空或超出大小限制。");
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var manifest = ReadJson<PluginManifest>(zip, ManifestName);
        if (!IsId(manifest.Id) || string.IsNullOrWhiteSpace(manifest.Name) || manifest.Name.Length > 80
            || manifest.Name.Any(char.IsControl) || !Version.TryParse(manifest.Version, out var version)
            || version.Build < 0 || version.Revision >= 0)
        {
            throw new InvalidDataException("插件名称、标识或版本无效。");
        }

        if (manifest.FormatVersion != 1 || manifest.Type is not
            (LauncherRulesType or ToolType or NaiwaRecycleBinPlugin.PackageType or StageManagerPlugin.PackageType))
            throw new NotSupportedException("当前版本的 GlassDesk 不支持这个插件格式或类型。");

        if ((manifest.Id == NaiwaRecycleBinPlugin.Id) != (manifest.Type == NaiwaRecycleBinPlugin.PackageType))
            throw new InvalidDataException("奶娃回收站插件的标识或类型无效。");
        if ((manifest.Id == StageManagerPlugin.Id) != (manifest.Type == StageManagerPlugin.PackageType))
            throw new InvalidDataException("前台调度插件的标识或类型无效。");
        if (manifest.Type == NaiwaRecycleBinPlugin.PackageType)
        {
            NaiwaRecycleBinPlugin.Validate(zip, validatePayload);
            return new(manifest, null);
        }

        if (stream.Length > MaxPackageBytes)
            throw new InvalidDataException("插件包须小于或等于 32 MB。");
        if (zip.Entries.Count != 2)
            throw new InvalidDataException("插件包应包含清单和一个插件文件。");

        if (manifest.Type == LauncherRulesType)
        {
            if (stream.Length > MaxRulePackageBytes)
                throw new InvalidDataException("启动台分类插件包须小于或等于 128 KB。");
            return new(manifest, LauncherRulePackage.Parse(zip, manifest));
        }

        if (manifest.Type == StageManagerPlugin.PackageType)
        {
            if (stream.Length > StageManagerPlugin.MaxPackageBytes)
                throw new InvalidDataException("前台调度插件包须小于或等于 128 KB。");
            return new(manifest, null, StageManagerPlugin.ReadProfile(zip));
        }

        var tool = RequiredEntry(zip, ToolName, MaxPackageBytes);
        if (validatePayload)
        {
            _ = ReadTool(tool);
        }
        else
        {
            using var file = tool.Open();
            if (file.ReadByte() != 'M' || file.ReadByte() != 'Z')
                throw new InvalidDataException("插件工具不是有效的 Windows 程序。");
        }
        return new(manifest, null);
    }

    internal static byte[] ReadTool(Stream package)
    {
        using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        return ReadTool(RequiredEntry(zip, ToolName, MaxPackageBytes));
    }

    private static byte[] ReadTool(ZipArchiveEntry entry)
    {
        var bytes = ReadEntry(entry, MaxPackageBytes);
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var image = new PEReader(stream);
            if (!image.PEHeaders.IsExe || image.PEHeaders.PEHeader is null)
                throw new BadImageFormatException();
        }
        catch (BadImageFormatException ex)
        {
            throw new InvalidDataException("插件工具不是有效的 Windows 程序。", ex);
        }
        return bytes;
    }

    internal static T ReadJson<T>(ZipArchive zip, string name)
    {
        const int maxJsonBytes = 64 * 1024;
        var bytes = ReadEntry(RequiredEntry(zip, name, maxJsonBytes), maxJsonBytes);
        try
        {
            // 制作插件时，常见 Windows 编辑器会在 UTF-8 文件开头加 BOM。
            ReadOnlySpan<byte> json = bytes;
            if (json.StartsWith(new byte[] { 0xef, 0xbb, 0xbf })) json = json[3..];
            return JsonSerializer.Deserialize<T>(json, JsonOptions)
                ?? throw new InvalidDataException($"插件中的 {name} 没有内容。");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"插件中的 {name} 不是有效的 JSON。", ex);
        }
    }

    internal static ZipArchiveEntry RequiredEntry(ZipArchive zip, string name, int maxSize)
    {
        var matches = zip.Entries.Where(entry => entry.FullName == name).ToArray();
        if (matches.Length != 1 || matches[0].Length <= 0 || matches[0].Length > maxSize)
            throw new InvalidDataException($"插件中的 {name} 缺失、重复或大小无效。");
        return matches[0];
    }

    internal static byte[] ReadEntry(ZipArchiveEntry entry, int maxSize)
    {
        if (entry.Length <= 0 || entry.Length > maxSize)
            throw new InvalidDataException($"备份中的 {entry.Name} 大小无效。");
        using var file = entry.Open();
        var bytes = new byte[(int)entry.Length];
        file.ReadExactly(bytes);
        if (file.ReadByte() != -1)
            throw new InvalidDataException($"备份中的 {entry.Name} 大小无效。");
        return bytes;
    }

    internal static void CopyEntry(Stream input, Stream output, long length)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(128 * 1024);
        try
        {
            while (length > 0)
            {
                var block = buffer.AsSpan(0, (int)Math.Min(length, buffer.Length));
                input.ReadExactly(block);
                output.Write(block);
                length -= block.Length;
            }
            if (input.ReadByte() != -1)
                throw new InvalidDataException("压缩条目的实际大小与记录不一致。");
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
