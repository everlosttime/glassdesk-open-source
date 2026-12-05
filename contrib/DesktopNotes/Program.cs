using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using GlassDesk.Core.Storage;
using Forms = System.Windows.Forms;

namespace GlassDesk.DesktopNotes;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var newNote = args.Length == 1 && args[0] == "--new-note";
        var directory = AppDomain.CurrentDomain.BaseDirectory;
        var identity = DesktopNoteShortcutChannel.GetSessionName(directory);
        using var showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, identity + ".Show");
        using var newNoteRequest = new Semaphore(0, int.MaxValue, identity + ".New");
        using var mutex = new Mutex(initiallyOwned: true, identity, out var ownsMutex);
        if (!ownsMutex)
        {
            if (newNote) newNoteRequest.Release();
            else showRequest.Set();
            return 0;
        }

        try
        {
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            using var controller = new NotesController(application, new NoteStore(directory));
            var showWaiter = Listen(showRequest, application.Dispatcher, controller.ShowAll);
            var newNoteWaiter = Listen(newNoteRequest, application.Dispatcher, controller.NewNote);
            try
            {
                controller.Start(newNote);
                return application.Run();
            }
            finally
            {
                showWaiter.Unregister(null);
                newNoteWaiter.Unregister(null);
            }
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    private static RegisteredWaitHandle Listen(WaitHandle request, Dispatcher dispatcher, Action command) =>
        ThreadPool.RegisterWaitForSingleObject(request, (_, _) => dispatcher.BeginInvoke(command),
            null, Timeout.Infinite, executeOnlyOnce: false);
}

internal sealed class NotesController : IDisposable
{
    private readonly Application application;
    private readonly NoteStore store;
    private readonly NotesDocument document;
    private readonly Dictionary<Guid, NoteWindow> windows = new();
    private readonly DispatcherTimer saveTimer;
    private Forms.NotifyIcon? tray;
    private Forms.ContextMenuStrip? menu;
    private bool exiting;
    private bool saveErrorShown;

    internal NotesController(Application application, NoteStore store)
    {
        this.application = application;
        this.store = store;
        document = store.Load();
        saveTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
        saveTimer.Tick += (_, _) => SaveNow();
    }

    internal void Start(bool newNote)
    {
        var visible = document.Notes.Where(note => !note.Hidden).ToArray();
        if (newNote)
        {
            NewNote();
            application.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(InitializeTray));
            foreach (var note in visible)
            {
                application.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    if (!exiting && !note.Hidden && document.Notes.Contains(note))
                        GetWindow(note).Reveal(edit: false);
                }));
            }
            return;
        }

        InitializeTray();
        if (visible.Length == 0) ShowAll();
        else ShowNotes(visible);
    }

    private void InitializeTray()
    {
        if (exiting || tray is not null) return;
        menu = new Forms.ContextMenuStrip();
        menu.Items.Add("新建便签", null, (_, _) => NewNote());
        menu.Items.Add("显示全部便签", null, (_, _) => ShowAll());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出桌面便签", null, (_, _) => Exit());
        tray = new Forms.NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "GlassDesk 桌面便签",
            ContextMenuStrip = menu,
            Visible = true,
        };
        tray.DoubleClick += (_, _) => ShowAll();
    }

    internal void ShowAll()
    {
        if (exiting) return;
        if (document.Notes.Count == 0) NewNote();
        else ShowNotes(document.Notes);
    }

    private void ShowNotes(IReadOnlyList<NoteState> notes)
    {
        foreach (var note in notes) GetWindow(note).Reveal(edit: false);
        GetWindow(notes[notes.Count - 1]).Activate();
    }

    internal void NewNote()
    {
        if (exiting) return;
        var state = new NoteState();
        document.Notes.Add(state);
        GetWindow(state).Reveal(edit: true);
    }

    private NoteWindow GetWindow(NoteState note)
    {
        if (windows.TryGetValue(note.Id, out var opened)) return opened;
        var window = new NoteWindow(note, ScheduleSave, RemoveNote);
        windows.Add(note.Id, window);
        return window;
    }

    private void RemoveNote(NoteWindow window)
    {
        if (!TryPersist(() => store.Remove(document, window.State))) return;
        saveTimer.Stop();
        windows.Remove(window.State.Id);
        window.CloseWindow();
    }

    private void ScheduleSave()
    {
        if (exiting) return;
        saveTimer.Stop();
        saveTimer.Start();
    }

    private bool SaveNow()
    {
        saveTimer.Stop();
        return TryPersist(() => store.Save(document));
    }

    private bool TryPersist(Action save)
    {
        try
        {
            save();
            saveErrorShown = false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SerializationException)
        {
            if (!saveErrorShown && tray is not null)
            {
                saveErrorShown = true;
                tray.ShowBalloonTip(5000, "便签保存失败", "请检查插件目录是否可写。便签仍在当前窗口中。", Forms.ToolTipIcon.Warning);
            }
            return false;
        }
    }

    private void Exit()
    {
        if (!SaveNow()) return;
        exiting = true;
        foreach (var window in windows.Values) window.CloseWindow();
        application.Shutdown();
    }

    public void Dispose()
    {
        saveTimer.Stop();
        if (tray is not null)
        {
            tray.Visible = false;
            tray.Dispose();
        }
        menu?.Dispose();
    }
}
