using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Xml;

namespace GlassDesk.DesktopNotes;

[DataContract]
internal sealed class NotesDocument
{
    [DataMember] public List<NoteState> Notes { get; set; } = new();
}

[DataContract]
internal sealed class NoteState
{
    internal const double MinWidth = 260;
    internal const double MaxWidth = 1100;
    internal const double MinHeight = 178;
    internal const double MaxHeight = 900;

    [DataMember] public Guid Id { get; set; } = Guid.NewGuid();
    [DataMember] public string Text { get; set; } = "";
    [DataMember] public int? Left { get; set; }
    [DataMember] public int? Top { get; set; }
    [DataMember] public double Width { get; set; } = 360;
    [DataMember] public double Height { get; set; } = 252;
    [DataMember] public bool Locked { get; set; }
    [DataMember] public bool Hidden { get; set; }
    [DataMember] public NoteStyle Style { get; set; } = new();

    internal void Normalize()
    {
        if (Id == Guid.Empty) Id = Guid.NewGuid();
        Text ??= "";
        Width = Clamp(Width, MinWidth, MaxWidth, 360);
        Height = Clamp(Height, MinHeight, MaxHeight, 252);
        Style ??= new NoteStyle();
        Style.Normalize();
    }

    internal static double Clamp(double value, double minimum, double maximum, double fallback)
    {
        if (double.IsInfinity(value) || double.IsNaN(value)) return fallback;
        return Math.Min(maximum, Math.Max(minimum, value));
    }
}

[DataContract]
internal sealed class NoteStyle
{
    internal const string DefaultBackground = "#26374E";
    internal const string DefaultForeground = "#F5F8FF";
    internal const string DefaultFont = "Microsoft YaHei UI";
    internal const int MinOpacity = 1;
    internal const int MaxOpacity = 100;
    internal const double MinFontSize = 10;
    internal const double MaxFontSize = 48;

    [DataMember] public string Background { get; set; } = DefaultBackground;
    [DataMember] public string Foreground { get; set; } = DefaultForeground;
    [DataMember] public int Opacity { get; set; } = 48;
    [DataMember] public double FontSize { get; set; } = 17;
    [DataMember] public string FontFamily { get; set; } = DefaultFont;
    [DataMember] public bool Topmost { get; set; }

    internal void Normalize()
    {
        Background = NormalizeColor(Background) ?? DefaultBackground;
        Foreground = NormalizeColor(Foreground) ?? DefaultForeground;
        Opacity = Math.Min(MaxOpacity, Math.Max(MinOpacity, Opacity));
        FontSize = NoteState.Clamp(FontSize, MinFontSize, MaxFontSize, 17);
        FontFamily = string.IsNullOrWhiteSpace(FontFamily) || FontFamily.Length > 100 ? DefaultFont : FontFamily.Trim();
    }

    internal static string? NormalizeColor(string? color)
    {
        var text = color?.Trim();
        return text is { Length: 7 } && text[0] == '#' && text.Skip(1).All(Uri.IsHexDigit)
            ? text.ToUpperInvariant()
            : null;
    }
}

internal sealed class NoteStore
{
    private readonly string path;
    private readonly DataContractJsonSerializer serializer = new(typeof(NotesDocument));

    internal NoteStore(string directory)
    {
        path = Path.Combine(Path.GetFullPath(directory), "notes.json");
    }

    internal NotesDocument Load()
    {
        var document = TryRead(path) ?? TryRead(path + ".bak") ?? new NotesDocument();
        var seen = new HashSet<Guid>();
        var notes = new List<NoteState>();
        foreach (var note in document.Notes ?? new List<NoteState>())
        {
            if (note is null) continue;
            note.Normalize();
            if (!seen.Add(note.Id)) note.Id = Guid.NewGuid();
            notes.Add(note);
        }
        document.Notes = notes;
        return document;
    }

    internal void Remove(NotesDocument document, NoteState note)
    {
        var index = document.Notes.IndexOf(note);
        if (index < 0) return;
        document.Notes.RemoveAt(index);
        try { Save(document); }
        catch
        {
            document.Notes.Insert(index, note);
            throw;
        }
    }

    internal void Save(NotesDocument document)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                serializer.WriteObject(file, document);
                file.Flush(flushToDisk: true);
            }

            if (File.Exists(path)) File.Replace(temporary, path, path + ".bak", ignoreMetadataErrors: true);
            else File.Move(temporary, path);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private NotesDocument? TryRead(string filePath)
    {
        try
        {
            using var file = File.OpenRead(filePath);
            return serializer.ReadObject(file) as NotesDocument;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SerializationException or XmlException)
        {
            return null;
        }
    }
}
