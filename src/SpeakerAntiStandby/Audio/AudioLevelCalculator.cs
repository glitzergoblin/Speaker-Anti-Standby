using NAudio.Wave;

namespace SpeakerAntiStandby.Audio;

public static class AudioLevelCalculator
{
    public static float ComputePeak(byte[] buffer, int bytesRecorded, WaveFormat? format)
    {
        if (format == null || bytesRecorded <= 0)
        {
            return 0.0f;
        }

        if (format is WaveFormatExtensible extensible)
        {
            format = extensible.ToStandardWaveFormat();
        }

        var isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat;
        if ((!isFloat && format.Encoding != WaveFormatEncoding.Pcm) || (isFloat && format.BitsPerSample != 32))
        {
            return 0.0f;
        }

        var bytesPerSample = format.BitsPerSample / 8;
        if (bytesPerSample <= 0)
        {
            return 0.0f;
        }

        var peak = 0.0f;
        var length = Math.Min(bytesRecorded, buffer.Length);
        for (var offset = 0; offset + bytesPerSample <= length; offset += bytesPerSample)
        {
            float sample;
            if (isFloat)
            {
                sample = BitConverter.ToSingle(buffer, offset);
                if (!float.IsFinite(sample))
                {
                    continue;
                }

                sample = Math.Abs(sample);
            }
            else if (format.BitsPerSample == 16)
            {
                sample = Math.Abs(BitConverter.ToInt16(buffer, offset) / 32768.0f);
            }
            else if (format.BitsPerSample == 24)
            {
                var value = buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16);
                if ((value & 0x800000) != 0)
                {
                    value |= unchecked((int)0xff000000);
                }

                sample = Math.Abs(value / 8388608.0f);
            }
            else if (format.BitsPerSample == 32)
            {
                sample = (float)Math.Abs(BitConverter.ToInt32(buffer, offset) / 2147483648.0);
            }
            else
            {
                continue;
            }

            peak = Math.Max(peak, sample);
        }

        return peak;
    }
}
