using System.Media;

namespace SoGs.Ui;

public enum SoundCue
{
    Connected,
    LowBattery,
    FullCharge,
}

/// <summary>
/// Synthesizes gentle sine-chime PCM WAV cues in memory with zero external files or packages.
/// </summary>
public static class Sounds
{
    public static void Play(SoundCue cue)
    {
        try
        {
            var notes = cue switch
            {
                SoundCue.LowBattery => new[] { (587.3, 120), (440.0, 180) },
                SoundCue.FullCharge => new[] { (523.3, 95), (659.3, 95), (784.0, 170) },
                _ => new[] { (523.3, 85), (659.3, 130) },
            };

            byte[] wav = BuildWav(notes, volume: 0.16);
            Task.Run(() =>
            {
                try
                {
                    using var ms = new MemoryStream(wav);
                    using var player = new SoundPlayer(ms);
                    player.PlaySync();
                }
                catch { }
            });
        }
        catch { }
    }

    private static byte[] BuildWav((double Freq, int Ms)[] notes, double volume)
    {
        const int sampleRate = 22050;
        int totalSamples = notes.Sum(n => (int)(sampleRate * (n.Ms / 1000.0)));
        var pcm = new short[totalSamples];

        int pos = 0;
        foreach (var (freq, ms) in notes)
        {
            int count = (int)(sampleRate * (ms / 1000.0));
            for (int i = 0; i < count && pos < totalSamples; i++, pos++)
            {
                double t = i / (double)sampleRate;
                double env = Math.Min(1.0, i / (sampleRate * 0.012)) * Math.Min(1.0, (count - i) / (sampleRate * 0.035));
                double sample = Math.Sin(2.0 * Math.PI * freq * t) * env * volume;
                pcm[pos] = (short)(Math.Clamp(sample, -1.0, 1.0) * short.MaxValue);
            }
        }

        int dataBytes = pcm.Length * 2;
        using var wavStream = new MemoryStream(44 + dataBytes);
        using var bw = new BinaryWriter(wavStream);
        bw.Write("RIFF"u8);
        bw.Write(36 + dataBytes);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataBytes);
        foreach (short s in pcm) bw.Write(s);
        return wavStream.ToArray();
    }
}
