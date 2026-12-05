using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GlassDesk.AppServices;
using GlassDesk.Core.Models;
using GlassDesk.Core.Models.Settings;
using GlassDesk.Core.Storage;
using GlassDesk.Launcher;
using GlassDesk.Platform.Displays;
using GlassDesk.Settings;
using GlassDesk.UI.Controls;
using GlassDesk.UI.Theming;

namespace GlassDesk.Dock.Tests;

public sealed class GlassInteractionMotionTests
{
    [Fact]
    public void AddCapsuleOpensTheLauncherActionsInsideItsWindow()
    {
        StaTest.Run(() =>
        {
            using var theme = ThemeService.Initialize(Dispatcher.CurrentDispatcher);
            theme.Update(new AppearanceSettings { ReduceMotion = true });
            var window = new LauncherWindow();
            try
            {
                var root = ArrangeLauncher(window);

                var layer = Assert.IsAssignableFrom<Canvas>(window.FindName("CapsuleFlyout"));
                var add = Assert.IsType<Button>(window.FindName("AddAppButton"));
                Assert.Equal(Visibility.Collapsed, layer.Visibility);
                add.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                root.UpdateLayout();

                var surface = Assert.IsAssignableFrom<Border>(Assert.Single(layer.Children.Cast<UIElement>()));
                Assert.Equal(Visibility.Visible, layer.Visibility);
                Assert.Equal(0, add.Opacity);
                Assert.True(surface.Width > add.ActualWidth && surface.Height > add.ActualHeight);
                Assert.True(surface.CornerRadius.TopLeft > add.ActualHeight / 2);
                Assert.True(Canvas.GetLeft(surface) + surface.Width <= layer.ActualWidth);
                Assert.Contains(Descendants(surface).OfType<Button>(), button => Equals(button.Content, "网站…"));
                Assert.Contains(Descendants(surface).OfType<Button>(), button => Equals(button.Content, "添加分组…"));

                typeof(LauncherWindow).GetMethod("ResetCapsuleFlyout", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(window, null);
                Assert.Equal(Visibility.Collapsed, layer.Visibility);
                Assert.Equal(1, add.Opacity);
                Assert.False(window.IsVisible);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void FolderRenameFromTheCapsulePersistsTheNewName()
    {
        StaTest.Run(() =>
        {
            using var theme = ThemeService.Initialize(Dispatcher.CurrentDispatcher);
            theme.Update(new AppearanceSettings { ReduceMotion = true });
            var folder = Path.Combine(Path.GetTempPath(), "GlassDesk-rename-motion-" + Guid.NewGuid().ToString("N"));
            var data = new GlassDeskDataStore(new AppPaths(folder));
            data.LoadAll();
            using var host = new AppServiceHost(data);
            foreach (var id in new[] { "first", "second" })
            {
                var path = Directory.CreateDirectory(Path.Combine(folder, id)).FullName;
                Assert.Equal(AddEntryResult.Added, host.Library.Add(new AppEntry
                { Id = id, DisplayName = id, Kind = AppItemKind.Folder, Target = path }));
            }
            var layout = LauncherLayoutEditor.AddShortcuts(data.Layouts.Launcher, ["first", "second"], 35);
            layout = LauncherLayoutEditor.CreateGroup(layout, "first", "second", "test-folder", 35);
            Assert.True(data.Layouts.CommitLauncher(layout, data.Layouts.LauncherVersion));
            var window = new LauncherWindow();
            try
            {
                window.ApplySettings(new LauncherSettings { GroupModeEnabled = false });
                window.AttachServices(host, true);
                var root = ArrangeLauncher(window);
                typeof(LauncherWindow).GetMethod("RenderTiles", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(window, [false, false]);
                root.UpdateLayout();
                var tileGrid = Assert.IsType<UniformGrid>(window.FindName("TileGrid"));
                var groupTile = Assert.Single(tileGrid.Children.OfType<Button>(), button => Equals(button.Tag, "test-folder"));
                groupTile.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                root.UpdateLayout();
                var rename = Assert.IsType<Button>(window.FindName("RenameOpenFolderButton"));
                rename.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                root.UpdateLayout();
                var layer = Assert.IsAssignableFrom<Canvas>(window.FindName("CapsuleFlyout"));
                Assert.Equal(Visibility.Visible, layer.Visibility);
                var input = Assert.Single(Descendants(layer).OfType<TextBox>());
                Assert.Equal("新建文件夹", input.Text);
                input.Text = "整理后的文件夹";
                var save = Assert.Single(Descendants(layer).OfType<Button>(), button => Equals(button.Content, "保存"));
                save.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert.Equal(Visibility.Collapsed, layer.Visibility);
                Assert.Equal("整理后的文件夹", Assert.IsType<TextBlock>(window.FindName("GroupTitle")).Text);
                var reloaded = new LayoutStore(data.Paths.DockLayoutFile, data.Paths.LauncherLayoutFile);
                reloaded.LoadLauncher();
                Assert.Contains(reloaded.Launcher.Pages.SelectMany(page => page.Slots),
                    slot => slot.Group is { Id: "test-folder", Name: "整理后的文件夹" });
            }
            finally
            {
                window.Close();
                Directory.Delete(folder, recursive: true);
            }
        });
    }

    [Fact]
    public void ReversingAnOpeningCapsuleKeepsItsGeometryUntilTheClosingAnimationRuns()
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        StaTest.Run(() =>
        {
            var window = new LauncherWindow();
            try
            {
                _ = ArrangeLauncher(window);
                var layer = Assert.IsType<CapsuleMorphFlyout>(window.FindName("CapsuleFlyout"));
                var add = Assert.IsType<Button>(window.FindName("AddAppButton"));
                add.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                var surface = Assert.IsAssignableFrom<Border>(Assert.Single(layer.Children.Cast<UIElement>()));
                Pump(90);
                var midWidth = surface.Width;
                var midRadius = surface.CornerRadius.TopLeft;
                Assert.InRange(midWidth, add.ActualWidth + 10, 250);
                Assert.InRange(Assert.IsType<SolidColorBrush>(surface.Background).Color.R, 0, 80);
                Assert.True(layer.Dismiss());
                Assert.Equal(midWidth, surface.Width, 3);
                Assert.Equal(midRadius, surface.CornerRadius.TopLeft, 3);
                Pump(360);
                Assert.Equal(Visibility.Collapsed, layer.Visibility);
                Assert.Equal(1, add.Opacity);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void ThePanelSettlesWithoutOvershootWhileTheButtonSpringCanOvershoot()
    {
        StaTest.Run(() =>
        {
            var type = typeof(PhoneBorder).Assembly.GetType("GlassDesk.UI.Controls.DampedSpringEase");
            Assert.NotNull(type);
            var fluid = Assert.IsAssignableFrom<IEasingFunction>(type.GetProperty("Fluid")?.GetValue(null));
            var spring = Assert.IsAssignableFrom<IEasingFunction>(type.GetProperty("Rebound")?.GetValue(null));
            var samples = Enumerable.Range(0, 101).Select(index => index / 100d).ToArray();
            var geometry = samples.Select(fluid.Ease).ToArray();
            Assert.Equal(0, geometry[0]);
            Assert.Equal(1, geometry[^1]);
            Assert.True(geometry.Zip(geometry.Skip(1)).All(pair => pair.First <= pair.Second));
            Assert.True(geometry[15] - geometry[10] > geometry[100] - geometry[95]);
            Assert.InRange(samples.Max(time => .96 + .04 * spring.Ease(time)), 1.004, 1.014);
            Assert.Equal(1, spring.Ease(1));
        });
    }

    [Fact]
    public void SettingsActionCompressesAndReboundsWithoutChangingItsLayoutSize()
    {
        StaTest.Run(() =>
        {
            var settings = new SettingsWindow();
            try
            {
                var button = new PressableButton { Style = Assert.IsType<Style>(settings.TryFindResource(typeof(Button))) };
                button.Measure(new Size(140, 36));
                button.Arrange(new Rect(0, 0, 140, 36));
                var chrome = Assert.IsAssignableFrom<FrameworkElement>(button.Template.FindName("SpringChrome", button));
                var transform = Assert.IsType<ScaleTransform>(chrome.RenderTransform);
                var size = button.RenderSize;
                button.SetPressed(true);
                Pump(160);
                if (SystemParameters.ClientAreaAnimation)
                {
                    Assert.InRange(transform.ScaleX, .959, .961);
                    Assert.Equal(transform.ScaleX, transform.ScaleY, 5);
                }
                else Assert.Equal(1, transform.ScaleX);

                button.SetPressed(false);
                var peak = transform.ScaleX;
                for (var index = 0; index < 13; index++)
                {
                    Pump(28);
                    peak = Math.Max(peak, transform.ScaleX);
                }
                if (SystemParameters.ClientAreaAnimation) Assert.InRange(peak, 1.004, 1.014);
                Assert.Equal(1, transform.ScaleX, 3);
                Assert.Equal(size, button.RenderSize);
                Assert.False(settings.IsVisible);
            }
            finally { settings.Close(); }
        });
    }

    [Fact]
    public void SettingsResetWaitsForConfirmationAndCancelPreservesTheSelectedCategory()
    {
        StaTest.Run(() =>
        {
            using var theme = ThemeService.Initialize(Dispatcher.CurrentDispatcher);
            theme.Update(new AppearanceSettings { ReduceMotion = true });
            var folder = Path.Combine(Path.GetTempPath(), "GlassDesk-settings-motion-" + Guid.NewGuid().ToString("N"));
            var data = new GlassDeskDataStore(new AppPaths(folder));
            data.LoadAll();
            data.Settings.Current.Dock.IconSpacing = 17;
            data.Settings.Save();
            var window = new SettingsWindow();
            try
            {
                window.AttachDataStore(data, null);
                var root = Assert.IsAssignableFrom<FrameworkElement>(window.Content);
                var size = new Size(window.Width, window.Height);
                root.Measure(size);
                root.Arrange(new Rect(size));
                root.UpdateLayout();
                var pages = Assert.IsType<ListBox>(window.FindName("SettingsPageList"));
                pages.ItemsSource = window.PlannedPages;
                pages.SelectedItem = "Dock";
                var reset = Assert.IsType<Button>(window.FindName("ResetPageButton"));
                reset.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert.Equal(17, data.Settings.Current.Dock.IconSpacing);
                var layer = Assert.IsAssignableFrom<Canvas>(window.FindName("ResetPageFlyout"));
                root.UpdateLayout();
                Assert.Equal(Visibility.Visible, layer.Visibility);
                Assert.Equal(0, reset.Opacity);

                var cancel = Assert.Single(Descendants(layer).OfType<Button>(), b => Equals(b.Content, "取消"));
                cancel.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert.Equal(Visibility.Collapsed, layer.Visibility);
                Assert.Equal(1, reset.Opacity);
                Assert.Equal(17, data.Settings.Current.Dock.IconSpacing);

                reset.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                root.UpdateLayout();
                var confirm = Assert.Single(Descendants(layer).OfType<Button>(), b => Equals(b.Content, "恢复默认"));
                confirm.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert.Equal(Visibility.Collapsed, layer.Visibility);
                Assert.Equal(new DockSettings().IconSpacing, data.Settings.Current.Dock.IconSpacing);
                var saved = new GlassDeskDataStore(new AppPaths(folder));
                saved.LoadAll();
                Assert.Equal(new DockSettings().IconSpacing, saved.Settings.Current.Dock.IconSpacing);
            }
            finally
            {
                window.Close();
                Directory.Delete(folder, recursive: true);
            }
        });
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }

    private static FrameworkElement ArrangeLauncher(LauncherWindow window)
    {
        var display = new DisplayInfo("fixture", false,
            new PixelRect(2560, 0, 1400, 1100), new PixelRect(2560, 0, 1400, 1100), 96);
        window.PositionOnDisplay(display);
        var root = Assert.IsAssignableFrom<FrameworkElement>(window.Content);
        var dimensions = new Size(window.Width, window.Height);
        root.Measure(dimensions);
        root.Arrange(new Rect(dimensions));
        root.UpdateLayout();
        return root;
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private sealed class PressableButton : Button
    {
        internal void SetPressed(bool pressed) => IsPressed = pressed;
    }
}
