using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace GlassDesk.DesktopNotes;

public partial class AppearanceWindow
{
    private const double PanelWidth = 432;
    private const double PanelHeight = 400;
    private static readonly Color PanelColor = Color.FromRgb(35, 49, 66);
    private static readonly Color PanelEdge = Color.FromRgb(70, 89, 113);

    private static readonly DependencyProperty MorphProgressProperty = DependencyProperty.Register(
        "MorphProgress", typeof(double), typeof(AppearanceWindow),
        new PropertyMetadata(0d, (sender, args) => ((AppearanceWindow)sender).DrawMorph((double)args.NewValue)));

    private readonly SolidColorBrush morphFill = new();
    private readonly SolidColorBrush morphEdge = new();
    private MorphBounds capsule;
    private MorphBounds panel;
    private Color capsuleColor;
    private Color capsuleEdge;
    private int overlayLeft;
    private int overlayTop;
    private bool animationStarted;
    private bool closing;
    private bool closeReady;

    private void PrepareMorph(NoteWindow owner, Button anchor)
    {
        Owner = owner;
        var visual = anchor.Template?.FindName("Surface", anchor) as FrameworkElement ?? anchor;
        var start = visual.PointToScreen(new Point(0, 0));
        var end = visual.PointToScreen(new Point(visual.ActualWidth, visual.ActualHeight));
        var scale = VisualTreeHelper.GetDpi(anchor);
        var bounds = new MorphBounds(start.X, start.Y, Math.Max(1, end.X - start.X), Math.Max(1, end.Y - start.Y));
        var work = NativeWindow.TryGetWorkArea((int)(start.X + bounds.Width / 2), (int)(start.Y + bounds.Height / 2), out var area)
            ? new MorphBounds(area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top)
            : new MorphBounds(start.X - PanelWidth * scale.DpiScaleX, start.Y, PanelWidth * scale.DpiScaleX * 2, PanelHeight * scale.DpiScaleY * 2);
        var entry = AppearanceMorph.Place(bounds, work, bounds.Width, bounds.Height, 0);
        var target = AppearanceMorph.Place(entry, work, PanelWidth * scale.DpiScaleX, PanelHeight * scale.DpiScaleY, 8);
        overlayLeft = (int)Math.Floor(Math.Min(entry.Left, target.Left));
        overlayTop = (int)Math.Floor(Math.Min(entry.Top, target.Top));

        Left = owner.Left;
        Top = owner.Top;
        Width = Math.Ceiling((Math.Max(entry.Right, target.Right) - overlayLeft) / scale.DpiScaleX);
        Height = Math.Ceiling((Math.Max(entry.Bottom, target.Bottom) - overlayTop) / scale.DpiScaleY);
        capsule = ToOverlay(entry, scale);
        panel = ToOverlay(target, scale);
        PanelContent.Width = panel.Width;
        PanelContent.Height = panel.Height;
        PanelContent.IsHitTestVisible = false;
        CapsuleLabel.Foreground = anchor.Foreground;
        CapsuleLabel.FontSize = anchor.FontSize;
        CapsuleLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        capsuleColor = (anchor.Background as SolidColorBrush)?.Color ?? Color.FromArgb(45, 255, 255, 255);
        capsuleEdge = (anchor.BorderBrush as SolidColorBrush)?.Color ?? PanelEdge;
        MorphSurface.Background = morphFill;
        MorphSurface.BorderBrush = morphEdge;
        DrawMorph(0);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        PositionOverlay();
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (animationStarted || closing) return;
        animationStarted = true;
        PositionOverlay();
        AnimateMorph(1, 420, () =>
        {
            if (closing) return;
            PanelContent.IsHitTestVisible = true;
            Keyboard.Focus(BackgroundValue);
        });
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!closeReady && IsLoaded && !Dispatcher.HasShutdownStarted)
        {
            e.Cancel = true;
            Dispatcher.BeginInvoke(new Action(() => CloseWithMorph(false)), DispatcherPriority.Normal);
        }
        base.OnClosing(e);
    }

    private void OnAppearanceKeys(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseWithMorph(false);
        }
        else if (closing)
        {
            e.Handled = true;
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => CloseWithMorph(false);

    private void CloseWithMorph(bool accepted)
    {
        if (closing) return;
        closing = true;
        PanelContent.IsHitTestVisible = false;
        AnimateMorph(0, 340, () =>
        {
            closeReady = true;
            DialogResult = accepted;
        });
    }

    private void AnimateMorph(double destination, int milliseconds, Action completed)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            SetValue(MorphProgressProperty, destination);
            completed();
            return;
        }

        var animation = new DoubleAnimation((double)GetValue(MorphProgressProperty), destination,
            new Duration(TimeSpan.FromMilliseconds(milliseconds)))
        {
            EasingFunction = new AppearanceMorphEase { EasingMode = EasingMode.EaseIn },
        };
        animation.Completed += (_, _) => completed();
        BeginAnimation(MorphProgressProperty, animation, HandoffBehavior.SnapshotAndReplace);
    }

    private void DrawMorph(double progress)
    {
        Canvas.SetLeft(MorphSurface, AppearanceMorph.Mix(capsule.Left, panel.Left, progress));
        Canvas.SetTop(MorphSurface, AppearanceMorph.Mix(capsule.Top, panel.Top, progress));
        MorphSurface.Width = AppearanceMorph.Mix(capsule.Width, panel.Width, progress);
        MorphSurface.Height = AppearanceMorph.Mix(capsule.Height, panel.Height, progress);
        MorphSurface.CornerRadius = new CornerRadius(AppearanceMorph.Mix(capsule.Height / 2, 18, progress));
        morphFill.Color = Blend(capsuleColor, PanelColor, progress);
        morphEdge.Color = Blend(capsuleEdge, PanelEdge, progress);
        PanelContent.Opacity = Math.Max(0, (progress - 0.48) / 0.52);
        CapsuleLabel.Opacity = Math.Max(0, 1 - progress / 0.23);

        // The label stays at the capsule center while the surface is growing.
        Canvas.SetLeft(CapsuleLabel, (MorphSurface.Width - CapsuleLabel.DesiredSize.Width) / 2);
        Canvas.SetTop(CapsuleLabel, (MorphSurface.Height - CapsuleLabel.DesiredSize.Height) / 2);
    }

    private void PositionOverlay() => NativeWindow.Place(new WindowInteropHelper(this).Handle, overlayLeft, overlayTop);

    private MorphBounds ToOverlay(MorphBounds physical, DpiScale scale) => new(
        (physical.Left - overlayLeft) / scale.DpiScaleX, (physical.Top - overlayTop) / scale.DpiScaleY,
        physical.Width / scale.DpiScaleX, physical.Height / scale.DpiScaleY);

    private static Color Blend(Color start, Color target, double t) => Color.FromArgb(
        BlendChannel(start.A, target.A, t), BlendChannel(start.R, target.R, t),
        BlendChannel(start.G, target.G, t), BlendChannel(start.B, target.B, t));

    private static byte BlendChannel(byte start, byte target, double t) => (byte)Math.Round(AppearanceMorph.Mix(start, target, t));

    private sealed class AppearanceMorphEase : EasingFunctionBase
    {
        protected override double EaseInCore(double normalizedTime) => AppearanceMorph.Progress(normalizedTime);
        protected override Freezable CreateInstanceCore() => new AppearanceMorphEase();
    }
}
