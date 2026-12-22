namespace SpeakerAntiStandby.Devices;

public sealed record AudioDeviceInfo(string Id, string Name, bool IsDefault)
{
    public string DisplayName => IsDefault ? $"{Name} (Standard)" : Name;

    public override string ToString()
    {
        return DisplayName;
    }
}
