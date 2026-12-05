using System.IO;
using System.Windows.Controls;
using System.Windows.Documents;
using GlassDesk.Core.Storage;
using GlassDesk.Settings;

namespace GlassDesk.Dock.Tests;

public class NaiwaSettingsWindowTests
{
    [Fact]
    public void PluginControlsUseOneSettingsCategory()
    {
        StaTest.Run(() =>
        {
            var window = new SettingsWindow { ShowActivated = false };
            try
            {
                Assert.Contains("插件", window.PlannedPages);
                Assert.DoesNotContain("回收站", window.PlannedPages);
                Assert.DoesNotContain("台前调度（测试版）", window.PlannedPages);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void RecycleBinIsHiddenWithoutAnInstalledPlugin()
    {
        StaTest.Run(() =>
        {
            var root = Path.Combine(Path.GetTempPath(), "GlassDesk-naiwa-no-plugin-" + Guid.NewGuid().ToString("N"));
            var window = new SettingsWindow { ShowActivated = false };
            try
            {
                var data = new GlassDeskDataStore(new AppPaths(root));
                data.LoadAll();
                data.Settings.Current.Appearance.NaiwaEnabled = true;
                window.AttachDataStore(data, null);

                Assert.DoesNotContain("回收站", window.PlannedPages);
                window.Show();
                window.UpdateLayout();
                Assert.False(Assert.IsType<TextBlock>(window.FindName("NaiwaSectionHeading")).IsVisible);
                Assert.NotNull(window.FindName("ShowRecycleBinEntryCheckBox"));
            }
            finally
            {
                window.Close();
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            }
        });
    }

    [Fact]
    public void RecycleBinShowsInlineInteractionGuide()
    {
        StaTest.Run(() =>
        {
            var window = new SettingsWindow { ShowActivated = false };
            try
            {
                var guide = Assert.IsType<StackPanel>(window.FindName("NaiwaInteractionGuide"));
                var rows = guide.Children.OfType<TextBlock>()
                    .Select(row => new TextRange(row.ContentStart, row.ContentEnd).Text).ToArray();
                Assert.Equal("互动动作", rows[0]);
                Assert.Equal(5, rows.Length);
                Assert.Contains("大笑", rows[1]);
                Assert.Contains("重力下落", rows[2]);
                Assert.Contains("哭泣", rows[3]);
                Assert.Contains("6 只小奶蛙", rows[4]);
            }
            finally { window.Close(); }
        });
    }
}
