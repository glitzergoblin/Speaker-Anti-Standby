using NAudio.CoreAudioApi;

namespace SpeakerAntiStandby.Devices;

public sealed class AudioDeviceProvider
{
    public IReadOnlyList<AudioDeviceInfo> GetRenderDevices()
    {
        using var enumerator = new MMDeviceEnumerator();
        var defaultId = GetDefaultDeviceId(enumerator);
        var devices = new List<AudioDeviceInfo>();
        var collection = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);

        foreach (var device in collection)
        {
            using (device)
            {
                devices.Add(new AudioDeviceInfo(device.ID, device.FriendlyName, device.ID == defaultId));
            }
        }

        return devices.OrderByDescending(device => device.IsDefault).ThenBy(device => device.Name).ToArray();
    }

    public string? GetDefaultDeviceId()
    {
        using var enumerator = new MMDeviceEnumerator();
        return GetDefaultDeviceId(enumerator);
    }

    public MMDevice OpenDevice(string? deviceId, out MMDeviceEnumerator enumerator)
    {
        enumerator = new MMDeviceEnumerator();
        try
        {
            return string.IsNullOrWhiteSpace(deviceId)
                ? enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console)
                : enumerator.GetDevice(deviceId);
        }
        catch
        {
            enumerator.Dispose();
            throw;
        }
    }

    private static string? GetDefaultDeviceId(MMDeviceEnumerator enumerator)
    {
        if (!enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Console))
        {
            return null;
        }

        using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console);
        return device.ID;
    }
}
