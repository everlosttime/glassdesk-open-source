using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Threading.Channels;
using GlassDesk.Core.Models.Settings;
using GlassDesk.Core.Storage;

namespace GlassDesk.App;

internal sealed partial class AppHost
{
    private const string NaiwaComponentMissing = "当前安装缺少奶娃回收站运行组件。";

    private static string NaiwaExecutable => Path.Combine(AppContext.BaseDirectory, "components", "Naiwa", "GlassDesk.Naiwa.exe");
    private string NaiwaRoot => Path.Combine(_data!.Paths.RootDirectory, "naiwa");
    private string NaiwaStateDirectory => Path.Combine(NaiwaRoot, "state");
    private NaiwaSession? _naiwa;
    private bool _naiwaExitedThisSession, _naiwaWasEnabled;
    private bool _naiwaPluginAvailable, _naiwaPreparationPending;
    private Task _naiwaPreparation = Task.CompletedTask;
    private Task _naiwaCleanup = Task.CompletedTask;
    private string? _naiwaAssetsDirectory;
    private string? _naiwaStatus;

    private void InitializeNaiwaPlugin()
    {
        LoadNaiwaOptions();
        try
        {
            _naiwaPluginAvailable = _data!.Plugins.HasNaiwaRecycleBin();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _naiwaPluginAvailable = false;
        }
    }

    private void LoadNaiwaOptions()
    {
        var settings = _data!.Settings.Current;
        if (settings.NaiwaOptions is not null) return;

        var legacy = Path.Combine(NaiwaStateDirectory, "settings.ini");
        try
        {
            settings.NaiwaOptions = File.Exists(legacy) ? NaiwaOptions.FromLegacyIni(File.ReadLines(legacy)) : new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            settings.NaiwaOptions = new();
        }
    }

    private string? RunNaiwaAction(string action)
    {
        if (_naiwa is not { } session) return "奶娃回收站当前未运行。";
        if (action == "hungry")
            return session.SendAction("hungry") ? null : "奶娃回收站正在启动，请稍后重试。";
        if (action != "stop") return "不支持的回收站操作。";

        OnNaiwaEnded(session, null);
        return null;
    }

    private void OnNaiwaPluginAvailabilityChanged(bool available)
    {
        if (_shuttingDown || _disposed || _naiwaPluginAvailable == available) return;
        _naiwaPluginAvailable = available;
        ReconcileNaiwa();
        if (!available && _data is { } data)
        {
            _naiwaAssetsDirectory = null;
            _naiwaCleanup = ClearUnusedNaiwaAssetsAsync(data.Plugins, _naiwaCleanup);
        }
    }

    private async Task PrepareNaiwaAssetsAsync(LocalPluginStore plugins)
    {
        _naiwaPreparationPending = true;
        SetNaiwaStatus("正在准备奶娃回收站…");
        try
        {
            var directory = await Task.Run(plugins.PrepareNaiwaAssets);
            if (_naiwaPluginAvailable) _naiwaAssetsDirectory = directory;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            if (_naiwaPluginAvailable && _data?.Settings.Current.Appearance.NaiwaEnabled == true)
            {
                _naiwaExitedThisSession = true;
                SetNaiwaStatus("奶娃回收站准备失败：" + ex.Message);
            }
        }
        finally
        {
            _naiwaPreparationPending = false;
        }
        ReconcileNaiwa();
    }

    private static async Task ClearUnusedNaiwaAssetsAsync(LocalPluginStore plugins, Task previousCleanup)
    {
        await previousCleanup.ConfigureAwait(false);
        try
        {
            await Task.Run(plugins.ClearUnusedNaiwaAssets).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("无法清理奶娃回收站插件缓存：{0}", ex.Message);
        }
    }

    private void ReconcileNaiwa()
    {
        if (_shuttingDown || _disposed || _data is null || _performance is null) return;
        var enabled = _naiwaPluginAvailable && _data.Settings.Current.Appearance.NaiwaEnabled;
        if (!enabled)
        {
            if (!_naiwaWasEnabled) return;
            _naiwaWasEnabled = _naiwaExitedThisSession = false;
            StopNaiwa();
            SetNaiwaStatus(null);
            return;
        }

        _naiwaWasEnabled = true;
        var sleeping = _performance.IsSuppressionRequested;
        var options = _data.Settings.Current.NaiwaOptions!;
        if (_naiwa is { } current)
        {
            current.Update(sleeping, options);
            return;
        }
        if (_naiwaExitedThisSession || sleeping || _naiwaPreparationPending) return;
        if (!File.Exists(NaiwaExecutable))
        {
            _naiwaExitedThisSession = true;
            SetNaiwaStatus(NaiwaComponentMissing);
            return;
        }
        if (_naiwaAssetsDirectory is not { } assets)
        {
            _naiwaPreparation = PrepareNaiwaAssetsAsync(_data.Plugins);
            return;
        }

        try
        {
            _naiwa = new NaiwaSession(NaiwaExecutable, assets, NaiwaStateDirectory, options,
                (session, error) => _application.Dispatcher.BeginInvoke(() => OnNaiwaEnded(session, error)));
            SetNaiwaStatus(null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            _naiwaExitedThisSession = true;
            SetNaiwaStatus("奶蛙启动失败：" + ex.Message);
        }
    }

    private void OnNaiwaEnded(NaiwaSession session, string? error)
    {
        if (!ReferenceEquals(_naiwa, session)) return;
        _naiwaExitedThisSession = true;
        StopNaiwa();
        SetNaiwaStatus(error ?? "奶娃回收站本次已退出。重新启用或重启 GlassDesk 可恢复。");
    }

    private void StopNaiwa()
    {
        var session = _naiwa;
        _naiwa = null;
        session?.Dispose();
    }

    private void SetNaiwaStatus(string? status)
    {
        _naiwaStatus = status;
        _settings?.ShowNaiwaStatus(status);
    }

    private sealed class NaiwaSession : IDisposable
    {
        private readonly NamedPipeServerStream _pipe;
        private readonly Process _process;
        private readonly Microsoft.Win32.SafeHandles.SafeFileHandle _job;
        private readonly Lock _stateGate = new();
        private readonly Channel<string> _commands = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
        private bool _sleeping, _ready;
        private NaiwaOptions _options;

        internal NaiwaSession(string executable, string assets, string state, NaiwaOptions options, Action<NaiwaSession, string?> ended)
        {
            _options = options;
            var pipeName = "GlassDesk.Naiwa." + Guid.NewGuid().ToString("N");
            _pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                _job = NaiwaProcessJob.Create();
                var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true };
                foreach (var argument in new[] { "--managed", pipeName, assets, state }) start.ArgumentList.Add(argument);
                _process = Process.Start(start) ?? throw new IOException("未能创建奶蛙进程。");
                try { NaiwaProcessJob.Assign(_job, _process.SafeHandle); }
                catch
                {
                    // The child has received no startup state and exits when the pipe closes.
                    _process.Dispose();
                    throw;
                }
            }
            catch
            {
                _pipe.Dispose();
                _job?.Dispose();
                throw;
            }
            _ = ConnectAsync(ended);
        }

        internal void Update(bool sleeping, NaiwaOptions options)
        {
            lock (_stateGate)
            {
                if (_sleeping != sleeping)
                {
                    _sleeping = sleeping;
                    if (_ready) _commands.Writer.TryWrite(sleeping ? "sleep" : "wake");
                }
                if (!ReferenceEquals(_options, options))
                {
                    _options = options;
                    if (_ready) _commands.Writer.TryWrite(options.ToPipeCommand());
                }
            }
        }

        internal bool SendAction(string action)
        {
            lock (_stateGate) return _ready && _commands.Writer.TryWrite(action);
        }

        private async Task ConnectAsync(Action<NaiwaSession, string?> ended)
        {
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
                await _pipe.WaitForConnectionAsync(deadline.Token).ConfigureAwait(false);
                using var reader = new StreamReader(_pipe, leaveOpen: true);
                await using var writer = new StreamWriter(_pipe, leaveOpen: true) { AutoFlush = true };
                bool initial;
                lock (_stateGate) initial = _sleeping;
                await writer.WriteLineAsync(initial ? "sleep" : "wake").ConfigureAwait(false);
                if (await reader.ReadLineAsync(deadline.Token).ConfigureAwait(false) != "ready")
                    throw new IOException("奶蛙未完成启动。");
                // Read the newest visibility and preferences together before first presentation.
                string options;
                lock (_stateGate)
                {
                    initial = _sleeping;
                    options = _options.ToPipeCommand();
                    _ready = true;
                }
                await writer.WriteLineAsync(initial ? "sleep" : "wake").ConfigureAwait(false);
                await writer.WriteLineAsync(options).ConfigureAwait(false);
                // Watch EOF alongside subsequent commands.
                var eof = reader.ReadLineAsync();
                while (true)
                {
                    var update = _commands.Reader.WaitToReadAsync().AsTask();
                    if (await Task.WhenAny(eof, update).ConfigureAwait(false) == eof
                        || !await update.ConfigureAwait(false)) break;
                    if (_commands.Reader.TryRead(out var command))
                        await writer.WriteLineAsync(command).ConfigureAwait(false);
                }
                ended(this, null);
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
            {
                ended(this, "奶蛙进程连接中断：" + ex.Message);
            }
        }

        public void Dispose()
        {
            _commands.Writer.TryComplete();
            _pipe.Dispose();
            try
            {
                if (!_process.WaitForExit(2000))
                {
                    _process.Kill();
                    _process.WaitForExit(2000);
                }
            }
            catch (InvalidOperationException) when (_process.HasExited) { }
            finally { _job.Dispose(); _process.Dispose(); }
        }
    }
}
