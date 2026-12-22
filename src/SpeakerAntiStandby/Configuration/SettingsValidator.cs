namespace SpeakerAntiStandby.Configuration;

public static class SettingsValidator
{
    public static void Validate(AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.AudioFilePath))
        {
            throw new InvalidOperationException("Bitte wählen Sie eine MP3- oder WAV-Datei aus.");
        }

        if (!File.Exists(settings.AudioFilePath))
        {
            throw new InvalidOperationException("Die ausgewählte Audio-Datei wurde nicht gefunden.");
        }

        var extension = Path.GetExtension(settings.AudioFilePath);
        if (!extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".wav", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Unterstützt werden MP3- und WAV-Dateien.");
        }

        if (settings.IntervalMinutes < 1 || settings.IntervalMinutes > 1440)
        {
            throw new InvalidOperationException("Das Intervall muss zwischen 1 und 1440 Minuten liegen.");
        }

        if (!float.IsFinite(settings.Volume) || settings.Volume is < 0.0f or > 1.0f)
        {
            throw new InvalidOperationException("Die Lautstärke muss zwischen 0 und 100 Prozent liegen.");
        }

        if (!float.IsFinite(settings.SilenceThreshold) || settings.SilenceThreshold <= 0.0f || settings.SilenceThreshold > 0.25f)
        {
            throw new InvalidOperationException("Der Stille-Schwellenwert ist ungültig.");
        }

        if (settings.ActivityHoldMilliseconds < 100)
        {
            throw new InvalidOperationException("Die Aktivitäts-Haltezeit muss mindestens 100 Millisekunden betragen.");
        }
    }
}
