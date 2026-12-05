using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace GlassDesk.UI.Controls;

/// <summary>Expands a capsule into a clipped panel within its owner window.</summary>
public sealed class CapsuleMorphFlyout : Canvas
{
    private const double Padding = 8;
    private const double PanelRadius = 24;

    public static readonly DependencyProperty ScrimColorProperty = DependencyProperty.Register(
        nameof(ScrimColor), typeof(Color), typeof(CapsuleMorphFlyout), new PropertyMetadata(Colors.Transparent));

    private static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        "Progress", typeof(double), typeof(CapsuleMorphFlyout),
        new PropertyMetadata(0d, (sender, args) => ((CapsuleMorphFlyout)sender).Draw((double)args.NewValue)));

    private readonly PhoneBorder _surface;
    private readonly ScrollViewer _body;
    private readonly TextBlock _caption;
    private readonly SolidColorBrush _fill = new();
    private readonly SolidColorBrush _edge = new();
    private readonly SolidColorBrush _scrim = new();
    private Button? _anchor;
    private Border? _anchorChrome;
    private double _anchorOpacity;
    private Rect _sourceBounds;
    private Rect _panelBounds;
    private double _sourceRadius;
    private Color _sourceFill, _sourceEdge, _panelFill, _panelEdge;
    private bool _closing;
    private int _motionVersion;

    public CapsuleMorphFlyout()
    {
        Background = _scrim;
        Visibility = Visibility.Collapsed;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.Cycle);
        _body = new ScrollViewer
        {
            Margin = new Thickness(Padding),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Focusable = false,
        };
        _caption = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        var content = new Canvas { ClipToBounds = true };
        content.Children.Add(_body);
        content.Children.Add(_caption);
        _surface = new PhoneBorder
        {
            Background = _fill,
            BorderBrush = _edge,
            BorderThickness = new Thickness(1),
            Child = content,
        };
        Children.Add(_surface);
    }

    public Color ScrimColor
    {
        get => (Color)GetValue(ScrimColorProperty);
        set => SetValue(ScrimColorProperty, value);
    }

    public bool IsOpen => _anchor is not null;
    public event EventHandler? OpenChanged;

    public bool Open(Button anchor, FrameworkElement content, FrameworkElement initialFocus, double preferredWidth,
        Border? anchorChrome = null, double viewportInset = 0)
    {
        if (Parent is not FrameworkElement host || host.ActualWidth <= 20 || host.ActualHeight <= 20
            || anchor.ActualWidth <= 0 || anchor.ActualHeight <= 0) return false;
        if (ReferenceEquals(_anchor, anchor)) return Dismiss();
        Reset();

        _anchorChrome = anchorChrome;
        var chrome = anchorChrome ?? anchor.Template?.FindName("CapsuleChrome", anchor) as Border;
        ReadAnchorGeometry(host, anchor, chrome);
        var width = Math.Min(preferredWidth, host.ActualWidth - viewportInset * 2);
        _body.Content = content;
        content.Measure(new Size(width - 2 * Padding - 2, double.PositiveInfinity));
        var height = Math.Min(host.ActualHeight - viewportInset * 2, Math.Ceiling(content.DesiredSize.Height) + 2 * Padding + 3);
        _panelBounds = new Rect(Math.Clamp(_sourceBounds.Right - width, viewportInset, host.ActualWidth - viewportInset - width),
            Math.Clamp(_sourceBounds.Top, viewportInset, host.ActualHeight - viewportInset - height), width, height);
        _body.Width = width - 2 * Padding - 2;
        _body.Height = height - 2 * Padding - 2;

        _sourceFill = (chrome?.Background as SolidColorBrush)?.Color ?? Color.FromArgb(18, 255, 255, 255);
        _sourceEdge = (chrome?.BorderBrush as SolidColorBrush)?.Color ?? Color.FromArgb(80, 255, 255, 255);
        _panelFill = (TryFindResource("LiquidControlPopup") as SolidColorBrush)?.Color ?? Color.FromArgb(244, 34, 36, 43);
        _panelEdge = (TryFindResource("LiquidControlEdge") as SolidColorBrush)?.Color ?? Color.FromArgb(85, 255, 255, 255);
        _caption.Text = anchor.Content as string;
        _caption.Foreground = anchor.Foreground;
        _caption.FontFamily = anchor.FontFamily;
        _caption.FontSize = anchor.FontSize;
        _caption.FontWeight = anchor.FontWeight;
        _caption.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        _anchor = anchor;
        _anchorOpacity = anchor.Opacity;
        Draw(0);
        anchor.SetCurrentValue(OpacityProperty, 0d);
        Visibility = Visibility.Visible;
        OpenChanged?.Invoke(this, EventArgs.Empty);
        Animate(1);
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (ReferenceEquals(_anchor, anchor) && !_closing && IsVisible
                && Window.GetWindow(this)?.IsActive == true)
                initialFocus.Focus();
        });
        return true;
    }

    public bool Dismiss(Action? afterClose = null)
    {
        if (_anchor is not { } anchor) return false;
        if (_closing) return true;
        // A complete panel can return to the capsule's resting size after its
        // separate press animation has settled. Reversals keep the current path.
        if (_anchorChrome is not null && Parent is FrameworkElement host && (double)GetValue(ProgressProperty) >= 1)
            ReadAnchorGeometry(host, anchor, _anchorChrome);
        _closing = true;
        _body.IsHitTestVisible = false;
        Animate(0, () =>
        {
            Reset(restoreFocus: true);
            afterClose?.Invoke();
        });
        return true;
    }

    public void Reset(bool restoreFocus = false)
    {
        if (_anchor is not { } anchor) return;
        _anchor = null;
        _anchorChrome = null;
        _closing = false;
        _motionVersion++;
        BeginAnimation(ProgressProperty, null);
        SetValue(ProgressProperty, 0d);
        Visibility = Visibility.Collapsed;
        _body.Content = null;
        anchor.SetCurrentValue(OpacityProperty, _anchorOpacity);
        if (restoreFocus && anchor.IsVisible && Window.GetWindow(this)?.IsActive == true) anchor.Focus();
        OpenChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        if (ReferenceEquals(e.OriginalSource, this) && Dismiss()) e.Handled = true;
    }

    private void ReadAnchorGeometry(FrameworkElement host, Button anchor, Border? chrome)
    {
        FrameworkElement source = _anchorChrome is { ActualWidth: > 0, ActualHeight: > 0 } ? _anchorChrome : anchor;
        _sourceBounds = source.TransformToAncestor(host).TransformBounds(new Rect(source.RenderSize));
        _sourceRadius = chrome is null ? _sourceBounds.Height / 2
            : chrome.CornerRadius.TopLeft * _sourceBounds.Height / source.ActualHeight;
    }

    private void Animate(double target, Action? completed = null)
    {
        var version = ++_motionVersion;
        var from = (double)GetValue(ProgressProperty);
        if (!DampedSpringEase.IsMotionEnabled || Math.Abs(from - target) < .001)
        {
            Settle();
            return;
        }
        var animation = new DoubleAnimation(from, target,
            TimeSpan.FromMilliseconds((target > from ? 390 : 310) * Math.Max(.35, Math.Abs(target - from))))
        { EasingFunction = DampedSpringEase.Fluid };
        animation.Completed += (_, _) => { if (version == _motionVersion) Settle(); };
        BeginAnimation(ProgressProperty, animation);

        void Settle()
        {
            SetValue(ProgressProperty, target);
            BeginAnimation(ProgressProperty, null);
            completed?.Invoke();
        }
    }

    private void Draw(double progress)
    {
        if (_anchor is null) return;
        SetLeft(_surface, Mix(_sourceBounds.Left, _panelBounds.Left, progress));
        SetTop(_surface, Mix(_sourceBounds.Top, _panelBounds.Top, progress));
        _surface.Width = Mix(_sourceBounds.Width, _panelBounds.Width, progress);
        _surface.Height = Mix(_sourceBounds.Height, _panelBounds.Height, progress);
        _surface.CornerRadius = new CornerRadius(Math.Min(Mix(_sourceRadius, PanelRadius, progress),
            Math.Min(_surface.Width, _surface.Height) / 2));
        _fill.Color = Blend(_sourceFill, _panelFill, progress);
        _edge.Color = Blend(_sourceEdge, _panelEdge, progress);
        _scrim.Color = ScrimColor;
        _scrim.Opacity = SmoothStep(progress);
        SetLeft(_caption, (_surface.Width - 2 - _caption.DesiredSize.Width) / 2);
        SetTop(_caption, (_surface.Height - 2 - _caption.DesiredSize.Height) / 2);
        _caption.Opacity = 1 - SmoothStep(progress / .38);
        _body.Opacity = SmoothStep((progress - .86) / .14);
        _body.IsHitTestVisible = !_closing && _body.Opacity > .7;
    }

    private static double Mix(double start, double end, double progress) => start + (end - start) * progress;

    private static Color Blend(Color start, Color end, double progress)
    {
        // Interpolate premultiplied colors so the translucent capsule cannot flash white as it gains opacity.
        var alpha = Mix(start.A, end.A, progress);
        if (alpha <= 0) return Colors.Transparent;
        return Color.FromArgb((byte)Math.Round(alpha), MixChannel(start.R, end.R),
            MixChannel(start.G, end.G), MixChannel(start.B, end.B));

        byte MixChannel(byte first, byte last) => (byte)Math.Round(Mix(first * start.A, last * end.A, progress) / alpha);
    }

    private static double SmoothStep(double progress)
    {
        var t = Math.Clamp(progress, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
