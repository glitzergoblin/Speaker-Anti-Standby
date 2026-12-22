namespace SpeakerAntiStandby.Audio;

public sealed class PlaybackCompletedEventArgs : EventArgs
{
    public PlaybackCompletedEventArgs(Guid playbackId, Exception? exception)
    {
        PlaybackId = playbackId;
        Exception = exception;
    }

    public Guid PlaybackId { get; }

    public Exception? Exception { get; }
}
