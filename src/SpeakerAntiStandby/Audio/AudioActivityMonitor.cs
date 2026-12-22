using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
using SpeakerAntiStandby.Devices;

namespace SpeakerAntiStandby.Audio;

public sealed class AudioActivityMonitor : IDisposable
{
    private readonly AudioDeviceProvider _deviceProvider = new();
    private readonly object _sync = new();
    private readonly object _operationSync = new();
    private readonly int _ownProcessId = Environment.ProcessId;
    private WasapiLoopbackCapture? _capture;
    private MMDevice? _device;
    private MMDeviceEnumerator? _enumerator;
    private System.Threading.Timer? _sessionTimer;
    private float _threshold = 0.001f;
    private int _activityHoldMilliseconds = 750;
    private DateTime _lastExternalActivityUtc = DateTime.MinValue;
    private DateTime _ownPlaybackEndedUtc = DateTime.MinValue;
    private bool _ownPlaybackActive;
    private bool _externalAudioActive;
    private bool _stopping;
    private bool _disposed;

    public event Action<AudioActivityMonitor, Exception>? ErrorOccurred;

    public bool IsExternalAudioActive
    {
        get
        {
            lock (_sync)
            {
                if (!_externalAudioActive)
                {
                    return false;
                }

                var isActive = DateTime.UtcNow - _lastExternalActivityUtc
                    <= TimeSpan.FromMilliseconds(_activityHoldMilliseconds);
                if (!isActive)
                {
                    _externalAudioActive = false;
                }

                return isActive;
            }
        }
    }

    public void Start(string? deviceId, float threshold, int activityHoldMilliseconds)
    {
        lock (_operationSync)
        {
            lock (_sync)
            {
                ThrowIfDisposed();
            }

            StopCore();
            MMDeviceEnumerator? enumerator = null;
            MMDevice? device = null;
            WasapiLoopbackCapture? capture = null;

            try
            {
                device = _deviceProvider.OpenDevice(deviceId, out enumerator);
                capture = new WasapiLoopbackCapture(device);
                capture.ShareMode = AudioClientShareMode.Shared;
                capture.DataAvailable += OnDataAvailable;
                capture.RecordingStopped += OnRecordingStopped;

                lock (_sync)
                {
                    ThrowIfDisposed();
                    _threshold = threshold;
                    _activityHoldMilliseconds = Math.Max(100, activityHoldMilliseconds);
                    _stopping = false;
                    _lastExternalActivityUtc = DateTime.MinValue;
                    _ownPlaybackEndedUtc = DateTime.MinValue;
                    _externalAudioActive = false;
                    _ownPlaybackActive = false;
                    _device = device;
                    _enumerator = enumerator;
                    _capture = capture;
                }

                capture.StartRecording();
                lock (_sync)
                {
                    _sessionTimer = new System.Threading.Timer(PollSessions, capture, 500, 500);
                }
            }
            catch
            {
                System.Threading.Timer? timer;
                lock (_sync)
                {
                    _stopping = true;
                    timer = _sessionTimer;
                    _sessionTimer = null;
                    if (ReferenceEquals(_capture, capture))
                    {
                        _capture = null;
                        _device = null;
                        _enumerator = null;
                    }
                }

                DisposeResource(timer);
                CleanupCapture(capture);
                DisposeResource(device);
                DisposeResource(enumerator);
                throw;
            }
        }
    }

    public void SetOwnPlaybackActive(bool active)
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _ownPlaybackActive = active;
            if (!active)
            {
                _ownPlaybackEndedUtc = DateTime.UtcNow;
            }
        }
    }

    public void Stop()
    {
        lock (_operationSync)
        {
            StopCore();
        }
    }

    public void Dispose()
    {
        lock (_operationSync)
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
            }

            StopCore();
        }
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        Exception? error = null;
        lock (_sync)
        {
            if (_stopping || _disposed || !ReferenceEquals(sender, _capture) || _ownPlaybackActive ||
                DateTime.UtcNow - _ownPlaybackEndedUtc < TimeSpan.FromMilliseconds(500))
            {
                return;
            }

            try
            {
                var peak = AudioLevelCalculator.ComputePeak(e.Buffer, e.BytesRecorded, _capture?.WaveFormat);
                if (peak >= _threshold)
                {
                    MarkExternalActivityLocked();
                }
            }
            catch (Exception exception)
            {
                error = exception;
            }
        }

        if (error != null)
        {
            ReportError(error);
        }
    }

    private void PollSessions(object? state)
    {
        Exception? error = null;
        lock (_sync)
        {
            if (_stopping || _disposed || _device == null || !ReferenceEquals(state, _capture))
            {
                return;
            }

            try
            {
                var manager = _device.AudioSessionManager;
                try
                {
                    manager.RefreshSessions();
                    var sessions = manager.Sessions;
                    for (var index = 0; index < sessions.Count; index++)
                    {
                        using var session = sessions[index];
                        if (session.GetProcessID == (uint)_ownProcessId ||
                            session.State != AudioSessionState.AudioSessionStateActive)
                        {
                            continue;
                        }

                        var peak = session.AudioMeterInformation.MasterPeakValue;
                        if (peak >= _threshold)
                        {
                            MarkExternalActivityLocked();
                        }
                    }
                }
                finally
                {
                    manager.Dispose();
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
            }
            catch (Exception exception)
            {
                error = exception;
            }
        }

        if (error != null)
        {
            ReportError(error);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        bool ignore;
        lock (_sync)
        {
            ignore = _stopping || _disposed || !ReferenceEquals(sender, _capture);
        }

        if (e.Exception != null && !ignore)
        {
            ReportError(e.Exception);
        }
    }

    private void ReportError(Exception exception)
    {
        try
        {
            ErrorOccurred?.Invoke(this, exception);
        }
        catch
        {
        }
    }

    private void MarkExternalActivityLocked()
    {
        _externalAudioActive = true;
        _lastExternalActivityUtc = DateTime.UtcNow;
    }

    private void StopCore()
    {
        System.Threading.Timer? timer;
        WasapiLoopbackCapture? capture;
        MMDevice? device;
        MMDeviceEnumerator? enumerator;

        lock (_sync)
        {
            _stopping = true;
            timer = _sessionTimer;
            _sessionTimer = null;
            capture = _capture;
            _capture = null;
            device = _device;
            _device = null;
            enumerator = _enumerator;
            _enumerator = null;
            _ownPlaybackActive = false;
            _externalAudioActive = false;
            _lastExternalActivityUtc = DateTime.MinValue;
            _ownPlaybackEndedUtc = DateTime.MinValue;
        }

        DisposeResource(timer);
        CleanupCapture(capture);
        DisposeResource(device);
        DisposeResource(enumerator);
    }

    private void CleanupCapture(WasapiLoopbackCapture? capture)
    {
        if (capture == null)
        {
            return;
        }

        try
        {
            capture.DataAvailable -= OnDataAvailable;
            capture.RecordingStopped -= OnRecordingStopped;
            capture.StopRecording();
        }
        catch (Exception)
        {
        }

        DisposeResource(capture);
    }

    private static void DisposeResource(IDisposable? resource)
    {
        if (resource == null)
        {
            return;
        }

        try
        {
            resource.Dispose();
        }
        catch
        {
        }
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(AudioActivityMonitor));
        }
    }
}
