using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using GlassDesk.Core.Models.Settings;
using GlassDesk.Core.Storage;
using GlassDesk.Platform.Shell;
using Microsoft.Win32;

namespace GlassDesk.Settings;

public partial class SettingsWindow
{
    private bool _pluginOperationPending;
    private PluginRow[] _pluginRows = [];
    private ContentControl? _pluginDetailsSource;
    private FrameworkElement? _pluginDetailsContent;

    private void RefreshPlugins(string? message = null, bool enableNewNaiwa = false)
    {
        if (_pluginOperationPending || _dataStore?.Plugins is not { } plugins) return;
        PluginPanel.IsEnabled = true;
        try
        {
            var installed = plugins.List();
            SetDesktopNoteAvailability(installed.Any(DesktopNotesPlugin.SupportsShortcut));
            SetNaiwaPluginAvailability(installed.Any(plugin => plugin.IsNaiwaRecycleBin && plugin.Error is null),
                enableNewNaiwa);
            SetStageManagerProfile(installed.FirstOrDefault(plugin => plugin.StageManagerProfile is not null)?.StageManagerProfile);
            if (!_pluginRows.Select(row => row.Plugin).SequenceEqual(installed))
            {
                ResetSettingsFlyouts();
                _pluginRows = installed.Select(plugin => new PluginRow(plugin)).ToArray();
                InstalledPlugins.ItemsSource = _pluginRows;
            }
            UpdatePluginRuntimeLabels();
            var ready = installed.Count(plugin => plugin.Error is null);
            ExportPluginsButton.IsEnabled = ready > 0;
            PluginsStatus.Text = message ?? (installed.Count == 0 ? "还没有本地插件。" : $"已识别 {ready} 个可用插件。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetDesktopNoteAvailability(false);
            SetNaiwaPluginAvailability(false);
            SetStageManagerProfile(null);
            ResetSettingsFlyouts();
            _pluginRows = [];
            InstalledPlugins.ItemsSource = null;
            ExportPluginsButton.IsEnabled = false;
            PluginsStatus.Text = $"无法读取插件目录：{ex.Message}";
        }
    }

    private async void OnExportPluginsClick(object sender, RoutedEventArgs e)
    {
        var picker = new SaveFileDialog
        {
            Title = "保存 GlassDesk 插件备份",
            Filter = "GlassDesk 插件备份 (*.gdplugins)|*.gdplugins",
            DefaultExt = ".gdplugins",
            FileName = $"GlassDesk-插件备份-{DateTime.Now:yyyy-MM-dd}",
        };
        if (picker.ShowDialog(this) != true) return;
        var destination = picker.FileName;
        await RunPluginOperationAsync(plugins =>
        {
            var result = plugins.ExportBackup(destination);
            var skipped = result.Unavailable == 0 ? string.Empty : $" 已跳过 {result.Unavailable} 个重复或无法读取的插件。";
            return $"已导出 {result.Exported} 个插件。{skipped}";
        });
    }

    private async void OnImportPluginsClick(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog
        {
            Title = "选择 GlassDesk 插件或备份",
            Filter = "GlassDesk 插件或备份 (*.gdplugin;*.gdplugins)|*.gdplugin;*.gdplugins",
        };
        if (picker.ShowDialog(this) != true) return;
        await ImportPluginsAsync(picker.FileName);
    }

    private Task ImportPluginsAsync(string source) => RunPluginOperationAsync(plugins =>
    {
        if (string.Equals(Path.GetExtension(source), ".gdplugins", StringComparison.OrdinalIgnoreCase))
        {
            var result = plugins.ImportBackup(source);
            var existing = result.Existing == 0 ? string.Empty : $" 已保留本机已有的 {result.Existing} 个插件。";
            return $"已恢复 {result.Imported} 个插件。{existing}";
        }

        var plugin = plugins.Import(source);
        return $"已导入「{plugin.Name}」。";
    }, enableNewNaiwa: true);

    private async void OnOpenPluginsFolderClick(object sender, RoutedEventArgs e)
    {
        await RunPluginOperationAsync(plugins =>
        {
            plugins.EnsureDirectory();
            using var process = Process.Start(new ProcessStartInfo(plugins.DirectoryPath) { UseShellExecute = true });
            return "把 .gdplugin 文件放入此文件夹，返回设置即可看到。";
        });
    }

    private async void OnUsePluginClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PluginRow { Plugin: var plugin } } anchor) return;
        var settingsHost = plugin switch
        {
            { StageManagerProfile: not null } => StageManagerSettingsHost,
            { IsNaiwaRecycleBin: true } => NaiwaSettingsHost,
            _ when DesktopNotesPlugin.SupportsShortcut(plugin) => DesktopNotesSettingsHost,
            _ => null,
        };
        if (settingsHost is not null)
        {
            OpenPluginDetails(anchor, settingsHost);
            return;
        }
        await RunPluginOperationAsync(plugins =>
        {
            if (plugin.IsTool)
            {
                PluginToolLauncher.Start(plugins.PrepareTool(plugin.Id));
                return $"已打开「{plugin.Name}」。";
            }

            plugins.Select(plugin.IsSelected ? null : plugin.Id);
            return plugin.IsSelected ? "已停用分类插件。" : $"已启用「{plugin.Name}」，可在启动台设置中预览整理效果。";
        });
    }

    private void OpenPluginDetails(Button anchor, ContentControl source)
    {
        ResetSettingsFlyouts();
        if (source.Content is not FrameworkElement content) return;
        source.Content = null;
        _pluginDetailsSource = source;
        _pluginDetailsContent = content;
        var initialFocus = source == StageManagerSettingsHost ? StageManagerCheck
            : source == NaiwaSettingsHost ? NaiwaEnabledCheck : (FrameworkElement)NewDesktopNoteHotkeyBox;
        anchor.ApplyTemplate();
        var chrome = anchor.Template.FindName("SpringChrome", anchor) as Border;
        if (!PluginDetailsFlyout.Open(anchor, content, initialFocus, preferredWidth: 450, anchorChrome: chrome, viewportInset: 10))
            RestorePluginDetailsContent();
    }

    private void RestorePluginDetailsContent()
    {
        if (_pluginDetailsSource is null) return;
        NewDesktopNoteHotkeyBox.CancelRecording();
        SelectStageWindowHotkeyBox.CancelRecording();
        _pluginDetailsSource.Content = _pluginDetailsContent;
        _pluginDetailsSource = null;
        _pluginDetailsContent = null;
    }

    private void OnPluginDetailsCloseClick(object sender, RoutedEventArgs e) => PluginDetailsFlyout.Dismiss();

    private async void OnOpenDesktopNotesClick(object sender, RoutedEventArgs e)
    {
        await RunPluginOperationAsync(plugins =>
        {
            var runtime = plugins.GetToolRuntimeDirectory(DesktopNotesPlugin.Id);
            if (DesktopNoteShortcutChannel.TryRequestShowNotes(runtime)) return "已显示正在运行的桌面便签。";
            PluginToolLauncher.Start(plugins.PrepareTool(DesktopNotesPlugin.Id));
            return "已打开桌面便签。";
        });
        DesktopNotesPluginStatus.Text = PluginsStatus.Text;
    }

    private void UpdatePluginRuntimeLabels()
    {
        if (_dataStore is not { } data) return;
        foreach (var row in _pluginRows)
            row.UpdateRuntimeStatus(data.Settings.Current);
    }

    private async void OnRemovePluginClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PluginRow { Plugin: var plugin } }) return;
        if (MessageBox.Show(this, $"要移除「{plugin.Name}」吗？", "移除插件",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        await RunPluginOperationAsync(plugins =>
        {
            plugins.Remove(plugin.Id);
            return $"已移除「{plugin.Name}」。";
        });
    }

    private async Task RunPluginOperationAsync(Func<LocalPluginStore, string> operation, bool enableNewNaiwa = false)
    {
        if (_pluginOperationPending || _dataStore?.Plugins is not { } plugins) return;
        _pluginOperationPending = true;
        PluginPanel.IsEnabled = false;
        DeleteUserDataButton.IsEnabled = false;
        RestoreBackupButton.IsEnabled = false;
        PluginsStatus.Text = "正在处理插件…";
        string message;
        try
        {
            message = await Task.Run(() => operation(plugins));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException
            or StorageException or NotSupportedException or Win32Exception)
        {
            message = $"插件操作失败：{ex.Message}";
            enableNewNaiwa = false;
        }
        finally
        {
            _pluginOperationPending = false;
            DeleteUserDataButton.IsEnabled = _dataStore is not null;
            RestoreBackupButton.IsEnabled = _dataStore is not null;
        }
        RefreshPlugins(message, enableNewNaiwa);
    }

    private sealed class PluginRow(LocalPluginInfo plugin) : INotifyPropertyChanged
    {
        private string _runtimeStatus = "";
        public LocalPluginInfo Plugin { get; } = plugin;
        public string Title => Plugin.Name;
        public string VersionLabel => Plugin.Version is { } version ? $"v{version}" : "";
        public string Status => Plugin.Error ?? _runtimeStatus;
        public string ActionLabel => Plugin.IsNaiwaRecycleBin || Plugin.StageManagerProfile is not null || DesktopNotesPlugin.SupportsShortcut(Plugin)
            ? "设置" : Plugin.IsTool ? "运行" : Plugin.IsSelected ? "停用" : "启用";
        public string ActionName => ActionLabel + " " + Plugin.Name;
        public string RemoveName => "移除 " + Plugin.Name;
        public Visibility ActionVisibility => Plugin.Error is null || Plugin.IsSelected ? Visibility.Visible : Visibility.Collapsed;
        public Visibility RemoveVisibility => Plugin.CanRemove ? Visibility.Visible : Visibility.Collapsed;
        public event PropertyChangedEventHandler? PropertyChanged;

        public void UpdateRuntimeStatus(GlassDeskSettings settings)
        {
            var next = Plugin switch
            {
                { StageManagerProfile: not null } => settings.StageManagerEnabled ? "窗口分组 · 已启用" : "窗口分组 · 未启用",
                { IsNaiwaRecycleBin: true } => settings.Appearance.NaiwaEnabled ? "桌面回收站 · 已启用" : "桌面回收站 · 未启用",
                _ when DesktopNotesPlugin.SupportsShortcut(Plugin) => "便签与新建快捷键",
                { IsTool: true } => "独立工具",
                _ => Plugin.IsSelected ? "启动台分类 · 已启用" : "启动台分类 · 未启用",
            };
            if (_runtimeStatus == next) return;
            _runtimeStatus = next;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
        }
    }
}
