using NAudio.Wave;
using SpeakerAntiStandby.Audio;
using SpeakerAntiStandby.Configuration;

namespace SpeakerAntiStandby.CoreTests;

internal static class Program
{
    private static int Main()
    {
        var tests = new (string Name, Action Body)[]
        {
            ("16-bit silence", Test16BitSilence),
            ("16-bit full scale", Test16BitFullScale),
            ("32-bit float and non-finite samples", TestFloatSamples),
            ("24-bit full scale", Test24BitFullScale),
            ("valid settings", TestValidSettings),
            ("invalid settings", TestInvalidSettings),
            ("settings clone", TestSettingsClone)
        };
        var failures = 0;

        foreach (var test in tests)
        {
            try
            {
                test.Body();
                Console.WriteLine($"PASS {test.Name}");
            }
            catch (Exception exception)
            {
                failures++;
                Console.WriteLine($"FAIL {test.Name}: {exception.Message}");
            }
        }

        Console.WriteLine($"{tests.Length - failures}/{tests.Length} Tests bestanden.");
        return failures == 0 ? 0 : 1;
    }

    private static void Test16BitSilence()
    {
        var buffer = new byte[8];
        var peak = AudioLevelCalculator.ComputePeak(buffer, buffer.Length, new WaveFormat(48000, 16, 2));
        AssertEqual(0.0f, peak);
    }

    private static void Test16BitFullScale()
    {
        var buffer = BitConverter.GetBytes(short.MinValue);
        var peak = AudioLevelCalculator.ComputePeak(buffer, buffer.Length, new WaveFormat(48000, 16, 1));
        AssertEqual(1.0f, peak);
    }

    private static void TestFloatSamples()
    {
        var buffer = new byte[8];
        BitConverter.GetBytes(float.NaN).CopyTo(buffer, 0);
        BitConverter.GetBytes(0.5f).CopyTo(buffer, 4);
        var format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 1);
        var peak = AudioLevelCalculator.ComputePeak(buffer, buffer.Length, format);
        AssertEqual(0.5f, peak);
    }

    private static void Test24BitFullScale()
    {
        var buffer = new byte[] { 0x00, 0x00, 0x80 };
        var peak = AudioLevelCalculator.ComputePeak(buffer, buffer.Length, new WaveFormat(48000, 24, 1));
        AssertEqual(1.0f, peak);
    }

    private static void TestValidSettings()
    {
        var filePath = CreateTemporaryFile(".mp3");
        try
        {
            var settings = ValidSettings(filePath);
            SettingsValidator.Validate(settings);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    private static void TestInvalidSettings()
    {
        var filePath = CreateTemporaryFile(".mp3");
        try
        {
            var missingPath = Path.Combine(Path.GetTempPath(), $"missing-speaker-anti-standby-{Guid.NewGuid():N}.mp3");
            ExpectInvalid(ValidSettings(missingPath));
            ExpectInvalid(ValidSettings(filePath, intervalMinutes: 0));
            ExpectInvalid(ValidSettings(filePath, volume: float.NaN));
            ExpectInvalid(ValidSettings(filePath, silenceThreshold: 0.0f));
            ExpectInvalid(ValidSettings(filePath, activityHoldMilliseconds: 99));
            var unsupportedPath = CreateTemporaryFile(".txt");
            try
            {
                ExpectInvalid(ValidSettings(unsupportedPath));
            }
            finally
            {
                File.Delete(unsupportedPath);
            }
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    private static void TestSettingsClone()
    {
        var original = ValidSettings("test.mp3");
        var clone = original.Clone();
        clone.IntervalMinutes = 99;
        AssertEqual(5, original.IntervalMinutes);
        AssertEqual(99, clone.IntervalMinutes);
    }

    private static AppSettings ValidSettings(
        string filePath,
        int intervalMinutes = 5,
        float volume = 1.0f,
        float silenceThreshold = 0.001f,
        int activityHoldMilliseconds = 750)
    {
        return new AppSettings
        {
            AudioFilePath = filePath,
            IntervalMinutes = intervalMinutes,
            Volume = volume,
            SilenceThreshold = silenceThreshold,
            ActivityHoldMilliseconds = activityHoldMilliseconds
        };
    }

    private static string CreateTemporaryFile(string extension)
    {
        var path = Path.Combine(Path.GetTempPath(), $"speaker-anti-standby-{Guid.NewGuid():N}{extension}");
        File.WriteAllBytes(path, new byte[] { 1 });
        return path;
    }

    private static void ExpectInvalid(AppSettings settings)
    {
        try
        {
            SettingsValidator.Validate(settings);
        }
        catch (InvalidOperationException)
        {
            return;
        }

        throw new InvalidOperationException("Ungültige Einstellungen wurden akzeptiert.");
    }

    private static void AssertEqual(float expected, float actual)
    {
        if (Math.Abs(expected - actual) > 0.0001f)
        {
            throw new InvalidOperationException($"Erwartet {expected}, erhalten {actual}.");
        }
    }

    private static void AssertEqual(int expected, int actual)
    {
        if (expected != actual)
        {
            throw new InvalidOperationException($"Erwartet {expected}, erhalten {actual}.");
        }
    }
}
