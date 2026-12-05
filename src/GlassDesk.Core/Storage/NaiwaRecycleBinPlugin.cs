using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace GlassDesk.Core.Storage;

internal static class NaiwaRecycleBinPlugin
{
    internal const string Id = "glassdesk.naiwa-recycle-bin";
    internal const string PackageType = "naiwa-recycle-bin";
    internal const int MaxPackageBytes = 192 * 1024 * 1024;
    internal const string AssetsDirectoryName = "assets-v2.5.1";

    private static readonly Asset[] Assets = LoadAssets();

    internal static void Validate(ZipArchive zip, bool verifyContents)
    {
        if (zip.Entries.Count != Assets.Length + 3)
            throw new InvalidDataException("奶娃回收站插件的素材文件不完整或包含额外文件。");

        _ = LocalPluginPackage.RequiredEntry(zip, "LICENSE.txt", 64 * 1024);
        _ = LocalPluginPackage.RequiredEntry(zip, "NOTICE.txt", 64 * 1024);
        foreach (var asset in Assets)
        {
            var entry = GetAsset(zip, asset);
            if (verifyContents) CopyVerifiedAsset(entry, asset, Stream.Null);
        }
    }

    internal static bool HasCachedAssets(string directory)
    {
        foreach (var asset in Assets)
        {
            var file = new FileInfo(Path.Combine(directory, asset.Name));
            if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length != asset.Length)
                return false;
            using var contents = file.OpenRead();
            if (!HasExpectedHash(SHA256.HashData(contents), asset)) return false;
        }
        return true;
    }

    internal static void ExtractAssets(Stream package, string destination)
    {
        using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        foreach (var asset in Assets)
        {
            var entry = GetAsset(zip, asset);
            using var output = new FileStream(Path.Combine(destination, asset.Name), FileMode.CreateNew);
            CopyVerifiedAsset(entry, asset, output);
        }
    }

    internal static void RemoveCachedAssets(string directory)
    {
        if (!Directory.Exists(directory)) return;
        foreach (var asset in Assets)
            File.Delete(Path.Combine(directory, asset.Name));
        if (!Directory.EnumerateFileSystemEntries(directory).Any())
            Directory.Delete(directory);
    }

    private static ZipArchiveEntry GetAsset(ZipArchive zip, Asset asset)
    {
        var entry = LocalPluginPackage.RequiredEntry(zip, $"{AssetsDirectoryName}/{asset.Name}", asset.Length);
        if (entry.Length != asset.Length)
            throw new InvalidDataException($"奶娃回收站素材 {asset.Name} 的大小不正确。");
        return entry;
    }

    private static void CopyVerifiedAsset(ZipArchiveEntry entry, Asset asset, Stream output)
    {
        using var input = entry.Open();
        using var sha = SHA256.Create();
        using var hashing = new CryptoStream(output, sha, CryptoStreamMode.Write, leaveOpen: true);
        LocalPluginPackage.CopyEntry(input, hashing, asset.Length);
        hashing.FlushFinalBlock();
        if (!HasExpectedHash(sha.Hash!, asset))
            throw new InvalidDataException($"奶娃回收站素材 {asset.Name} 校验失败。");
    }

    private static bool HasExpectedHash(byte[] hash, Asset asset) =>
        Convert.ToHexString(hash).Equals(asset.Sha256, StringComparison.OrdinalIgnoreCase);

    private static Asset[] LoadAssets()
    {
        using var source = typeof(NaiwaRecycleBinPlugin).Assembly.GetManifestResourceStream("GlassDesk.NaiwaAssets.json")!;
        var manifest = JsonSerializer.Deserialize<AssetManifest>(source, JsonSerializerOptions.Web);
        return manifest!.Files;
    }

    private sealed record AssetManifest(Asset[] Files);
    private sealed record Asset(string Name, int Length, string Sha256);
}
