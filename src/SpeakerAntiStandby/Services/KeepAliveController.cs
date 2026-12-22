using SpeakerAntiStandby.Audio;
using SpeakerAntiStandby.Configuration;

namespace SpeakerAntiStandby.Services;

public sealed class KeepAliveController : IDisposable
{
    private readonly object _sync = new();
    private readonly object _lifecycleSync = new();
    private readonly AppLogger _logger;
    private AudioPlaybackService? _playback;
    private AudioActivityMonitor? _monitor;
    private System.Threading.Timer? _timer;
    private AppSettings? _settings;
    private DateTime _silenceSinceUtc;
    private DateTime _nextPlaybackUtc;
    private string _status = "Gestoppt";
    private string _lastPublishedStatus = string.Empty;
    private string _lastStateSignature = string.Empty;
    private Guid _activePlaybackId;
    private bool _isRunning;
    private bool _ownPlaybackActive;
    private bool _playbackStartPending;
    private bool _disposed;
    private int _tickActive;

    public KeepAliveController(AppLogger logger)
    {
        _logger = logger;
    }

    public event Action<string>? StatusChanged;
    public event Action? StateChanged;
    public event Action<Exception>? ErrorOccurred;

    public bool IsRunning
    {
        get
        {
            lock (_sync)
            {
                return _isRunning;
            }
        }
    }

    public bool IsPlaybackActive
    {
        get
        {
            lock (_sync)
            {
                return _ownPlaybackActive || _playbackStartPending || _playback?.IsPlaying == true;
            }
        }
    }

    public DateTime? NextPlaybackUtc
    {
        get
        {
            lock (_sync)
            {
                return _isRunning && _nextPlaybackUtc != default ? _nextPlaybackUtc : null;
            }
        }
    }

    public string Status
    {
        get
        {
            lock (_sync)
            {
                return _status;
            }
        }
    }

    public void Start(AppSettings settings)
    {
        SettingsValidator.Validate(settings);
        lock (_lifecycleSync)
        {
            lock (_sync)
            {
                ThrowIfDisposed();
            }

            StopCore();
            var playback = new AudioPlaybackService();
            var monitor = new AudioActivityMonitor();
            playback.PlaybackCompleted += OnPlaybackCompleted;
            monitor.ErrorOccurred += OnMonitorError;

            try
            {
                monitor.Start(settings.DeviceId, settings.SilenceThreshold, settings.ActivityHoldMilliseconds);
                lock (_sync)
                {
                    ThrowIfDisposed();
                    _settings = settings.Clone();
                    _playback = playback;
                    _monitor = monitor;
                    _isRunning = true;
                    _activePlaybackId = Guid.Empty;
                    _ownPlaybackActive = false;
                    _playbackStartPending = false;
                    _silenceSinceUtc = DateTime.UtcNow;
                    _nextPlaybackUtc = _silenceSinceUtc.AddMinutes(settings.IntervalMinutes);
                    _timer = new System.Threading.Timer(Tick, null, TimeSpan.Zero, TimeSpan.FromMilliseconds(250));
                    _status = $"Überwachung aktiv. Nächste Wiedergabe um {_nextPlaybackUtc.ToLocalTime():HH:mm:ss} Uhr.";
                }

                _logger.Info($"Überwachung gestartet. Intervall: {settings.IntervalMinutes} Minuten.");
                PublishCurrentState();
            }
            catch
            {
                lock (_sync)
                {
                    _isRunning = false;
                    _timer?.Dispose();
                    _timer = null;
                    if (ReferenceEquals(_monitor, monitor))
                    {
                        _monitor = null;
                    }

                    if (ReferenceEquals(_playback, playback))
                    {
                        _playback = null;
                    }

                    _settings = null;
                    _activePlaybackId = Guid.Empty;
                    _ownPlaybackActive = false;
                    _playbackStartPending = false;
                }

                monitor.ErrorOccurred -= OnMonitorError;
                playback.PlaybackCompleted -= OnPlaybackCompleted;
                monitor.Dispose();
                playback.Dispose();
                throw;
            }
        }
    }

    public void Stop()
    {
        lock (_lifecycleSync)
        {
            StopCore();
        }
    }

    public void PlayNow(AppSettings settings)
    {
        SettingsValidator.Validate(settings);
        lock (_lifecycleSync)
        {
            Guid playbackId;
            AppSettings snapshot;
            lock (_sync)
            {
                ThrowIfDisposed();
                if (_isRunning)
                {
                    throw new InvalidOperationException("Stoppen Sie die Überwachung vor der Testwiedergabe.");
                }

                if (IsPlaybackActive)
                {
                    throw new InvalidOperationException("Es läuft bereits eine Wiedergabe.");
                }

                if (_playback == null)
                {
                    _playback = new AudioPlaybackService();
                    _playback.PlaybackCompleted += OnPlaybackCompleted;
                }

                snapshot = settings.Clone();
                _settings = snapshot;
                playbackId = Guid.NewGuid();
                _activePlaybackId = playbackId;
                _ownPlaybackActive = true;
                _playbackStartPending = true;
                _status = "Testwiedergabe läuft …";
            }

            try
            {
                PlaybackStart(snapshot, playbackId);
                PublishCurrentState();
            }
            catch (Exception exception)
            {
                HandleStartError(exception, playbackId);
                throw;
            }
        }
    }

    public void Dispose()
    {
        lock (_lifecycleSync)
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }
            }

            StopCore();
            lock (_sync)
            {
                _disposed = true;
            }
        }
    }

    private void StopCore()
    {
        System.Threading.Timer? timer;
        AudioActivityMonitor? monitor;
        AudioPlaybackService? playback;

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _isRunning = false;
            _ownPlaybackActive = false;
            _playbackStartPending = false;
            _activePlaybackId = Guid.Empty;
            _nextPlaybackUtc = default;
            _silenceSinceUtc = default;
            timer = _timer;
            _timer = null;
            monitor = _monitor;
            _monitor = null;
            playback = _playback;
            _playback = null;
            _settings = null;
            _status = "Gestoppt";
        }

        timer?.Dispose();
        if (monitor != null)
        {
            monitor.ErrorOccurred -= OnMonitorError;
            monitor.Dispose();
        }

        if (playback != null)
        {
            playback.PlaybackCompleted -= OnPlaybackCompleted;
            playback.Dispose();
        }

        PublishCurrentState();
    }

    private void Tick(object? state)
    {
        if (Interlocked.Exchange(ref _tickActive, 1) == 1)
        {
            return;
        }

        try
        {
            TickCore();
        }
        catch (Exception exception)
        {
            ReportError("Unerwarteter Fehler im Überwachungs-Timer", exception);
        }
        finally
        {
            Interlocked.Exchange(ref _tickActive, 0);
        }
    }

    private void TickCore()
    {
        AudioActivityMonitor monitor;
        AudioPlaybackService playback;
        lock (_sync)
        {
            if (!_isRunning || _disposed || _monitor == null || _playback == null || _settings == null)
            {
                return;
            }

            monitor = _monitor;
            playback = _playback;
        }

        if (monitor.IsExternalAudioActive)
        {
            HandleExternalAudio(monitor, playback);
            return;
        }

        var servicePlaying = playback.IsPlaying;
        AppSettings settings;
        Guid playbackId;
        lock (_sync)
        {
            if (!_isRunning || _disposed || !ReferenceEquals(monitor, _monitor) ||
                !ReferenceEquals(playback, _playback) || _settings == null)
            {
                return;
            }

            if (_ownPlaybackActive || _playbackStartPending || servicePlaying)
            {
                return;
            }

            settings = _settings;
            var now = DateTime.UtcNow;
            if (_silenceSinceUtc == default)
            {
                _silenceSinceUtc = now;
                _nextPlaybackUtc = now.AddMinutes(settings.IntervalMinutes);
            }

            if (_nextPlaybackUtc == default)
            {
                _nextPlaybackUtc = _silenceSinceUtc.AddMinutes(settings.IntervalMinutes);
            }

            if (now < _nextPlaybackUtc)
            {
                return;
            }

            playbackId = Guid.NewGuid();
            _activePlaybackId = playbackId;
            _playbackStartPending = true;
            _ownPlaybackActive = true;
            _nextPlaybackUtc = default;
            _status = "Audio-Datei wird abgespielt …";
        }

        monitor.SetOwnPlaybackActive(true);
        PublishCurrentState();

        try
        {
            PlaybackStart(settings, playbackId);
            StopIfExternalAudioStarted(playbackId, monitor, playback);
        }
        catch (Exception exception)
        {
            HandleStartError(exception, playbackId);
        }
    }

    private void HandleExternalAudio(AudioActivityMonitor monitor, AudioPlaybackService playback)
    {
        var servicePlaying = playback.IsPlaying;
        bool stopPlayback;
        lock (_sync)
        {
            if (!_isRunning || !ReferenceEquals(monitor, _monitor) || !ReferenceEquals(playback, _playback))
            {
                return;
            }

            _silenceSinceUtc = default;
            _nextPlaybackUtc = default;
            stopPlayback = _ownPlaybackActive || _playbackStartPending || servicePlaying;
            _activePlaybackId = Guid.Empty;
            _ownPlaybackActive = false;
            _playbackStartPending = false;
            _status = stopPlayback
                ? "Fremde Audioausgabe erkannt. Eigene Wiedergabe gestoppt."
                : "Fremde Audioausgabe aktiv. Intervall pausiert.";
        }

        if (stopPlayback)
        {
            monitor.SetOwnPlaybackActive(false);
            playback.Stop();
        }

        PublishCurrentState();
    }

    private void PlaybackStart(AppSettings settings, Guid playbackId)
    {
        AudioPlaybackService playback;
        lock (_sync)
        {
            if (_activePlaybackId != playbackId)
            {
                return;
            }

            playback = _playback ?? throw new InvalidOperationException("Die Wiedergabe ist nicht initialisiert.");
        }

        playback.Play(settings.AudioFilePath, settings.DeviceId, settings.Volume, playbackId);
        lock (_sync)
        {
            if (_activePlaybackId == playbackId)
            {
                _playbackStartPending = false;
            }
        }
    }

    private void StopIfExternalAudioStarted(Guid playbackId, AudioActivityMonitor monitor, AudioPlaybackService playback)
    {
        if (!monitor.IsExternalAudioActive)
        {
            return;
        }

        lock (_sync)
        {
            if (_activePlaybackId != playbackId || !ReferenceEquals(monitor, _monitor) ||
                !ReferenceEquals(playback, _playback))
            {
                return;
            }

            _activePlaybackId = Guid.Empty;
            _ownPlaybackActive = false;
            _playbackStartPending = false;
            _silenceSinceUtc = default;
            _nextPlaybackUtc = default;
            _status = "Fremde Audioausgabe erkannt. Eigene Wiedergabe gestoppt.";
        }

        monitor.SetOwnPlaybackActive(false);
        playback.Stop();
        PublishCurrentState();
    }

    private void HandleStartError(Exception exception, Guid playbackId)
    {
        AudioActivityMonitor? monitor;
        lock (_sync)
        {
            if (_activePlaybackId != playbackId)
            {
                return;
            }

            monitor = _monitor;
            _activePlaybackId = Guid.Empty;
            _playbackStartPending = false;
            _ownPlaybackActive = false;
            if (_isRunning && _settings != null)
            {
                _silenceSinceUtc = DateTime.UtcNow;
                _nextPlaybackUtc = _silenceSinceUtc.AddMinutes(_settings.IntervalMinutes);
            }

            _status = "Wiedergabe fehlgeschlagen. Details stehen im Protokoll.";
        }

        monitor?.SetOwnPlaybackActive(false);
        ReportError("Die Audio-Datei konnte nicht abgespielt werden", exception);
        PublishCurrentState();
    }

    private void OnPlaybackCompleted(object? sender, PlaybackCompletedEventArgs e)
    {
        AudioActivityMonitor? monitor;
        lock (_sync)
        {
            if (!ReferenceEquals(sender, _playback) || e.PlaybackId != _activePlaybackId)
            {
                return;
            }

            monitor = _monitor;
        }

        var externalAudioActive = monitor?.IsExternalAudioActive == true;
        lock (_sync)
        {
            if (!ReferenceEquals(sender, _playback) || e.PlaybackId != _activePlaybackId)
            {
                return;
            }

            _activePlaybackId = Guid.Empty;
            _playbackStartPending = false;
            _ownPlaybackActive = false;

            if (!_isRunning)
            {
                _status = e.Exception == null ? "Testwiedergabe beendet." : "Testwiedergabe fehlgeschlagen.";
            }
            else if (externalAudioActive)
            {
                _silenceSinceUtc = default;
                _nextPlaybackUtc = default;
                _status = "Fremde Audioausgabe aktiv. Intervall pausiert.";
            }
            else
            {
                var now = DateTime.UtcNow;
                _silenceSinceUtc = now;
                _nextPlaybackUtc = now.AddMinutes(_settings?.IntervalMinutes ?? 5);
                _status = e.Exception == null
                    ? $"Wiedergabe beendet. Nächste Wiedergabe um {_nextPlaybackUtc.ToLocalTime():HH:mm:ss} Uhr."
                    : "Wiedergabe fehlgeschlagen. Nächster Versuch nach dem Intervall.";
            }
        }

        monitor?.SetOwnPlaybackActive(false);
        if (e.Exception != null)
        {
            ReportError("Die Wiedergabe wurde mit einem Fehler beendet", e.Exception);
        }

        PublishCurrentState();
    }

    private void OnMonitorError(AudioActivityMonitor sender, Exception exception)
    {
        lock (_sync)
        {
            if (!_isRunning || !ReferenceEquals(sender, _monitor))
            {
                return;
            }

            _status = "Audioüberwachung fehlerhaft. Die Überwachung wird gestoppt.";
        }

        ReportError("Fehler in der Audio-Aktivitätsüberwachung", exception);
        PublishCurrentState();
        ThreadPool.QueueUserWorkItem(_ => StopAfterMonitorError(sender));
    }

    private void StopAfterMonitorError(AudioActivityMonitor sender)
    {
        lock (_lifecycleSync)
        {
            lock (_sync)
            {
                if (!ReferenceEquals(sender, _monitor))
                {
                    return;
                }
            }

            StopCore();
        }
    }

    private void ReportError(string message, Exception exception)
    {
        _logger.Error(message, exception);
        try
        {
            ErrorOccurred?.Invoke(exception);
        }
        catch (Exception eventException)
        {
            _logger.Error("Fehlermeldung konnte nicht veröffentlicht werden", eventException);
        }
    }

    private void PublishCurrentState()
    {
        PublishStatus(Status);
        PublishStateChanged();
    }

    private void PublishStatus(string message)
    {
        lock (_sync)
        {
            if (_lastPublishedStatus == message)
            {
                return;
            }

            _lastPublishedStatus = message;
        }

        try
        {
            StatusChanged?.Invoke(message);
        }
        catch (Exception exception)
        {
            _logger.Error("Statusmeldung konnte nicht veröffentlicht werden", exception);
        }
    }

    private void PublishStateChanged()
    {
        string signature;
        lock (_sync)
        {
            signature = $"{_status}|{_isRunning}|{_ownPlaybackActive}|{_playbackStartPending}|{_nextPlaybackUtc}";
            if (_lastStateSignature == signature)
            {
                return;
            }

            _lastStateSignature = signature;
        }

        try
        {
            StateChanged?.Invoke();
        }
        catch (Exception exception)
        {
            _logger.Error("Statusänderung konnte nicht veröffentlicht werden", exception);
        }
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(KeepAliveController));
        }
    }
}
