using System.IO.Compression;

namespace GlassDesk.Core.Storage;

public sealed record StageManagerPluginProfile(int EdgeRevealDelayMs);

public static class StageManagerPlugin
{
    public const string Id = "glassdesk.stage-manager";
    internal const string PackageType = "stage-manager";
    internal const int MaxPackageBytes = 128 * 1024;
    private const string ProfileName = "stage-manager.json";

    internal static StageManagerPluginProfile ReadProfile(ZipArchive zip)
    {
        var profile = LocalPluginPackage.ReadJson<StageManagerPluginProfile>(zip, ProfileName);
        if (profile.EdgeRevealDelayMs is < 45 or > 800)
            throw new InvalidDataException("前台调度的屏幕边缘触发时间无效。");
        return profile;
    }

    internal static MemoryStream CreateBundledPackage()
    {
        var package = new MemoryStream();
        using (var zip = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in new[] { "manifest.json", ProfileName })
            {
                using var input = typeof(StageManagerPlugin).Assembly.GetManifestResourceStream("GlassDesk.StageManager." + name)!;
                using var entry = zip.CreateEntry(name).Open();
                input.CopyTo(entry);
            }
        }
        package.Position = 0;
        return package;
    }
}
