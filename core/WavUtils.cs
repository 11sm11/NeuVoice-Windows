using System.Text;

namespace NeuVoice.Core;

public static class WavUtils
{
    public sealed record WavData(float[] Samples, int SampleRate);

    /// <summary>
    /// Reads a PCM (16/24/32-bit) or IEEE float (32-bit) WAV file and mixes down to mono float32 [-1, 1].
    /// </summary>
    public static WavData ReadMonoFloat(string path)
    {
        using var fs = File.OpenRead(path);
        return ReadMonoFloat(fs);
    }

    public static WavData ReadMonoFloat(Stream stream)
    {
        using var br = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        var riff = new string(br.ReadChars(4));
        if (riff != "RIFF") throw new InvalidDataException("Not a RIFF WAV file.");
        br.ReadInt32(); // file size
        var wave = new string(br.ReadChars(4));
        if (wave != "WAVE") throw new InvalidDataException("Not a WAVE file.");

        ushort audioFormat = 0;
        ushort channels = 0;
        int sampleRate = 0;
        ushort bitsPerSample = 0;
        byte[]? dataBytes = null;

        while (stream.Position + 8 <= stream.Length)
        {
            var chunkId = new string(br.ReadChars(4));
            int chunkSize = br.ReadInt32();
            if (chunkSize < 0 || stream.Position + chunkSize > stream.Length)
                throw new InvalidDataException($"Invalid chunk size for {chunkId}.");

            if (chunkId == "fmt ")
            {
                long start = stream.Position;
                audioFormat = br.ReadUInt16();
                channels = br.ReadUInt16();
                sampleRate = br.ReadInt32();
                br.ReadInt32(); // byteRate
                br.ReadUInt16(); // blockAlign
                bitsPerSample = br.ReadUInt16();
                if (audioFormat == 0xFFFE && chunkSize >= 40) // WAVE_FORMAT_EXTENSIBLE
                {
                    br.ReadUInt16(); // cbSize
                    br.ReadUInt16(); // validBits
                    br.ReadUInt32(); // channelMask
                    audioFormat = br.ReadUInt16(); // SubFormat first 2 bytes (1=PCM, 3=IEEE float)
                }
                stream.Position = start + chunkSize;
            }
            else if (chunkId == "data")
            {
                dataBytes = br.ReadBytes(chunkSize);
            }
            else
            {
                stream.Position += chunkSize;
            }

            if ((chunkSize & 1) == 1 && stream.Position < stream.Length)
                stream.Position += 1;
        }

        if (channels == 0 || sampleRate <= 0 || dataBytes == null)
            throw new InvalidDataException("Missing fmt or data chunk in WAV file.");

        int bytesPerSample = bitsPerSample / 8;
        if (bytesPerSample <= 0) throw new InvalidDataException("Unsupported WAV bit depth.");
        int frameBytes = bytesPerSample * channels;
        int numFrames = dataBytes.Length / frameBytes;
        var mono = new float[numFrames];

        for (int f = 0; f < numFrames; f++)
        {
            float sum = 0f;
            int frameOffset = f * frameBytes;
            for (int ch = 0; ch < channels; ch++)
            {
                int off = frameOffset + ch * bytesPerSample;
                float sample;
                if (audioFormat == 3 && bitsPerSample == 32)
                {
                    sample = BitConverter.ToSingle(dataBytes, off);
                }
                else if (audioFormat == 1 && bitsPerSample == 16)
                {
                    sample = BitConverter.ToInt16(dataBytes, off) / 32768f;
                }
                else if (audioFormat == 1 && bitsPerSample == 24)
                {
                    int val = dataBytes[off] | (dataBytes[off + 1] << 8) | (dataBytes[off + 2] << 16);
                    if ((val & 0x800000) != 0) val |= unchecked((int)0xFF000000);
                    sample = val / 8388608f;
                }
                else if (audioFormat == 1 && bitsPerSample == 32)
                {
                    sample = BitConverter.ToInt32(dataBytes, off) / 2147483648f;
                }
                else
                {
                    throw new NotSupportedException($"Unsupported WAV format={audioFormat}, bits={bitsPerSample}.");
                }
                sum += Math.Clamp(sample, -1f, 1f);
            }
            mono[f] = sum / channels;
        }

        return new WavData(mono, sampleRate);
    }

    public static void WritePcm16Mono(string path, ReadOnlySpan<float> samples, int sampleRate = 24000)
    {
        using var fs = File.Create(path);
        WritePcm16Mono(fs, samples, sampleRate);
    }

    public static void WritePcm16Mono(Stream stream, ReadOnlySpan<float> samples, int sampleRate = 24000)
    {
        using var bw = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        int dataBytes = samples.Length * 2;
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((ushort)1); // PCM
        bw.Write((ushort)1); // mono
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((ushort)2);
        bw.Write((ushort)16);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);
        for (int i = 0; i < samples.Length; i++)
        {
            float s = Math.Clamp(samples[i], -1f, 1f);
            short v = (short)Math.Clamp((int)MathF.Round(s * 32767f), -32768, 32767);
            bw.Write(v);
        }
    }
}
