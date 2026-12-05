using System.Windows;
using GlassDesk.Core.Storage;

namespace GlassDesk.Settings;

public partial class SettingsWindow
{
    private bool _loadingStageManager = true;
    private StageManagerPluginProfile? _stageManagerProfile;
    public Func<bool, string?>? StageManagerApply { get; set; }
    public Action? StageWindowSelectionRequested { get; set; }
    public event Action<StageManagerPluginProfile?>? StageManagerPluginChanged;

    private bool StageManagerShortcutAvailable => _stageManagerProfile is not null && _dataStore?.Settings.Current.StageManagerEnabled == true;

    private void SetStageManagerProfile(StageManagerPluginProfile? profile)
    {
        if (_stageManagerProfile == profile) return;
        _stageManagerProfile = profile;
        if (profile is null) SelectStageWindowHotkeyBox.CancelRecording();
        StageManagerPluginChanged?.Invoke(profile);
        LoadStageManagerControl();
    }

    private void OnSelectStageWindowClick(object sender, RoutedEventArgs e) => StageWindowSelectionRequested?.Invoke();

    public void LoadStageManagerControl(string? status = null)
    {
        _loadingStageManager = true;
        try
        {
            StageManagerCheck.IsChecked = StageManagerShortcutAvailable;
            StageManagerCheck.IsEnabled = _dataStore is not null && _stageManagerProfile is not null && StageManagerApply is not null;
            SelectStageWindowButton.IsEnabled = StageManagerShortcutAvailable && StageWindowSelectionRequested is not null;
            SelectStageWindowHotkeyBox.IsEnabled = _stageManagerProfile is not null && InteractionSettingsApply is not null;
            StageManagerStatus.Text = status ?? "";
        }
        finally { _loadingStageManager = false; }
        UpdatePluginRuntimeLabels();
    }

    private void OnStageManagerChanged(object sender, RoutedEventArgs e)
    {
        if (_loadingStageManager || _dataStore is null || _stageManagerProfile is null || StageManagerApply is null) return;
        LoadStageManagerControl(StageManagerApply(StageManagerCheck.IsChecked == true));
    }
}
