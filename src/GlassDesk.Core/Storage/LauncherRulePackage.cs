using System.IO.Compression;
using GlassDesk.Core.Models;

namespace GlassDesk.Core.Storage;

internal sealed record LauncherNameRule(string NameContains, string Category);

internal sealed record LauncherRulePackage(PluginManifest Manifest, LauncherNameRule[] Rules)
{
    internal LauncherClassificationResult? Classify(string displayName)
    {
        var match = Array.Find(Rules, rule => displayName.Contains(rule.NameContains, StringComparison.OrdinalIgnoreCase));
        return match is null ? null
            : new(match.Category, $"插件「{Manifest.Name}」匹配：{match.NameContains}", LauncherAppClassifier.CurrentRuleVersion);
    }

    internal static LauncherRulePackage Parse(ZipArchive zip, PluginManifest manifest)
    {
        var rules = LocalPluginPackage.ReadJson<LauncherNameRule[]>(zip, "rules.json");
        if (rules.Length is < 1 or > 256 || rules.Any(rule => rule is null
            || string.IsNullOrWhiteSpace(rule.NameContains) || rule.NameContains.Length > 100
            || !LauncherCategoryCatalog.All.Any(category => category.Id == rule.Category)))
        {
            throw new InvalidDataException("插件分类规则无效，请检查应用名称和分类。");
        }
        return new(manifest, rules);
    }
}
