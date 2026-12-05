using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace GlassDesk.UI.Controls;

/// <summary>Draws the inset press feedback and animates the button surface within its hit area.</summary>
public sealed class SpringButtonChrome : PhoneBorder
{
    public static readonly DependencyProperty IsPressedProperty = DependencyProperty.Register(
        nameof(IsPressed), typeof(bool), typeof(SpringButtonChrome),
        new PropertyMetadata(false, (sender, _) => ((SpringButtonChrome)sender).UpdatePress()));

    private static readonly DependencyProperty PressureProperty = DependencyProperty.Register(
        "Pressure", typeof(double), typeof(SpringButtonChrome),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender,
            (sender, args) => ((SpringButtonChrome)sender).ApplyScale((double)args.NewValue)));

    private static readonly LinearGradientBrush InsetFill = new(
        new GradientStopCollection
        {
            new(Color.FromArgb(188, 7, 12, 22), 0),
            new(Color.FromArgb(87, 4, 8, 16), .19),
            new(Color.FromArgb(5, 0, 0, 0), .62),
            new(Color.FromArgb(42, 4, 8, 16), 1)
        }, new Point(0, 0), new Point(0, 1));
    private static readonly Pen InsetEdge = new(new SolidColorBrush(Color.FromArgb(91, 4, 8, 16)), 1);
    private readonly ScaleTransform _scale = new();
    private (Size Size, double Radius, Geometry Shape)? _insetShape;

    static SpringButtonChrome()
    {
        InsetFill.Freeze();
        InsetEdge.Freeze();
    }

    public SpringButtonChrome()
    {
        RenderTransformOrigin = new Point(.5, .5);
        RenderTransform = _scale;
        IsEnabledChanged += (_, _) => UpdatePress();
    }

    public bool IsPressed
    {
        get => (bool)GetValue(IsPressedProperty);
        set => SetValue(IsPressedProperty, value);
    }

    private void UpdatePress()
    {
        var pressing = IsEnabled && IsPressed;
        var to = pressing ? 1d : 0d;
        var from = (double)GetValue(PressureProperty);
        var animate = IsEnabled && DampedSpringEase.IsMotionEnabled;
        SetValue(PressureProperty, to);
        if (animate && Math.Abs(to - from) > .0001)
        {
            BeginAnimation(PressureProperty, new DoubleAnimation(from, to,
                TimeSpan.FromMilliseconds(pressing ? 105 : 340))
            {
                EasingFunction = pressing ? DampedSpringEase.Fluid : DampedSpringEase.Rebound,
                FillBehavior = FillBehavior.Stop,
            });
        }
        else BeginAnimation(PressureProperty, null);

        ApplyScale((double)GetValue(PressureProperty));
    }

    private void ApplyScale(double pressure)
    {
        const double pressedScale = .96;
        var scale = IsEnabled && DampedSpringEase.IsMotionEnabled ? 1 - (1 - pressedScale) * pressure : 1;
        _scale.ScaleX = _scale.ScaleY = scale;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var pressure = Math.Clamp((double)GetValue(PressureProperty), 0, 1);
        if (pressure == 0 || RenderSize.Width <= 2 || RenderSize.Height <= 2) return;
        var radius = Math.Max(0, ResolveRadius() - 1);
        if (_insetShape is not { } inset || inset.Size != RenderSize || inset.Radius != radius)
        {
            var bounds = new Rect(1, 1, RenderSize.Width - 2, RenderSize.Height - 2);
            inset = (RenderSize, radius, SquircleGlassGeometry.CreateCompact(bounds, radius));
            _insetShape = inset;
        }
        drawingContext.PushOpacity(pressure);
        drawingContext.DrawGeometry(InsetFill, InsetEdge, inset.Shape);
        drawingContext.Pop();
    }
}
