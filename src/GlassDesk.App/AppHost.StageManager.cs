using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using GlassDesk.Core.Models.Settings;
using GlassDesk.Core.Storage;
using GlassDesk.Platform;
using GlassDesk.Platform.Displays;
using GlassDesk.UI.Theming;

namespace GlassDesk.App;

internal sealed partial class AppHost
{
    private StageManager? _stageManager;
    private StageParking? _stageParking;
    private StageManagerPluginProfile? _stageManagerProfile;
    private bool StageManagerIsEnabled => _stageManagerProfile is not null && _data?.Settings.Current.StageManagerEnabled == true;

    private void InitializeStageManager()
    {
        if (_data is null) return;
        _stageParking = new StageParking(Path.Combine(_data.Paths.RootDirectory, "stage-window-recovery.json"));
        _stageParking.Recover();
        try { _data.Plugins.MigrateLegacyStageManager(_data.Settings); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or StorageException)
        { Trace.TraceWarning("迁移前台调度插件失败：{0}", error.Message); }
        try { OnStageManagerPluginChanged(_data.Plugins.ReadStageManagerProfile()); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { Trace.TraceWarning("读取前台调度插件失败：{0}", error.Message); }
    }

    private void OnStageManagerPluginChanged(StageManagerPluginProfile? profile)
    {
        if (_shuttingDown || _disposed || _stageManagerProfile == profile) return;
        _stageManagerProfile = profile;
        if (StageManagerIsEnabled)
        {
            StartStageManager();
            if (_stageManager is not null) _stageManager.EdgeRevealDelayMs = profile!.EdgeRevealDelayMs;
        }
        else StopStageManager();
        if (_interaction?.RefreshStageManagerShortcut(StageManagerIsEnabled) is { } warning)
            ReportInteractionError(warning);
    }

    private string? SetStageManagerEnabled(bool enabled)
    {
        if (_data is null || _shuttingDown) return "前台调度暂不可用。";
        if (enabled && _stageManagerProfile is null) return "请先导入前台调度插件。";
        var settings = _data.Settings.Current;
        var previous = settings.StageManagerEnabled;
        var previousMigration = settings.StageManagerPluginMigrated;
        if (enabled == previous) return null;
        try
        {
            settings.StageManagerEnabled = enabled;
            settings.StageManagerPluginMigrated = true;
            _data.Settings.Save();
        }
        catch (Exception error)
        {
            settings.StageManagerEnabled = previous;
            settings.StageManagerPluginMigrated = previousMigration;
            return "无法保存前台调度设置：" + error.Message;
        }
        if (enabled) StartStageManager();
        else StopStageManager();
        return _interaction?.RefreshStageManagerShortcut(StageManagerIsEnabled);
    }

    private void StartStageManager()
    {
        if (_stageParking is null || _stageManager is not null || _stageManagerProfile is not { } profile) return;
        _stageManager = new StageManager(_application.Dispatcher, _stageParking, LeftDockBounds,
            () => ThemeService.Current?.AnimationsEnabled != false && SystemParameters.ClientAreaAnimation)
        {
            EdgeRevealDelayMs = profile.EdgeRevealDelayMs,
        };
        _stageManager.SetPaused(_performance?.IsSuppressionRequested == true || _windowTopmostSessionSuspended);
    }

    private void ToggleStageWindowSelection()
    {
        if (StageManagerIsEnabled) ToggleWindowSelection(stage: true);
    }

    private string? DescribeStageTarget(WindowTopmostTarget target) =>
        _stageManager?.IsSelected(target) == true ? "点击移出前台调度"
            : target.IsTopmost ? null : "点击加入前台调度";

    private void OnStageWindowSelected(WindowTopmostTarget target)
    {
        if (!CanSelectWindowTopmost || !StageManagerIsEnabled) return;
        var result = _stageManager?.ToggleSelection(target);
        if (result is null)
        {
            const string error = "这个窗口暂时无法加入前台调度。";
            ReportInteractionError(error);
            _windowTopmostPicker?.ShowFeedback(error, isError: true);
            return;
        }
        _windowTopmostPicker?.ShowFeedback(result == true ? "窗口已加入前台调度" : "窗口已移出前台调度");
    }

    private PixelRect? LeftDockBounds() =>
        _dock is { IsVisible: true } dock && _data?.Settings.Current.Dock.Placement == DockPlacement.LeftCenter
            ? DisplayService.GetWindowPixelBounds(new WindowInteropHelper(dock).Handle) : null;

    private void StopStageManager()
    {
        if (_pickingStageWindow && _windowTopmostPicker?.IsSelecting == true)
            _windowTopmostPicker.Cancel();
        _stageManager?.Dispose();
        _stageManager = null;
    }
}
