using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Threading;
using GlassDesk.Platform.Displays;
using GlassDesk.Rendering;

namespace GlassDesk.Launcher;

public partial class LauncherWindow
{
    private static readonly TimeSpan UnifiedFrameStallTimeout = TimeSpan.FromMilliseconds(750);
    private NativePresentationClock? _unifiedFrameClock;
    private DispatcherTimer? _unifiedStallTimer;
    private long _lastUnifiedProgressAt;
    private bool _unifiedClockDriving;

    private bool StartUnifiedClock()
    {
        if (!_unifiedActive || _unifiedPresenter is null) return false;
        try
        {
            var rate = DisplayService.RefreshForWindow(Handle) ?? throw new NotSupportedException("Animation display refresh is unavailable.");
            _unifiedFrameClock ??= new NativePresentationClock(rate.Numerator, rate.Denominator,
                _unifiedPresenter.FrameLatencyHandle, OnUnifiedClockFrame, FailUnifiedTransition);
            _unifiedFrameClock.SetRefreshRate(rate.Numerator, rate.Denominator);
            _unifiedClockDriving = true;
            _unifiedFrameClock.RequestFrame();
            if (_unifiedStallTimer is null)
            {
                _unifiedStallTimer = new DispatcherTimer(DispatcherPriority.Input, Dispatcher);
                _unifiedStallTimer.Tick += OnUnifiedStallTimerTick;
            }
            _lastUnifiedProgressAt = Stopwatch.GetTimestamp();
            _unifiedStallTimer.Interval = UnifiedFrameStallTimeout;
            _unifiedStallTimer.Start();
            return true;
        }
        catch (Exception error) when (IsUnifiedFailure(error) || error is System.ComponentModel.Win32Exception)
        { _unifiedClockDriving = false; FailUnifiedTransition(error); return false; }
    }

    private void OnUnifiedClockFrame()
    {
        var clock = _unifiedFrameClock;
        if (clock is null || !_transformActive || !_unifiedClockDriving) return;
        OnContainerTransformRendering(this, EventArgs.Empty);
        if (ReferenceEquals(clock, _unifiedFrameClock) && _transformActive && _unifiedClockDriving)
        {
            if (_unifiedFrameSubmitted || _transformMaterialWaitAt != 0 || _unifiedSourceWaitAt != 0)
                _lastUnifiedProgressAt = Stopwatch.GetTimestamp();
            if (_unifiedSourceWaitAt != 0) clock.KeepUnusedAdmission();
            clock.RequestFrame();
        }
    }

    private void OnUnifiedStallTimerTick(object? sender, EventArgs e)
    {
        var remaining = UnifiedFrameStallTimeout - Stopwatch.GetElapsedTime(_lastUnifiedProgressAt);
        if (remaining > TimeSpan.Zero)
        {
            _unifiedStallTimer!.Interval = remaining;
            return;
        }

        // A missing swap-chain signal can leave the launcher at the first frame.
        // Complete this transition in WPF and let the next request retry the native path.
        DisposeUnifiedTransition();
        CompleteContainerTransform(_transformEndTimeline);
    }

    private void StopUnifiedClock()
    {
        _unifiedStallTimer?.Stop();
        _unifiedFrameClock?.Stop(); _unifiedClockDriving = false;
    }

    private void DisposeUnifiedClock()
    {
        _unifiedStallTimer?.Stop();
        var driving = _unifiedClockDriving;
        _unifiedFrameClock?.Dispose(); _unifiedFrameClock = null; _unifiedClockDriving = false;
        if (driving && _transformActive)
        {
            _lastTransformRenderingTime = TimeSpan.MinValue;
            CompositionTarget.Rendering += OnContainerTransformRendering;
        }
    }
}
