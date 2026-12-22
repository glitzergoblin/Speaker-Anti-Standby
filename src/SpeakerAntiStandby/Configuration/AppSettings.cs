namespace SpeakerAntiStandby.Configuration;

public sealed class AppSettings
{
    public string AudioFilePath { get; set; } = string.Empty;
    public int IntervalMinutes { get; set; } = 5;
    public string? DeviceId { get; set; }
    public float Volume { get; set; } = 1.0f;
    public bool AutoStart { get; set; }
    public bool StartMinimized { get; set; } = true;
    public float SilenceThreshold { get; set; } = 0.001f;
    public int ActivityHoldMilliseconds { get; set; } = 750;

    public AppSettings Clone()
    {
        return (AppSettings)MemberwiseClone();
    }
}
