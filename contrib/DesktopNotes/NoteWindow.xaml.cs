using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace GlassDesk.DesktopNotes;

public partial class NoteWindow : Window
{
    private readonly Action changed;
    private readonly Action<NoteWindow> remove;
    private IntPtr handle;
    private bool ready;
    private bool allowClose;

    internal NoteWindow(NoteState state, Action changed, Action<NoteWindow> remove)
    {
        State = state;
        this.changed = changed;
        this.remove = remove;

        InitializeComponent();
        MinWidth = NoteState.MinWidth;
        MaxWidth = NoteState.MaxWidth;
        MinHeight = NoteState.MinHeight;
        MaxHeight = NoteState.MaxHeight;
        Width = state.Width;
        Height = state.Height;
        Editor.Text = state.Text;
        ApplyLock();

        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            ApplyStyle();
        };
        Loaded += (_, _) =>
        {
            var cursor = Forms.Cursor.Position;
            var left = state.Left ?? cursor.X + 13;
            var top = state.Top ?? cursor.Y + 14;
            NativeWindow.Place(handle, left, top);
            // The first move can change the WPF device scale. Clamp again once the new bounds settle.
            Dispatcher.InvokeAsync(() =>
            {
                NativeWindow.Place(handle, left, top);
                ready = true;
                RememberBounds();
            }, DispatcherPriority.Loaded);
        };
        LocationChanged += (_, _) => RememberBounds();
        SizeChanged += (_, _) =>
        {
            RememberBounds();
        };
        Closing += OnClosing;
    }

    internal NoteState State { get; }

    internal void Reveal(bool edit)
    {
        State.Hidden = false;
        if (!IsVisible)
        {
            ShowActivated = edit;
            Show();
        }
        if (edit)
        {
            Activate();
            NativeWindow.RaiseIfInactive(handle, Topmost);
            Dispatcher.InvokeAsync(() => Editor.Focus(), DispatcherPriority.Input);
        }
        changed();
    }

    internal void CloseWindow()
    {
        allowClose = true;
        Close();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (allowClose) return;
        e.Cancel = true;
        Dispatcher.InvokeAsync(HideNote);
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e) => remove(this);

    private void HideNote()
    {
        State.Hidden = true;
        Hide();
        changed();
    }

    private void OnToggleLock(object sender, RoutedEventArgs e)
    {
        RememberBounds();
        State.Locked = !State.Locked;
        ApplyLock();
        changed();
    }

    private void ApplyLock()
    {
        PinIcon.Fill = State.Locked ? Brushes.White : Brushes.Transparent;
        PinButton.ToolTip = State.Locked ? "解锁位置和大小" : "固定位置和大小";
        AutomationProperties.SetName(PinButton, State.Locked ? "解除固定" : "固定位置");
        DragBar.Cursor = State.Locked ? Cursors.Arrow : Cursors.SizeAll;
        DragBar.ToolTip = State.Locked ? "便签已固定" : "拖动这里移动便签";
        ResizeGrip.Visibility = State.Locked ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnBeginDrag(object sender, MouseButtonEventArgs e)
    {
        if (State.Locked || e.LeftButton != MouseButtonState.Pressed) return;
        DragMove();
        RememberBounds();
    }

    private void OnResizeDrag(object sender, DragDeltaEventArgs e)
    {
        if (State.Locked) return;
        Width = NoteState.Clamp(Width + e.HorizontalChange, MinWidth, MaxWidth, 360);
        Height = NoteState.Clamp(Height + e.VerticalChange, MinHeight, MaxHeight, 252);
    }

    private void OnResizeComplete(object sender, DragCompletedEventArgs e)
    {
        if (!State.Locked) FitOnScreen();
    }

    private void FitOnScreen()
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (!IsVisible || !NativeWindow.GetWindowRect(handle, out var bounds)) return;
            NativeWindow.Place(handle, bounds.Left, bounds.Top);
            RememberBounds();
        }, DispatcherPriority.Loaded);
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (!ready) return;
        State.Text = Editor.Text;
        changed();
    }

    private void OnAppearanceClick(object sender, RoutedEventArgs e)
    {
        var dialog = new AppearanceWindow(State, this, SettingsButton);
        SettingsButton.Opacity = 0;
        try
        {
            if (dialog.ShowDialog() != true) return;
        }
        finally
        {
            SettingsButton.ClearValue(OpacityProperty);
        }
        State.Style = dialog.Result;
        if (!State.Locked)
        {
            Width = dialog.NoteWidth;
            Height = dialog.NoteHeight;
            FitOnScreen();
        }
        ApplyStyle();
        changed();
    }

    private void ApplyStyle()
    {
        var style = State.Style;
        var background = (Color)ColorConverter.ConvertFromString(style.Background);
        var ink = new SolidColorBrush((Color)ColorConverter.ConvertFromString(style.Foreground));
        var lightSurface = style.Opacity >= 50
            && (background.R * 299 + background.G * 587 + background.B * 114) >= 158000;
        Foreground = new SolidColorBrush(lightSurface ? Color.FromRgb(25, 35, 48) : Color.FromRgb(245, 248, 255));
        GlassPanel.BorderBrush = new SolidColorBrush(lightSurface
            ? Color.FromArgb(110, 50, 63, 82)
            : Color.FromArgb(128, 219, 236, 255));
        ApplyLock();
        Editor.Foreground = ink;
        Editor.CaretBrush = ink;
        Editor.FontSize = style.FontSize;
        Editor.FontFamily = new FontFamily(style.FontFamily);
        Topmost = style.Topmost;

        var alpha = (byte)Math.Round(style.Opacity * 255d / 100);
        GlassPanel.Background = new SolidColorBrush(Color.FromArgb(alpha, background.R, background.G, background.B));
    }

    private void RememberBounds()
    {
        if (!ready || !NativeWindow.GetWindowRect(handle, out var bounds)) return;
        State.Left = bounds.Left;
        State.Top = bounds.Top;
        State.Width = Width;
        State.Height = Height;
        changed();
    }
}
