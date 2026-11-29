using System;
using System.IO;
using System.Text;

namespace Aphelion.Audio;

/// <summary>Decoded PCM audio: interleaved float samples in [-1, 1].</summary>
public sealed class AudioClip
{
    public string Name { get; set; }
    public int SampleRate { get; }
    public int Channels { get; }
    public float[] Samples { get; }
    public int FrameCount => Samples.Length / Channels;
    public float Duration => (float)FrameCount / SampleRate;
    public Guid Id { get; } = Guid.NewGuid();

    public AudioClip(float[] samples, int sampleRate, int channels = 1, string name = "clip")
    {
        if (channels < 1 || channels > 2) throw new ArgumentOutOfRangeException(nameof(channels), "Only mono and stereo are supported.");
        Samples = samples; SampleRate = sampleRate; Channels = channels; Name = name;
    }

    public static AudioClip Load(string path) => FromWav(Assets.ReadBytes(path), Path.GetFileName(path));

    /// <summary>Reads RIFF/WAVE: PCM 8/16/24/32-bit and 32-bit float, mono or stereo.</summary>
    public static AudioClip FromWav(byte[] d, string name = "wav")
    {
        if (d.Length < 44 || Encoding.ASCII.GetString(d, 0, 4) != "RIFF" || Encoding.ASCII.GetString(d, 8, 4) != "WAVE")
            throw new InvalidDataException("Not a WAV file.");
        int pos = 12, format = 1, channels = 1, rate = 44100, bits = 16, dataStart = -1, dataLen = 0;
        while (pos + 8 <= d.Length)
        {
            string id = Encoding.ASCII.GetString(d, pos, 4);
            int size = BitConverter.ToInt32(d, pos + 4), body = pos + 8;
            if (id == "fmt ")
            {
                format = BitConverter.ToUInt16(d, body);
                channels = BitConverter.ToUInt16(d, body + 2);
                rate = BitConverter.ToInt32(d, body + 4);
                bits = BitConverter.ToUInt16(d, body + 14);
                if (format == 0xFFFE && size >= 26) format = BitConverter.ToUInt16(d, body + 24); // WAVE_FORMAT_EXTENSIBLE
            }
            else if (id == "data") { dataStart = body; dataLen = Math.Min(size < 0 ? int.MaxValue : size, d.Length - body); break; }
            pos = body + size + (size & 1);
        }
        if (dataStart < 0) throw new InvalidDataException("WAV has no data chunk.");
        if (channels < 1 || channels > 2) throw new NotSupportedException("Only mono/stereo WAV is supported.");

        int bytes = bits / 8, count = dataLen / Math.Max(1, bytes);
        var s = new float[count];
        for (int i = 0; i < count; i++)
        {
            int o = dataStart + i * bytes;
            s[i] = (format, bits) switch
            {
                (1, 8) => (d[o] - 128) / 128f,
                (1, 16) => BitConverter.ToInt16(d, o) / 32768f,
                (1, 24) => ((d[o] | (d[o + 1] << 8) | ((sbyte)d[o + 2] << 16))) / 8388608f,
                (1, 32) => BitConverter.ToInt32(d, o) / 2147483648f,
                (3, 32) => BitConverter.ToSingle(d, o),
                _ => throw new NotSupportedException($"WAV format {format}/{bits}-bit is not supported.")
            };
        }
        return new AudioClip(s, rate, channels, name);
    }

    /// <summary>Writes 16-bit PCM WAV.</summary>
    public byte[] ToWav()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        int dataBytes = Samples.Length * 2;
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + dataBytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
        w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)Channels);
        w.Write(SampleRate); w.Write(SampleRate * Channels * 2); w.Write((short)(Channels * 2)); w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(dataBytes);
        foreach (var f in Samples) w.Write((short)Math.Clamp((int)MathF.Round(f * 32767f), -32768, 32767));
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>16-bit little-endian PCM for GPU/driver upload.</summary>
    public byte[] ToPcm16()
    {
        var b = new byte[Samples.Length * 2];
        for (int i = 0; i < Samples.Length; i++)
        {
            short v = (short)Math.Clamp((int)MathF.Round(Samples[i] * 32767f), -32768, 32767);
            b[i * 2] = (byte)(v & 0xFF); b[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
        }
        return b;
    }
}

public enum Wave { Sine, Square, Saw, Triangle, Noise }

/// <summary>Procedural sound effects so prototypes have audio with zero asset files (sfxr-style).</summary>
public static class Sfx
{
    public const int Rate = 22050;

    public static AudioClip Tone(float frequency, float duration, Wave wave = Wave.Sine, float volume = 0.4f, float slideTo = -1f, string name = "tone")
    {
        int n = Math.Max(1, (int)(duration * Rate));
        var s = new float[n];
        double phase = 0; uint rng = 12345;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / n;
            float f = slideTo > 0 ? frequency + (slideTo - frequency) * t : frequency;
            phase += f / Rate; phase -= Math.Floor(phase);
            float v = wave switch
            {
                Wave.Sine => MathF.Sin((float)(phase * 2 * Math.PI)),
                Wave.Square => phase < 0.5 ? 1f : -1f,
                Wave.Saw => (float)(phase * 2 - 1),
                Wave.Triangle => (float)(MathF.Abs((float)(phase * 4 - 2)) - 1),
                _ => NextNoise(ref rng)
            };
            float attack = MathF.Min(1f, i / (0.004f * Rate));
            float decay = (1f - t) * (1f - t);
            s[i] = v * volume * attack * decay;
        }
        return new AudioClip(s, Rate, 1, name);
    }

    static float NextNoise(ref uint state) { state = state * 1664525u + 1013904223u; return ((state >> 8) & 0xFFFF) / 32768f - 1f; }

    public static AudioClip Concat(string name, params AudioClip[] clips)
    {
        int total = 0; foreach (var c in clips) total += c.Samples.Length;
        var s = new float[total]; int o = 0;
        foreach (var c in clips) { Array.Copy(c.Samples, 0, s, o, c.Samples.Length); o += c.Samples.Length; }
        return new AudioClip(s, Rate, 1, name);
    }

    public static AudioClip Coin() => Concat("coin", Tone(988, 0.07f, Wave.Square, 0.25f), Tone(1319, 0.22f, Wave.Square, 0.25f));
    public static AudioClip Jump() => Tone(280, 0.2f, Wave.Square, 0.25f, 720, "jump");
    public static AudioClip Hit() => Tone(180, 0.18f, Wave.Noise, 0.4f, 60, "hit");
    public static AudioClip Click() => Tone(900, 0.05f, Wave.Sine, 0.3f, 600, "click");
    public static AudioClip Explosion() => Tone(120, 0.7f, Wave.Noise, 0.5f, 30, "explosion");
    public static AudioClip PowerUp() => Concat("powerup", Tone(523, 0.08f, Wave.Triangle, 0.3f), Tone(659, 0.08f, Wave.Triangle, 0.3f), Tone(784, 0.08f, Wave.Triangle, 0.3f), Tone(1047, 0.2f, Wave.Triangle, 0.3f));
}
