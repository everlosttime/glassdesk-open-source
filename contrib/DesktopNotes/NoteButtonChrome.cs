using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Animation;

namespace GlassDesk.DesktopNotes;

public static class NoteButtonChrome
{
    public static readonly DependencyProperty IsRoundProperty = DependencyProperty.RegisterAttached(
        "IsRound", typeof(bool), typeof(NoteButtonChrome), new PropertyMetadata(false));

    public static bool GetIsRound(DependencyObject element) => (bool)element.GetValue(IsRoundProperty);

    public static void SetIsRound(DependencyObject element, bool value) => element.SetValue(IsRoundProperty, value);
}

public sealed class CapsuleCornerRadiusConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        new CornerRadius(value is double height ? height / 2 : 0);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class SpringReleaseEase : EasingFunctionBase
{
    protected override double EaseInCore(double normalizedTime) => ButtonMotion.SpringProgress(normalizedTime);

    protected override Freezable CreateInstanceCore() => new SpringReleaseEase();
}
