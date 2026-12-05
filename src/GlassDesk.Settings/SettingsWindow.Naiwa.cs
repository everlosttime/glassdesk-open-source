using System.Windows;
using System.Windows.Controls;
using GlassDesk.Core.Models.Settings;
using GlassDesk.UI.Theming;

namespace GlassDesk.Settings;

public partial class SettingsWindow
{
    private bool _loadingNaiwaControls;
    private bool _naiwaPluginAvailable;
    private int _lastAudibleNaiwaVolume = 100;

    public bool NaiwaRuntimeAvailable { get; set; } = true;
    public Func<string, string?>? RunNaiwaAction { get; set; }
    public event EventHandler? NaiwaSettingsChanged;
    public event Action<bool>? NaiwaPluginAvailabilityChanged;

    public void ShowNaiwaStatus(string? status)
    {
        NaiwaStatus.Text = status ?? string.Empty;
        NaiwaStatus.Visibility = string.IsNullOrEmpty(status) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetNaiwaPluginAvailability(bool available, bool enableOnImport = false)
    {
        if (_naiwaPluginAvailable == available) return;
        _naiwaPluginAvailable = available;
        if (available && enableOnImport && _dataStore?.Settings.Current is { } current
            && !current.Appearance.NaiwaEnabled)
        {
            var snapshot = SettingsPageEditor.Clone(current);
            current.Appearance.NaiwaEnabled = true;
            SaveNaiwaPageSnapshot(snapshot);
        }
        LoadNaiwaControls();
        NaiwaPluginAvailabilityChanged?.Invoke(available);
    }

    private void LoadNaiwaControls()
    {
        if (_dataStore is not { } data) return;
        _loadingNaiwaControls = true;
        try
        {
            var current = data.Settings.Current;
            var options = current.NaiwaOptions ?? new NaiwaOptions();
            NaiwaEnabledCheck.IsEnabled = _naiwaPluginAvailable && NaiwaRuntimeAvailable;
            NaiwaEnabledCheck.IsChecked = _naiwaPluginAvailable && current.Appearance.NaiwaEnabled;
            NaiwaScaleSlider.Value = options.Scale;
            NaiwaVolumeSlider.Value = options.Volume;
            NaiwaSoundCheck.IsChecked = options.Sound;
            NaiwaRecycleCheck.IsChecked = options.Recycle;
            NaiwaAutoHideCheck.IsChecked = options.AutoHide;
            RefreshNaiwaMuteButton();
        }
        finally
        {
            _loadingNaiwaControls = false;
        }
        UpdatePluginRuntimeLabels();
    }

    private void OnNaiwaEnabledChanged(object sender, RoutedEventArgs e)
    {
        if (_loadingNaiwaControls || !_naiwaPluginAvailable || !NaiwaRuntimeAvailable || _dataStore is not { } data)
            return;

        var enabled = NaiwaEnabledCheck.IsChecked == true;
        if (enabled == data.Settings.Current.Appearance.NaiwaEnabled) return;

        var snapshot = SettingsPageEditor.Clone(data.Settings.Current);
        data.Settings.Current.Appearance.NaiwaEnabled = enabled;
        SaveNaiwaPageSnapshot(snapshot);
    }

    private void OnNaiwaOptionsChanged(object sender, RoutedEventArgs e)
    {
        if (_loadingNaiwaControls || !_naiwaPluginAvailable || _dataStore is not { } data) return;
        var current = data.Settings.Current;
        var snapshot = SettingsPageEditor.Clone(current);
        current.NaiwaOptions = new NaiwaOptions
        {
            Scale = (int)Math.Round(NaiwaScaleSlider.Value),
            Volume = (int)Math.Round(NaiwaVolumeSlider.Value),
            Sound = NaiwaSoundCheck.IsChecked == true,
            Recycle = NaiwaRecycleCheck.IsChecked == true,
            AutoHide = NaiwaAutoHideCheck.IsChecked == true,
        };
        SaveNaiwaPageSnapshot(snapshot);
        RefreshNaiwaMuteButton();
    }

    private void SaveNaiwaPageSnapshot(GlassDeskSettings snapshot)
    {
        SavePageSnapshot(snapshot, "回收站", NaiwaSettingsStatus);
        SyncNaiwaAppearance();
        UpdatePluginRuntimeLabels();
    }

    private void SyncNaiwaAppearance()
    {
        // Reset and rollback can replace the Appearance object.
        var appearance = _dataStore!.Settings.Current.Appearance;
        if (ThemeService.Current is { } theme && !ReferenceEquals(theme.Appearance, appearance))
            theme.Update(appearance);
    }

    private void RefreshNaiwaMuteButton()
    {
        var volume = (int)Math.Round(NaiwaVolumeSlider.Value);
        if (volume > 0) _lastAudibleNaiwaVolume = volume;
        NaiwaMuteButton.Content = volume == 0 ? "取消静音" : "静音";
    }

    private void OnNaiwaMuteClick(object sender, RoutedEventArgs e)
    {
        NaiwaVolumeSlider.Value = NaiwaVolumeSlider.Value == 0 ? _lastAudibleNaiwaVolume : 0;
    }

    private void OnNaiwaActionClick(object sender, RoutedEventArgs e)
    {
        if (_dataStore is null || sender is not Button { Tag: string action }) return;
        NaiwaSettingsStatus.Text = RunNaiwaAction is { } run
            ? run(action) ?? string.Empty
            : "回收站运行服务未连接。";
    }

}
