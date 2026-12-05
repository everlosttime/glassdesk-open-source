using GlassDesk.DesktopNotes;

namespace GlassDesk.DesktopNotes.Tests;

public sealed class NotesStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "GlassDesk-便签-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void RestoresTextStyleSizePositionAndPin()
    {
        var note = new NoteState
        {
            Text = "会议备忘\n第二行",
            Left = 2250,
            Top = -80,
            Width = 412,
            Height = 278,
            Locked = true,
            Style = new NoteStyle
            {
                Background = "#355179", Foreground = "#FFFFCC", Opacity = 54, FontSize = 23, FontFamily = "Segoe UI", Topmost = true
            },
        };
        var store = new NoteStore(directory);
        store.Save(new NotesDocument { Notes = [note] });

        var restored = Assert.Single(new NoteStore(directory).Load().Notes);
        Assert.Equal(note.Id, restored.Id);
        Assert.Equal("会议备忘\n第二行", restored.Text);
        Assert.Equal((2250, -80, 412d, 278d, true), (restored.Left, restored.Top, restored.Width, restored.Height, restored.Locked));
        Assert.Equal(("#355179", "#FFFFCC", 54, 23d, "Segoe UI", true),
            (restored.Style.Background, restored.Style.Foreground, restored.Style.Opacity, restored.Style.FontSize, restored.Style.FontFamily, restored.Style.Topmost));
    }

    [Fact]
    public void RecoversPreviousContentsFromAnUnreadableFile()
    {
        var store = new NoteStore(directory);
        var note = new NoteState { Text = "上一次保存" };
        var document = new NotesDocument { Notes = [note] };
        store.Save(document);
        note.Text = "最近保存";
        store.Save(document);
        File.WriteAllText(Path.Combine(directory, "notes.json"), "{bad json");

        Assert.Equal("上一次保存", Assert.Single(new NoteStore(directory).Load().Notes).Text);
    }

    [Theory]
    [InlineData("#aBc900", "#ABC900")]
    [InlineData("#42", NoteStyle.DefaultBackground)]
    [InlineData("tomato", NoteStyle.DefaultBackground)]
    public void NormalizesColorAndBoundsForAStoredNote(string background, string expected)
    {
        var note = new NoteState
        {
            Width = -44,
            Height = 5000,
            Style = new NoteStyle { Background = background, FontSize = double.NaN, Opacity = -2 },
        };
        note.Normalize();

        Assert.Equal(expected, note.Style.Background);
        Assert.Equal(NoteState.MinWidth, note.Width);
        Assert.Equal(NoteState.MaxHeight, note.Height);
        Assert.Equal(17, note.Style.FontSize);
        Assert.Equal(NoteStyle.MinOpacity, note.Style.Opacity);
    }

    public void Dispose()
    {
        var target = Path.GetFullPath(directory);
        var temporaryRoot = Path.GetFullPath(Path.GetTempPath());
        if (target.StartsWith(temporaryRoot, StringComparison.OrdinalIgnoreCase) && Directory.Exists(target))
            Directory.Delete(target, recursive: true);
    }
}
