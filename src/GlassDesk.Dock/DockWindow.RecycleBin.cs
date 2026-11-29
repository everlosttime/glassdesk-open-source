using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GlassDesk.Core.Models;
using GlassDesk.Core.Models.Settings;
using GlassDesk.Platform;
using GlassDesk.Platform.Shell;

namespace GlassDesk.Dock;

public partial class DockWindow
{
    private const int RecycleChangedMessage = 0x8471;
    private HwndSource? _recycleSource;
    private uint _recycleNotification;
    private DispatcherTimer? _recycleRefreshTimer;
    private Task<long?>? _recycleCountQuery;
    private bool _recycleWatchEnabled, _recycleBusy;
    private long? _recycleCount;

    private void ApplyRecycleSlotMetrics(double scale, bool show)
    {
        DockPanel.SetDock(DockEntryRow, IsVertical ? System.Windows.Controls.Dock.Top : System.Windows.Controls.Dock.Left);
        DockPanel.SetDock(RecycleBinSlot, IsVertical ? System.Windows.Controls.Dock.Bottom : System.Windows.Controls.Dock.Right);
        RecycleBinSlot.Orientation = DockEntryRow.Orientation;
        RecycleBinSlot.HorizontalAlignment = IsVertical ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        RecycleBinSlot.VerticalAlignment = IsVertical ? VerticalAlignment.Stretch : VerticalAlignment.Center;
        DockEntryRow.HorizontalAlignment = IsVertical ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        DockEntryRow.VerticalAlignment = IsVertical ? VerticalAlignment.Stretch : VerticalAlignment.Center;
        RecycleBinButton.Width = (IsVertical ? 64 : 48) * scale;
        RecycleBinButton.Height = (IsVertical ? 48 : 64) * scale;
        RecycleBinSeparator.Width = IsVertical ? double.NaN : DockSettings.RecycleBinSeparatorLength * scale;
        RecycleBinSeparator.Height = IsVertical ? DockSettings.RecycleBinSeparatorLength * scale : double.NaN;
        RecycleBinDividerLine.Width = (IsVertical ? 24 : 1) * scale;
        RecycleBinDividerLine.Height = (IsVertical ? 1 : 24) * scale;
        RecycleBinTile.Width = RecycleBinTile.Height = DockSettings.FixedIconSize * scale;
        RecycleBinGlyph.Width = RecycleBinGlyph.Height = 40 * scale;
        RecycleBinTile.CornerRadius = new CornerRadius(16 * scale);
        RecycleDropHint.FontSize = 11 * scale;
        // The bottom corners taper inwards. Keep the full line within the glass outline.
        RecycleDropHint.Margin = new Thickness(18 * scale, 0, 18 * scale, 5 * scale);
        RecycleDropHint.HorizontalAlignment = IsVertical ? HorizontalAlignment.Center : HorizontalAlignment.Right;
        if (!show) SetRecycleDropFeedback(false);
        RecycleBinSlot.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        UpdateRecycleBinWatch();
    }

    private bool IsRecycleSlotAt((int X, int Y) pixel)
    {
        if (!RecycleBinSlot.IsVisible || PresentationSource.FromVisual(RecycleBinSlot) is null) return false;
        var point = RecycleBinSlot.PointFromScreen(new Point(pixel.X, pixel.Y));
        return new Rect(RecycleBinSlot.RenderSize).Contains(point);
    }

    private void OnRecycleBinClick(object sender, RoutedEventArgs e) => OpenRecycleBin();

    private void OpenRecycleBin()
    {
        if (!ShellExecutor.Open("shell:RecycleBinFolder", null, null).Started)
            ShowFailureNotice("回收站没能打开。");
    }

    private static string[]? RecycleDropPaths(DragEventArgs e)
    {
        if ((e.AllowedEffects & DragDropEffects.Move) == 0
            || e.Data.GetDataPresent(LauncherDragContract.SlotDataFormat, false)
            || !e.Data.GetDataPresent(DataFormats.FileDrop, false))
            return null;
        return e.Data.GetData(DataFormats.FileDrop, false) as string[];
    }

    private void OnRecycleSeparatorDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        SetRecycleDropFeedback(false);
    }

    private void OnRecycleDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var accept = !_recycleBusy && !_tileStrip.IsDragging && RecycleDropPaths(e)?.Any(RecycleBin.IsFilePathCandidate) == true;
        e.Effects = accept ? DragDropEffects.Move : DragDropEffects.None;
        SetRecycleDropFeedback(accept);
    }

    private void OnRecycleDragLeave(object sender, DragEventArgs e) => SetRecycleDropFeedback(false);

    private void SetRecycleDropFeedback(bool active)
    {
        if (RecycleDropHint is null) return;
        if (active == (RecycleDropHint.Visibility == Visibility.Visible)) return;
        RecycleDropHint.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        RecycleBinLidTilt.Angle = active ? -11 : 0;
        var brush = DockBuiltinIconBrush;
        RecycleBinTile.BorderBrush = active ? brush : null;
        RecycleBinTile.Background = active && brush is SolidColorBrush solid
            ? new SolidColorBrush(Color.FromArgb(36, solid.Color.R, solid.Color.G, solid.Color.B))
            : Brushes.Transparent;
    }

    private async void OnRecycleDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        SetRecycleDropFeedback(false);
        if (_recycleBusy || _tileStrip.IsDragging || RecycleDropPaths(e) is not { Length: > 0 } paths) return;
        if (!paths.Any(RecycleBin.IsFilePathCandidate))
        {
            ShowFailureNotice("当前仅支持本地固定磁盘上的文件和文件夹。");
            return;
        }

        // The target handles the move itself. Returning Move would let some sources delete originals.
        e.Effects = e.AllowedEffects & DragDropEffects.Copy;
        var snapshot = (string[])paths.Clone();
        var autoHide = _autoHide;
        autoHide?.PushSuppress(DateTime.UtcNow);
        _recycleBusy = true;
        try
        {
            var result = await RunRecycleShellAsync(() => RecycleBin.Recycle(snapshot));
            if (_recycleSource is null) return;
            var failures = result.Failures;
            if (failures.Count == 0)
                ShowTemporaryNotice($"已移入回收站 {result.Recycled} 项。");
            else
            {
                var summary = $"已移入 {result.Recycled} 项，{failures.Count} 项未能移入。";
                var details = string.Join(Environment.NewLine, failures.Take(3).Select(
                    item => $"{Path.GetFileName(item.Path?.TrimEnd('\\')) ?? "所选项目"} · {item.Reason}"));
                ShowFailureNotice($"{summary}{Environment.NewLine}{details}");
            }
        }
        catch (Exception error) when (error is IOException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            ShowFailureNotice("回收操作中断，请打开回收站核对已移入的项目。");
        }
        finally
        {
            _recycleBusy = false;
            autoHide?.PopSuppress(DateTime.UtcNow);
            await RefreshRecycleCountAsync();
            ScheduleRecycleRefresh(TimeSpan.FromMilliseconds(150));
        }
    }

    private async void OnRecycleMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        if (_recycleSource is null || RecycleBinButton.ContextMenu.IsOpen) return;
        var menu = new ContextMenu { PlacementTarget = RecycleBinButton, Placement = PlacementMode.Top };
        menu.Items.Add(MenuItem("打开回收站", OpenRecycleBin));
        var empty = MenuItem("清空回收站…", EmptyRecycleBin);
        empty.IsEnabled = !_recycleBusy && _recycleCount > 0;
        menu.Items.Add(empty);
        RecycleBinButton.ContextMenu = menu;
        OpenDockContextMenu(menu);
        await RefreshRecycleCountAsync();
        if (menu.IsOpen) empty.IsEnabled = !_recycleBusy && _recycleCount > 0;
    }

    private async void EmptyRecycleBin()
    {
        if (_recycleBusy) return;
        _recycleBusy = true;
        var owner = Handle;
        var autoHide = _autoHide;
        autoHide?.PushSuppress(DateTime.UtcNow);
        try
        {
            if (MessageBox.Show(this, "永久删除 Windows 回收站中当前用户在各磁盘上的所有项目？",
                "清空回收站", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            if (!await RunRecycleShellAsync(() => RecycleBin.EmptyAfterConfirmation(owner)))
                ShowFailureNotice("Windows 未能清空回收站。");
        }
        finally
        {
            _recycleBusy = false;
            autoHide?.PopSuppress(DateTime.UtcNow);
            await RefreshRecycleCountAsync();
            ScheduleRecycleRefresh(TimeSpan.FromMilliseconds(150));
        }
    }

    private static Task<T> RunRecycleShellAsync<T>(Func<T> operation)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { completion.SetResult(operation()); }
            catch (Exception error) { completion.SetException(error); }
        }) { IsBackground = true, Name = "GlassDesk Recycle Bin" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    private void AttachRecycleBinNotifications()
    {
        _recycleSource = HwndSource.FromHwnd(Handle);
        _recycleSource?.AddHook(OnRecycleBinWindowMessage);
        UpdateRecycleBinWatch();
        IsVisibleChanged += OnRecycleBinVisibilityChanged;
    }

    private async void OnRecycleBinVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        SetRecycleDropFeedback(false);
        if (e.NewValue is true) await RefreshRecycleCountAsync();
    }

    private void UpdateRecycleBinWatch()
    {
        if (_recycleSource is null || _recycleWatchEnabled == Settings.ShowRecycleBinEntry) return;
        _recycleWatchEnabled = Settings.ShowRecycleBinEntry;
        if (!_recycleWatchEnabled)
        {
            RecycleBin.UnregisterNotifications(_recycleNotification);
            _recycleNotification = 0;
            _recycleRefreshTimer?.Stop();
            _recycleCount = null;
            return;
        }
        _recycleNotification = RecycleBin.RegisterNotifications(_recycleSource.Handle, RecycleChangedMessage);
        _recycleRefreshTimer ??= new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
        _recycleRefreshTimer.Tick -= OnRecycleRefreshTick;
        _recycleRefreshTimer.Tick += OnRecycleRefreshTick;
        ScheduleRecycleRefresh(TimeSpan.FromMilliseconds(150));
    }

    private void StopRecycleBinNotifications()
    {
        IsVisibleChanged -= OnRecycleBinVisibilityChanged;
        _recycleRefreshTimer?.Stop();
        RecycleBin.UnregisterNotifications(_recycleNotification);
        _recycleSource?.RemoveHook(OnRecycleBinWindowMessage);
        _recycleSource = null;
    }

    private nint OnRecycleBinWindowMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == RecycleChangedMessage) ScheduleRecycleRefresh(TimeSpan.FromMilliseconds(150));
        return 0;
    }

    private void ScheduleRecycleRefresh(TimeSpan interval)
    {
        if (_recycleSource is null || _recycleRefreshTimer is not { } timer || !_recycleWatchEnabled) return;
        timer.Stop();
        timer.Interval = interval;
        timer.Start();
    }

    private async void OnRecycleRefreshTick(object? sender, EventArgs e)
    {
        _recycleRefreshTimer?.Stop();
        if (IsVisible && IsOpticalSurfaceVisible) await RefreshRecycleCountAsync();
        if (_recycleSource is not null && _recycleRefreshTimer?.IsEnabled == false)
            ScheduleRecycleRefresh(TimeSpan.FromSeconds(8));
    }

    private async Task RefreshRecycleCountAsync()
    {
        if (_recycleSource is null || !_recycleWatchEnabled) return;
        var query = _recycleCountQuery ??= Task.Run(RecycleBin.QueryItemCount);
        try
        {
            var count = await query;
            if (_recycleSource is null || !_recycleWatchEnabled) return;
            _recycleCount = count;
            RecycleBinButton.ToolTip = count is long items ? $"回收站（{items} 项）" : "回收站";
        }
        finally { if (ReferenceEquals(_recycleCountQuery, query)) _recycleCountQuery = null; }
    }
}
