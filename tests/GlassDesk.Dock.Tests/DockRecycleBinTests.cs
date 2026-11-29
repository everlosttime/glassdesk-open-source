using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GlassDesk.Core.Models.Settings;
using GlassDesk.Core.Storage;
using GlassDesk.Dock;
using GlassDesk.UI.Controls;
using GlassDesk.UI.Settings;
using Xunit;

namespace GlassDesk.Dock.Tests;

public sealed class DockRecycleBinTests
{
    [Fact]
    public void RecycleArrowsKeepEqualClearanceFromTheTaperedBucketWalls()
    {
        StaTest.Run(() =>
        {
            var dock = new DockWindow();
            try
            {
                var glyph = Assert.IsType<Viewbox>(dock.FindName("RecycleBinGlyph"));
                var canvas = Assert.IsType<Canvas>(glyph.Child);
                var arrows = Assert.IsAssignableFrom<Geometry>(canvas.Resources["RecycleArrows"]);
                var flattened = arrows.GetFlattenedPathGeometry(.01, ToleranceType.Absolute);
                var vertices = flattened.Figures.SelectMany(figure =>
                    figure.Segments.OfType<PolyLineSegment>().SelectMany(segment => segment.Points).Prepend(figure.StartPoint))
                    .Select((flattened.Transform ?? Transform.Identity).Transform).ToArray();

                const double wallSlope = 2.5 / 21;
                static double LeftInnerEdge(double y) => 10 + (y - 16) * wallSlope
                    + 1.75 * Math.Sqrt(1 + wallSlope * wallSlope);
                var leftGap = vertices.Min(point => point.X - LeftInnerEdge(point.Y));
                var rightGap = vertices.Min(point => 48 - LeftInnerEdge(point.Y) - point.X);
                Assert.InRange(Math.Min(leftGap, rightGap), 2.2, 3);
                Assert.InRange(Math.Abs(leftGap - rightGap), 0, .15);
            }
            finally { dock.Close(); }
        });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void RecycleGlyphHasEvenSpaceAroundItWithoutReducingTheDropTarget(double scale)
    {
        StaTest.Run(() =>
        {
            var dock = new DockWindow();
            try
            {
                var settings = new DockSettingsHost(dock.Dispatcher);
                settings.Update(new DockSettings { SizeScale = scale });
                typeof(DockWindow).GetField("_dockSettings",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .SetValue(dock, settings);
                dock.RefreshFromSettings();
                dock.SetValue(GlassWindow.DockBuiltinIconBrushProperty, Brushes.White);
                var root = Assert.IsType<Grid>(dock.FindName("DockVisualRoot"));
                var tile = Assert.IsType<PhoneBorder>(dock.FindName("RecycleBinTile"));
                var button = Assert.IsType<Button>(dock.FindName("RecycleBinButton"));
                var glyph = Assert.IsType<Viewbox>(tile.Child);
                var size = new Size(320 * scale, 80 * scale);
                root.Measure(size);
                root.Arrange(new Rect(size));
                root.UpdateLayout();
                var ink = glyph.TransformToAncestor(tile).TransformBounds(VisualTreeHelper.GetDescendantBounds(glyph));
                Assert.InRange(ink.Width / scale, 30, 34);
                Assert.InRange(Math.Abs(ink.Left + ink.Width / 2 - tile.ActualWidth / 2), 0, 1);
                Assert.InRange(Math.Abs(ink.Top + ink.Height / 2 - tile.ActualHeight / 2), 0, 1);
                Assert.InRange(button.ActualWidth / scale, 47, 49);
                Assert.InRange(button.ActualHeight / scale, 63, 65);
            }
            finally { dock.Close(); }
        });
    }

    [Theory]
    [InlineData(DockPlacement.BottomCenter, 320, 80, 1)]
    [InlineData(DockPlacement.BottomCenter, 81, 80, 1)]
    [InlineData(DockPlacement.RightCenter, 80, 320, 1.5)]
    [InlineData(DockPlacement.LeftCenter, 80, 81, 2d / 3)]
    public void RecycleDropHintFitsInsideTheRoundedDock(DockPlacement placement, double width, double height, double scale)
    {
        StaTest.Run(() =>
        {
            var dock = new DockWindow();
            try
            {
                var settings = new DockSettingsHost(dock.Dispatcher);
                settings.Update(new DockSettings
                {
                    Placement = placement, SizeScale = scale,
                    ShowLauncherEntry = false, ShowThisPcEntry = false, ShowDesktopIconsEntry = false,
                });
                typeof(DockWindow).GetField("_dockSettings",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .SetValue(dock, settings);
                dock.RefreshFromSettings();
                var root = Assert.IsType<Grid>(dock.FindName("DockVisualRoot"));
                var hint = Assert.IsType<TextBlock>(dock.FindName("RecycleDropHint"));
                var button = Assert.IsType<Button>(dock.FindName("RecycleBinButton"));
                RaiseDrag(button, new DataObject(DataFormats.FileDrop, new[] { @"C:\drag-fixture.txt" }), DragDrop.DragEnterEvent);
                var size = new Size(width * scale, height * scale);
                root.Measure(size);
                root.Arrange(new Rect(size));
                root.UpdateLayout();
                var text = new FormattedText(hint.Text, CultureInfo.GetCultureInfo("zh-CN"), hint.FlowDirection,
                    new Typeface(hint.FontFamily, hint.FontStyle, hint.FontWeight, hint.FontStretch),
                    hint.FontSize, Brushes.White, VisualTreeHelper.GetDpi(hint).PixelsPerDip);
                Assert.InRange(hint.ActualWidth, text.Width - 1, size.Width);
                var outline = SquircleGlassGeometry.CreateCompact(new Rect(size), dock.PanelCornerRadius.TopLeft);
                var left = hint.TranslatePoint(new Point(0, hint.ActualHeight), root);
                var right = hint.TranslatePoint(new Point(hint.ActualWidth, hint.ActualHeight), root);
                Assert.True(outline.FillContains(left), $"Left edge falls outside the Dock at {left}.");
                Assert.True(outline.FillContains(right), $"Right edge falls outside the Dock at {right}.");
            }
            finally { dock.Close(); }
        });
    }

    [Fact]
    public void RecycleLidTracksAnAcceptableDrag()
    {
        StaTest.Run(() =>
        {
            var dock = new DockWindow();
            try
            {
                var button = Assert.IsType<Button>(dock.FindName("RecycleBinButton"));
                var lid = Assert.IsType<RotateTransform>(dock.FindName("RecycleBinLidTilt"));
                var file = new DataObject(DataFormats.FileDrop, new[] { @"C:\drag-fixture.txt" });

                Assert.Equal(0, lid.Angle);
                RaiseDrag(button, file, DragDrop.DragEnterEvent);
                Assert.True(lid.Angle < 0);
                RaiseDrag(button, file, DragDrop.DragLeaveEvent);
                Assert.Equal(0, lid.Angle);

                var internalItem = new DataObject(GlassDesk.Core.Models.LauncherDragContract.SlotDataFormat, "test-app");
                RaiseDrag(button, internalItem, DragDrop.DragOverEvent);
                Assert.Equal(0, lid.Angle);
            }
            finally { dock.Close(); }
        });
    }

    [Theory]
    [InlineData(DockPlacement.BottomCenter, false)]
    [InlineData(DockPlacement.LeftCenter, true)]
    public void RecycleButtonSticksToTheEndOfAFixedFrame(DockPlacement placement, bool vertical)
    {
        StaTest.Run(() =>
        {
            var dock = new DockWindow();
            try
            {
                var settings = new DockSettingsHost(dock.Dispatcher);
                settings.Update(new DockSettings { Placement = placement, FrameLengthDip = 420 });
                typeof(DockWindow).GetField("_dockSettings",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .SetValue(dock, settings);
                dock.RefreshFromSettings();
                var root = Assert.IsType<Grid>(dock.FindName("DockVisualRoot"));
                var size = vertical ? new Size(80, 420) : new Size(420, 80);
                root.Measure(size);
                root.Arrange(new Rect(size));
                root.UpdateLayout();
                var button = Assert.IsType<Button>(dock.FindName("RecycleBinButton"));
                var bottomRight = button.TranslatePoint(new Point(button.ActualWidth, button.ActualHeight), root);
                Assert.InRange(vertical ? bottomRight.Y : bottomRight.X, 409, 411);
            }
            finally { dock.Close(); }
        });
    }

    [Fact]
    public void RecycleButtonMovesARealFileAndPreservesAFileInUse()
    {
        StaTest.Run(() =>
        {
            var folder = Directory.CreateTempSubdirectory("glassdesk-recycle-drop-");
            var name = folder.Name + ".txt";
            var path = Path.Combine(folder.FullName, name);
            var lockedPath = Path.Combine(folder.FullName, "locked.txt");
            var type = Type.GetTypeFromProgID("Shell.Application", throwOnError: true)!;
            dynamic shell = Activator.CreateInstance(type)!;
            var dock = new DockWindow();
            try
            {
                File.WriteAllText(path, "restore from the Dock");
                File.WriteAllText(lockedPath, "keep this file");
                using var lockHandle = File.Open(lockedPath, FileMode.Open, FileAccess.Read, FileShare.None);
                _ = new WindowInteropHelper(dock).EnsureHandle();
                var button = Assert.IsType<Button>(dock.FindName("RecycleBinButton"));
                DragEventArgs? drop = null;
                var payload = new DataObject(DataFormats.FileDrop, new[] { path, lockedPath });
                var lid = Assert.IsType<RotateTransform>(dock.FindName("RecycleBinLidTilt"));
                double? angleOnDrop = null;
                _ = dock.Dispatcher.BeginInvoke(() =>
                {
                    RaiseDrag(button, payload, DragDrop.DragOverEvent);
                    drop = RaiseDrop(button, payload);
                    angleOnDrop = lid.Angle;
                });

                Assert.True(PumpUntil(() => drop is not null));
                Assert.NotNull(drop);
                Assert.True(drop.Handled);
                Assert.Equal(DragDropEffects.Copy, drop.Effects);
                Assert.Equal(0, angleOnDrop);
                var status = Assert.IsType<TextBlock>(dock.FindName("StatusText"));
                Assert.True(PumpUntil(() => status.Text.Contains("1 项未能移入", StringComparison.Ordinal)));
                Assert.False(File.Exists(path));
                Assert.True(File.Exists(lockedPath));
                Assert.True(PumpUntil(() => RestoreFixture(shell, name, folder.FullName)));
                Assert.True(PumpUntil(() => File.Exists(path)));
                Assert.Equal("restore from the Dock", File.ReadAllText(path));
            }
            finally
            {
                if (!File.Exists(path) && RestoreFixture(shell, name, folder.FullName))
                    _ = PumpUntil(() => File.Exists(path));
                dock.Close();
                folder.Delete(true);
            }
        });
    }

    [Fact]
    public void FreshProfilesShowRecycleBinAndOlderProfilesKeepItHidden()
    {
        var folder = Directory.CreateTempSubdirectory("glassdesk-recycle-settings-");
        try
        {
            var path = Path.Combine(folder.FullName, "settings.json");
            var store = new SettingsStore(path);
            Assert.True(store.Load().Value.Dock.ShowRecycleBinEntry);
            File.WriteAllText(path, """{"schemaVersion":1,"dock":{}}""");
            Assert.False(store.Load().Value.Dock.ShowRecycleBinEntry);
            store.Current.Dock.ShowRecycleBinEntry = true;
            store.Save();
            Assert.True(store.Load().Value.Dock.ShowRecycleBinEntry);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void RecycleButtonConsumesInternalDropWithoutRecyclingOrPinning()
    {
        StaTest.Run(() =>
        {
            var dock = new DockWindow();
            try
            {
                var button = Assert.IsType<Button>(dock.FindName("RecycleBinButton"));
                var payload = new DataObject(GlassDesk.Core.Models.LauncherDragContract.SlotDataFormat, "test-app");
                var args = RaiseDrop(button, payload);
                Assert.True(args.Handled);
                Assert.Equal(DragDropEffects.None, args.Effects);
            }
            finally { dock.Close(); }
        });
    }

    private static DragEventArgs RaiseDrop(UIElement target, DataObject data)
        => RaiseDrag(target, data, DragDrop.DropEvent);

    private static DragEventArgs RaiseDrag(UIElement target, DataObject data, RoutedEvent routedEvent)
    {
        var args = (DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs),
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null,
            [data, DragDropKeyStates.None, DragDropEffects.Move | DragDropEffects.Copy, target, new Point()], null)!;
        args.RoutedEvent = routedEvent;
        target.RaiseEvent(args);
        return args;
    }

    private static bool RestoreFixture(object shellObject, string name, string originalFolder)
    {
        dynamic shell = shellObject;
        foreach (dynamic item in shell.NameSpace(10).Items())
        {
            if ((string)item.Name != name
                || !string.Equals((string)item.ExtendedProperty("System.Recycle.DeletedFrom"), originalFolder, StringComparison.OrdinalIgnoreCase))
                continue;
            item.InvokeVerb("undelete");
            return true;
        }
        return false;
    }

    private static bool PumpUntil(Func<bool> condition)
    {
        var end = DateTime.UtcNow.AddSeconds(8);
        var frame = new DispatcherFrame();
        var passed = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        timer.Tick += (_, _) =>
        {
            passed = condition();
            if (passed || DateTime.UtcNow >= end) frame.Continue = false;
        };
        timer.Start();
        try { Dispatcher.PushFrame(frame); }
        finally { timer.Stop(); }
        return passed;
    }
}
