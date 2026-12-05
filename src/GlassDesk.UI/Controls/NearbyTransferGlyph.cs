using System.Windows;
using System.Windows.Media;

namespace GlassDesk.UI.Controls;

/// <summary>The segmented circle used for Nearby Transfer in the Control Center and Settings.</summary>
public sealed class NearbyTransferGlyph : FrameworkElement
{
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(
        nameof(Ink), typeof(Brush), typeof(NearbyTransferGlyph),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Geometry Ring = CreateRing();

    public Brush Ink
    {
        get => (Brush)GetValue(InkProperty);
        set => SetValue(InkProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var extent = Math.Min(ActualWidth, ActualHeight);
        if (extent <= 0) return;
        var scale = extent / 48;
        drawingContext.PushTransform(new MatrixTransform(scale, 0, 0, scale,
            (ActualWidth - extent) / 2, (ActualHeight - extent) / 2));
        var pen = new Pen(Ink, 3.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        drawingContext.DrawGeometry(null, pen, Ring);
        drawingContext.DrawEllipse(Ink, null, new Point(24, 24), 8, 8);
        drawingContext.Pop();
    }

    private static Geometry CreateRing()
    {
        var geometry = Geometry.Parse(
            "M20.049678,5.415196 A19,19 0 0 1 27.950322,5.415196 " +
            "M34.348142,8.065259 A19,19 0 0 1 39.934741,13.651858 " +
            "M42.584804,20.049678 A19,19 0 0 1 42.584804,27.950322 " +
            "M39.934741,34.348142 A19,19 0 0 1 34.348142,39.934741 " +
            "M27.950322,42.584804 A19,19 0 0 1 20.049678,42.584804 " +
            "M13.651858,39.934741 A19,19 0 0 1 8.065259,34.348142 " +
            "M5.415196,27.950322 A19,19 0 0 1 5.415196,20.049678 " +
            "M8.065259,13.651858 A19,19 0 0 1 13.651858,8.065259");
        geometry.Freeze();
        return geometry;
    }
}
