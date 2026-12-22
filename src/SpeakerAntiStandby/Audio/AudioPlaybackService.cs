using NAudio.CoreAudioApi;
using NAudio.Wave;
using SpeakerAntiStandby.Devices;

namespace SpeakerAntiStandby.Audio;

public sealed class AudioPlaybackService : IDisposable
{
    private readonly AudioDeviceProvider _deviceProvider = new();
    private readonly object _sync = new();
    private readonly object _operationSync = new();
    private PlaybackSession? _current;
    private bool _disposed;

    public event EventHandler<PlaybackCompletedEventArgs>? PlaybackCompleted;

    public bool IsPlaying
    {
        get
        {
            lock (_sync)
            {
                return _current?.Completed == false;
            }
        }
    }

    public Guid Play(string filePath, string? deviceId, float volume, Guid? playbackId = null)
    {
        lock (_operationSync)
        {
            lock (_sync)
            {
                ThrowIfDisposed();
            }

            StopCore();
            PlaybackSession? session = null;
            MMDeviceEnumerator? enumerator = null;
            MMDevice? device = null;
            WaveStream? reader = null;
            WasapiOut? output = null;

            try
            {
                device = _deviceProvider.OpenDevice(deviceId, out enumerator);
                reader = CreateReader(filePath);
                output = new WasapiOut(device, AudioClientShareMode.Shared, false, 100);
                output.Volume = Math.Clamp(volume, 0.0f, 1.0f);
                output.Init(reader);
                session = new PlaybackSession(playbackId ?? Guid.NewGuid(), enumerator, device, reader, output);
                EventHandler<StoppedEventArgs> handler = (_, args) => Complete(session, args.Exception);
                session.StoppedHandler = handler;
                output.PlaybackStopped += handler;

                lock (_sync)
                {
                    ThrowIfDisposed();
                    _current = session;
                }

                output.Play();
                return session.Id;
            }
            catch
            {
                lock (_sync)
                {
                    if (ReferenceEquals(_current, session))
                    {
                        _current = null;
                    }
                }

                if (session != null)
                {
                    session.NotificationSuppressed = true;
                    Interlocked.Exchange(ref session.CompletedFlag, 1);
                    session.Dispose();
                }
                else
                {
                    DisposeResource(output);
                    DisposeResource(reader);
                    DisposeResource(device);
                    DisposeResource(enumerator);
                }

                throw;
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

    private static WaveStream CreateReader(string filePath)
    {
        return Path.GetExtension(filePath).Equals(".mp3", StringComparison.OrdinalIgnoreCase)
            ? new MediaFoundationReader(filePath)
            : new AudioFileReader(filePath);
    }

    private void Complete(PlaybackSession session, Exception? exception)
    {
        if (Interlocked.Exchange(ref session.CompletedFlag, 1) == 1)
        {
            return;
        }

        bool notify;
        lock (_sync)
        {
            notify = ReferenceEquals(_current, session) && !session.NotificationSuppressed;
            if (ReferenceEquals(_current, session))
            {
                _current = null;
            }
        }

        session.Dispose();
        if (!notify)
        {
            return;
        }

        try
        {
            PlaybackCompleted?.Invoke(this, new PlaybackCompletedEventArgs(session.Id, exception));
        }
        catch
        {
        }
    }

    private void StopCore()
    {
        PlaybackSession? session;
        lock (_sync)
        {
            session = _current;
            _current = null;
            if (session != null)
            {
                session.NotificationSuppressed = true;
            }
        }

        if (session == null)
        {
            return;
        }

        var alreadyCompleted = Interlocked.Exchange(ref session.CompletedFlag, 1) == 1;
        if (!alreadyCompleted)
        {
            try
            {
                session.Output.Stop();
            }
            catch (Exception)
            {
            }
        }

        session.Dispose();
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(AudioPlaybackService));
        }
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

    private sealed class PlaybackSession : IDisposable
    {
        private int _disposeSignaled;

        public PlaybackSession(
            Guid id,
            MMDeviceEnumerator enumerator,
            MMDevice device,
            WaveStream reader,
            WasapiOut output)
        {
            Id = id;
            Enumerator = enumerator;
            Device = device;
            Reader = reader;
            Output = output;
        }

        public Guid Id { get; }

        public MMDeviceEnumerator Enumerator { get; }

        public MMDevice Device { get; }

        public WaveStream Reader { get; }

        public WasapiOut Output { get; }

        public EventHandler<StoppedEventArgs>? StoppedHandler { get; set; }

        public int CompletedFlag;

        public bool Completed => Volatile.Read(ref CompletedFlag) == 1;

        public volatile bool NotificationSuppressed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposeSignaled, 1) == 1)
            {
                return;
            }

            try
            {
                if (StoppedHandler != null)
                {
                    Output.PlaybackStopped -= StoppedHandler;
                }
            }
            catch
            {
            }

            DisposeResource(Output);
            DisposeResource(Reader);
            DisposeResource(Device);
            DisposeResource(Enumerator);
        }
    }
}
