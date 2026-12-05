using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassDesk.UI.Theming;

namespace GlassDesk.Settings;

public partial class SettingsWindow
{
    private void InitializeSettingsChrome()
    {
        var theme = ThemeService.Current;
        ApplySettingsColors(theme?.Palette.IsDark ?? true);
        if (theme is not null)
        {
            void RefreshColors(object? sender, EventArgs e) => ApplySettingsColors(theme.Palette.IsDark);
            theme.Changed += RefreshColors;
            Closed += (_, _) => theme.Changed -= RefreshColors;
        }
        PluginDetailsFlyout.OpenChanged += (_, _) =>
        {
            if (!PluginDetailsFlyout.IsOpen) RestorePluginDetailsContent();
        };
        SizeChanged += (_, _) => ResetSettingsFlyouts();
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is false) ResetSettingsFlyouts();
        };
    }

    private void ResetSettingsFlyouts()
    {
        ResetPageFlyout.Reset();
        PluginDetailsFlyout.Reset();
    }

    private void ApplySettingsColors(bool dark)
    {
        SetBrush("SettingsShell", "#161E29", "#E8EFF8");
        SetBrush("SettingsRail", "#18222F", "#F4F7FC");
        SetBrush("SettingsContent", "#131C27", "#F2F6FC");
        SetBrush("SettingsCard", "#1C2836", "#FFFFFF");
        SetBrush("SettingsTile", "#233140", "#F5F8FD");
        SetBrush("SettingsControlFill", "#263748", "#F1F5FB");
        SetBrush("SettingsControlHover", "#31465E", "#E3ECFA");
        SetBrush("SettingsOutline", "#38495D", "#CCD8E8");
        SetBrush("SettingsSelection", "#284260", "#DEEAFC");
        SetBrush("SettingsTrack", "#40546D", "#CFDAEB");
        SetBrush("SettingsTrackActive", "#669CE0", "#5082C6");
        SetBrush("SettingsText", "#F1F5FC", "#1C2E46");
        SetBrush("SettingsMuted", "#B7C5D7", "#4E6281");
        SetBrush("SettingsAccent", "#9DC8FF", "#245EB0");
        SetBrush("LiquidControlPopup", "#233142", "#FFFFFF");
        SetBrush("LiquidControlEdge", "#465971", "#CBD8EB");

        void SetBrush(string key, string darkColor, string lightColor)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? darkColor : lightColor));
            brush.Freeze();
            Resources[key] = brush;
        }
    }

    private void OnResetPageClick(object sender, RoutedEventArgs e)
    {
        if (_dataStore is null || !CanResetSelectedPage || SettingsPageList.SelectedItem is not string page) return;
        OpenResetConfirmation(ResetPageButton, page);
    }

    private void OnResetNaiwaPluginClick(object sender, RoutedEventArgs e)
    {
        if (_naiwaPluginAvailable && _dataStore is not null && sender is Button button)
            OpenResetConfirmation(button, "回收站", "奶娃回收站（桌宠）");
    }

    private void OpenResetConfirmation(Button button, string page, string? displayName = null)
    {
        var title = new TextBlock { Text = $"恢复「{displayName ?? page}」的默认设置？", FontSize = 19, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        title.SetResourceReference(TextBlock.ForegroundProperty, "SettingsText");
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        var explanation = new TextBlock
        {
            Text = "此分类中的自定义选项将恢复为默认值。",
            Margin = new Thickness(0, 7, 0, 16),
            TextWrapping = TextWrapping.Wrap,
        };
        explanation.SetResourceReference(TextBlock.ForegroundProperty, "SettingsMuted");
        var cancel = new Button { Content = "取消", MinWidth = 76, Margin = new Thickness(0, 0, 8, 0) };
        var restore = new Button { Content = "恢复默认", MinWidth = 92 };
        restore.SetResourceReference(StyleProperty, "SettingsAccentButton");
        cancel.Click += (_, _) => ResetPageFlyout.Dismiss();
        restore.Click += (_, _) => ResetPageFlyout.Dismiss(() => RestoreConfirmedPageDefaults(page));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(cancel);
        actions.Children.Add(restore);
        var panel = new StackPanel { Margin = new Thickness(12, 10, 12, 10) };
        panel.Children.Add(title);
        panel.Children.Add(explanation);
        panel.Children.Add(actions);
        button.ApplyTemplate();
        var chrome = button.Template.FindName("SpringChrome", button) as Border;
        ResetPageFlyout.Open(button, panel, cancel, preferredWidth: 374, anchorChrome: chrome);
    }

    private void OnSettingsPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || Keyboard.FocusedElement is ShortcutRecorder { IsRecording: true }) return;
        if (ResetPageFlyout.Dismiss() || PluginDetailsFlyout.Dismiss()) e.Handled = true;
    }
}
