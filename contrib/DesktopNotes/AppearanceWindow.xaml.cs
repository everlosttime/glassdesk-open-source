using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace GlassDesk.DesktopNotes;

public partial class AppearanceWindow : Window
{
    private readonly bool locked;

    internal AppearanceWindow(NoteState state, NoteWindow owner, Button anchor)
    {
        locked = state.Locked;
        NoteWidth = state.Width;
        NoteHeight = state.Height;
        Result = state.Style;
        InitializeComponent();
        PrepareMorph(owner, anchor);
        BackgroundValue.Text = state.Style.Background;
        ForegroundValue.Text = state.Style.Foreground;
        FontValue.Text = state.Style.FontFamily;
        FontSizeValue.Text = AsText(state.Style.FontSize);
        TransparencyValue.Value = 100 - state.Style.Opacity;
        TopmostCheck.IsChecked = state.Style.Topmost;
        WidthValue.Text = AsText(state.Width);
        HeightValue.Text = AsText(state.Height);
        WidthValue.IsEnabled = !locked;
        HeightValue.IsEnabled = !locked;
        if (locked)
        {
            ToolTipService.SetShowOnDisabled(WidthValue, true);
            ToolTipService.SetShowOnDisabled(HeightValue, true);
            WidthValue.ToolTip = HeightValue.ToolTip = "解锁便签后可调整大小";
        }
    }

    internal NoteStyle Result { get; private set; }
    internal double NoteWidth { get; private set; }
    internal double NoteHeight { get; private set; }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        var background = NoteStyle.NormalizeColor(BackgroundValue.Text);
        var foreground = NoteStyle.NormalizeColor(ForegroundValue.Text);
        if (background is null || foreground is null)
        {
            ShowFeedback("请选择颜色，或输入 #RRGGBB 格式的颜色值。");
            return;
        }

        if (!TryRange(FontSizeValue.Text, NoteStyle.MinFontSize, NoteStyle.MaxFontSize, out var fontSize))
        {
            ShowFeedback("字号请输入 10 到 48 之间的数值。");
            return;
        }

        if (!locked)
        {
            if (!TryRange(WidthValue.Text, NoteState.MinWidth, NoteState.MaxWidth, out var width)
                || !TryRange(HeightValue.Text, NoteState.MinHeight, NoteState.MaxHeight, out var height))
            {
                ShowFeedback("宽度请输入 260–1100，高度请输入 178–900。");
                return;
            }
            NoteWidth = width;
            NoteHeight = height;
        }

        Result = new NoteStyle
        {
            Background = background,
            Foreground = foreground,
            Opacity = 100 - (int)TransparencyValue.Value,
            FontSize = fontSize,
            FontFamily = FontValue.Text,
            Topmost = TopmostCheck.IsChecked == true,
        };
        Result.Normalize();
        CloseWithMorph(true);
    }

    private void OnColorChanged(object sender, TextChangedEventArgs e)
    {
        if (BackgroundSwatch is not null && NoteStyle.NormalizeColor(BackgroundValue.Text) is { } background)
            BackgroundSwatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(background));
        if (ForegroundSwatch is not null && NoteStyle.NormalizeColor(ForegroundValue.Text) is { } foreground)
            ForegroundSwatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(foreground));
    }

    private void OnBackgroundPicker(object sender, RoutedEventArgs e) => PickColor(BackgroundValue, NoteStyle.DefaultBackground);

    private void OnForegroundPicker(object sender, RoutedEventArgs e) => PickColor(ForegroundValue, NoteStyle.DefaultForeground);

    private void PickColor(TextBox field, string fallback)
    {
        using var dialog = new Forms.ColorDialog
        {
            AllowFullOpen = true,
            FullOpen = true,
            Color = Drawing.ColorTranslator.FromHtml(NoteStyle.NormalizeColor(field.Text) ?? fallback),
        };
        if (dialog.ShowDialog(new DialogOwner(this)) == Forms.DialogResult.OK)
            field.Text = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
    }

    private void OnFontPicker(object sender, RoutedEventArgs e)
    {
        var name = string.IsNullOrWhiteSpace(FontValue.Text) ? NoteStyle.DefaultFont : FontValue.Text;
        var size = TryRange(FontSizeValue.Text, NoteStyle.MinFontSize, NoteStyle.MaxFontSize, out var current) ? current : 17;
        using var font = new Drawing.Font(name, (float)(size * 0.75));
        using var dialog = new Forms.FontDialog { Font = font, FontMustExist = true, ShowEffects = false };
        if (dialog.ShowDialog(new DialogOwner(this)) != Forms.DialogResult.OK) return;
        FontValue.Text = dialog.Font.Name;
        FontSizeValue.Text = AsText(NoteState.Clamp(dialog.Font.SizeInPoints / 0.75,
            NoteStyle.MinFontSize, NoteStyle.MaxFontSize, 17));
    }

    private void ShowFeedback(string message)
    {
        Feedback.Text = message;
        Feedback.Visibility = Visibility.Visible;
    }

    private static string AsText(double number) => number.ToString("0.#", CultureInfo.InvariantCulture);

    private static bool TryRange(string text, double min, double max, out double number) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
        && number >= min && number <= max;

    private sealed class DialogOwner(Window window) : Forms.IWin32Window
    {
        public IntPtr Handle => new WindowInteropHelper(window).Handle;
    }
}
