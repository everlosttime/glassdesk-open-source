using GlassDesk.Core.Input;
using GlassDesk.Core.Models.Settings;
using GlassDesk.Core.Storage;

namespace GlassDesk.AppServices.Tests;

public sealed class InteractionSettingsTests
{
    [Theory]
    [InlineData("XButton1")]
    [InlineData("WheelUp")]
    [InlineData("WheelDown")]
    public void MouseChordUsesExistingSaveConflictAndRollbackFlow(string key)
    {
        using var fixture = new Fixture();
        var binding = new ShortcutSettings { ToggleLauncher = new() { Enabled = true, Key = key }, NextPage = new(), PreviousPage = new(), ToggleGameSleep = new(), SelectWindowTopmost = new(), SelectStageWindow = new() };
        Assert.Null(fixture.Service.Apply(binding, new()));
        var before = File.ReadAllBytes(fixture.Data.Settings.FilePath);
        using (File.Open(fixture.Data.Settings.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.NotNull(fixture.Service.Apply(Bound("Q"), new()));
        Assert.Equal(key, fixture.Data.Settings.Current.Shortcuts.ToggleLauncher.Key);
        Assert.Equal(before, File.ReadAllBytes(fixture.Data.Settings.FilePath));
        Assert.Equal(InputAction.ToggleLauncher, fixture.Service.ResolveAction(fixture.Registry.Items.Single().Key));
    }
    [Fact]
    public void ConflictPreservesOldBindingAndPersistedSettings()
    {
        using var fixture = new Fixture();
        Assert.Null(fixture.Service.Apply(Bound("Q"), new()));
        var before = File.ReadAllBytes(fixture.Data.Settings.FilePath);
        fixture.Registry.RejectKey = 'W';
        Assert.NotNull(fixture.Service.Apply(Bound("W"), new()));
        Assert.Equal("Q", fixture.Data.Settings.Current.Shortcuts.ToggleLauncher.Key);
        Assert.Equal(before, File.ReadAllBytes(fixture.Data.Settings.FilePath));
        Assert.Equal(InputAction.ToggleLauncher, fixture.Service.ResolveAction(fixture.Registry.Items.Single().Key));
    }

    [Fact]
    public void SaveFailureRestoresMemoryAndOldRegistration()
    {
        using var fixture = new Fixture();
        Assert.Null(fixture.Service.Apply(Bound("Q"), new()));
        var before = File.ReadAllBytes(fixture.Data.Settings.FilePath);
        using (File.Open(fixture.Data.Settings.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.NotNull(fixture.Service.Apply(Bound("W"), new() { DockDisplayId = "missing" }));
        Assert.Equal("Q", fixture.Data.Settings.Current.Shortcuts.ToggleLauncher.Key);
        Assert.Null(fixture.Data.Settings.Current.Display.DockDisplayId);
        Assert.Equal(before, File.ReadAllBytes(fixture.Data.Settings.FilePath));
        Assert.Equal((uint)'Q', fixture.Registry.Items.Single().Value.VirtualKey);
    }

    [Fact]
    public void LegacyPointerFlagsStayDisabledWhileHotkeysStillRegister()
    {
        using var fixture = new Fixture();
        var legacy = Bound("Q");
        legacy.MouseSideButtonsEnabled = true;
        legacy.HotCornersEnabled = true;
        legacy.HotCornerTarget = HotCorner.TopLeft;
        Assert.Null(fixture.Service.Apply(legacy, new(), persist: false));
        Assert.False(fixture.Data.Settings.Current.Shortcuts.MouseSideButtonsEnabled);
        Assert.False(fixture.Data.Settings.Current.Shortcuts.HotCornersEnabled);
        Assert.Equal(InputAction.ToggleLauncher, fixture.Service.ResolveAction(fixture.Registry.Items.Single().Key));
    }
    [Fact]
    public void SwappingActionsReusesExistingChordAndDisposalReleasesAll()
    {
        using var fixture = new Fixture();
        Assert.Null(fixture.Service.Apply(Bound("Q"), new()));
        var id = fixture.Registry.Items.Single().Key;
        var next = new ShortcutSettings { HideLauncher = Bound("Q").ToggleLauncher, NextPage = new(), PreviousPage = new(), ToggleGameSleep = new(), SelectWindowTopmost = new(), SelectStageWindow = new() };
        Assert.Null(fixture.Service.Apply(next, new()));
        Assert.Equal(InputAction.HideLauncher, fixture.Service.ResolveAction(id));
        fixture.Service.Dispose();
        Assert.Empty(fixture.Registry.Items);
    }

    [Fact]
    public void GameSleepUsesConflictRollbackRebindingAndClearFlow()
    {
        using var fixture = new Fixture();
        var shortcuts = new ShortcutSettings { NextPage = new(), PreviousPage = new(), SelectWindowTopmost = new(), SelectStageWindow = new() };
        Assert.Null(fixture.Service.Apply(shortcuts, new()));
        var original = Assert.Single(fixture.Registry.Items);
        Assert.Equal(new HotkeyChord(3, 71), original.Value);
        Assert.Equal(InputAction.ToggleGameSleep, fixture.Service.ResolveAction(original.Key));
        fixture.Registry.RejectKey = 119; // F8
        shortcuts.ToggleGameSleep = new() { Enabled = true, Key = "F8" };
        Assert.NotNull(fixture.Service.Apply(shortcuts, new()));
        Assert.Equal(original, Assert.Single(fixture.Registry.Items));
        Assert.Equal("Ctrl+Alt+G", fixture.Data.Settings.Current.Shortcuts.ToggleGameSleep.Describe());
        fixture.Registry.RejectKey = 0;
        Assert.Null(fixture.Service.Apply(shortcuts, new()));
        Assert.Equal(InputAction.None, fixture.Service.ResolveAction(original.Key));
        var rebound = Assert.Single(fixture.Registry.Items);
        Assert.Equal(new HotkeyChord(0, 119), rebound.Value);
        Assert.Equal(InputAction.ToggleGameSleep, fixture.Service.ResolveAction(rebound.Key));
        shortcuts.ToggleGameSleep = new();
        Assert.Null(fixture.Service.Apply(shortcuts, new()));
        Assert.Empty(fixture.Registry.Items);
        var reload = new SettingsStore(fixture.Data.Settings.FilePath);
        reload.Load();
        Assert.False(reload.Current.Shortcuts.ToggleGameSleep.Enabled);
    }

    [Fact]
    public void DesktopNotesAvailabilityGatesTheRegistrationAndPreservesTheCustomBinding()
    {
        using var fixture = new Fixture();
        var settings = Bound("Q");
        Assert.Null(fixture.Service.Apply(settings, new(), desktopNotesAvailable: true));
        var original = Assert.Single(fixture.Registry.Items, pair => pair.Value == new HotkeyChord(3, 'N'));
        Assert.Equal(InputAction.NewDesktopNote, fixture.Service.ResolveAction(original.Key));

        settings.NewDesktopNote = new() { Enabled = true, Control = true, Alt = true, Key = "M" };
        Assert.Null(fixture.Service.Apply(settings, new(), desktopNotesAvailable: true));
        Assert.DoesNotContain(fixture.Registry.Items.Values, chord => chord.VirtualKey == 'N');
        Assert.Contains(new HotkeyChord(3, 'M'), fixture.Registry.Items.Values);

        Assert.Null(fixture.Service.Initialize(settings, new(), out _, desktopNotesAvailable: false));
        Assert.DoesNotContain(fixture.Registry.Items.Values, chord => chord.VirtualKey == 'M');
        Assert.Equal("Ctrl+Alt+M", fixture.Data.Settings.Current.Shortcuts.NewDesktopNote.Describe());

        Assert.Null(fixture.Service.Initialize(settings, new(), out _, desktopNotesAvailable: true));
        Assert.Contains(new HotkeyChord(3, 'M'), fixture.Registry.Items.Values);
    }

    [Fact]
    public void RemovingStageManagerFreesItsHotkeyWithoutDeletingTheBinding()
    {
        using var fixture = new Fixture();
        var shortcuts = Bound("Q");
        shortcuts.SelectStageWindow = new() { Enabled = true, Control = true, Alt = true, Key = "M" };
        Assert.Null(fixture.Service.Apply(shortcuts, new(), stageManagerAvailable: true));
        var stage = Assert.Single(fixture.Registry.Items, pair => pair.Value.VirtualKey == 'M');
        Assert.Equal(InputAction.SelectStageWindow, fixture.Service.ResolveAction(stage.Key));

        Assert.Null(fixture.Service.Initialize(shortcuts, new(), out _, stageManagerAvailable: false));
        Assert.DoesNotContain(stage.Key, fixture.Registry.Items);
        Assert.Equal("Ctrl+Alt+M", fixture.Data.Settings.Current.Shortcuts.SelectStageWindow.Describe());

        Assert.Null(fixture.Service.Initialize(shortcuts, new(), out _, stageManagerAvailable: true));
        Assert.Contains(new HotkeyChord(3, 'M'), fixture.Registry.Items.Values);
    }

    [Fact]
    public void DesktopNoteConflictOnStartupKeepsBuiltInActionsAndClearRemovesTheBinding()
    {
        using var fixture = new Fixture();
        var settings = Bound("Q");
        fixture.Registry.RejectKey = 'N';
        Assert.Null(fixture.Service.Initialize(settings, new(), out var warning, desktopNotesAvailable: true));
        Assert.Contains("桌面便签", warning);
        Assert.Equal(InputAction.ToggleLauncher, fixture.Service.ResolveAction(Assert.Single(fixture.Registry.Items).Key));
        settings.NewDesktopNote = new() { Enabled = true, Key = "WheelUp" };
        Assert.NotNull(fixture.Service.Apply(settings, new(), desktopNotesAvailable: true));
        settings.NewDesktopNote = new();
        Assert.Null(fixture.Service.Apply(settings, new(), desktopNotesAvailable: true));
        Assert.False(fixture.Data.Settings.Current.Shortcuts.NewDesktopNote.IsBound);
    }

    private static ShortcutSettings Bound(string key) => new() { ToggleLauncher = new() { Enabled = true, Control = true, Alt = true, Key = key }, NextPage = new(), PreviousPage = new(), ToggleGameSleep = new(), SelectWindowTopmost = new(), SelectStageWindow = new() };
    private sealed class Registry : IHotkeyRegistry
    {
        public readonly Dictionary<int, HotkeyChord> Items = [];
        public uint RejectKey;
        public bool TryRegister(int id, HotkeyChord chord, out int errorCode)
        {
            errorCode = 1409;
            if (chord.VirtualKey == RejectKey || Items.ContainsValue(chord)) return false;
            Items.Add(id, chord); errorCode = 0; return true;
        }
        public bool Unregister(int id) => Items.Remove(id);
        public void Dispose() => Items.Clear();
    }
    private sealed class Fixture : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "GlassDesk-P6-test-" + Guid.NewGuid().ToString("n"));
        public AppPaths Paths { get; }
        public GlassDeskDataStore Data { get; }
        public Registry Registry { get; } = new();
        public InteractionSettingsService Service { get; }
        public Fixture() { Paths = new AppPaths(root); Data = new(Paths); Data.LoadAll(); Service = new(Data.Settings, Registry); }
        public void Dispose() { Service.Dispose(); if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
