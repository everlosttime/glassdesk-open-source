using GlassDesk.DesktopNotes;

namespace GlassDesk.DesktopNotes.Tests;

public sealed class NoteDeletionTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "GlassDesk-便签删除-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void DeletionRemovesTheNoteFromTheSavedDocument()
    {
        var removed = new NoteState { Text = "删除这张" };
        var other = new NoteState { Text = "保留这张" };
        var document = new NotesDocument { Notes = [removed, other] };
        var store = new NoteStore(directory);
        store.Save(document);

        store.Remove(document, removed);

        Assert.Same(other, Assert.Single(document.Notes));
        Assert.Equal(other.Id, Assert.Single(new NoteStore(directory).Load().Notes).Id);
    }

    [Fact]
    public void AFailedWriteKeepsTheNoteAtItsOriginalIndex()
    {
        var first = new NoteState();
        var removed = new NoteState();
        var last = new NoteState();
        var document = new NotesDocument { Notes = [first, removed, last] };
        var store = new NoteStore(directory);
        store.Save(document);

        using (File.Open(Path.Combine(directory, "notes.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Throws<IOException>(() => store.Remove(document, removed));
        }

        Assert.Equal(new[] { first, removed, last }, document.Notes);
        Assert.Equal(removed.Id, new NoteStore(directory).Load().Notes[1].Id);
    }

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }
}
