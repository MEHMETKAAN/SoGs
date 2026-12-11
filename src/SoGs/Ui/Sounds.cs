using System.Media;

namespace SoGs.Ui;

public enum SoundCue
{
    Connected,
    Disconnected,
    LowBattery,
    FullCharge,
}

/// <summary>
/// Synthesizes warm, airy harmonic bell chimes (44.1 kHz PCM WAV) in memory
/// with soft attack, gentle overtone shimmer, and natural exponential decay — zero external files.
/// </summary>
public static class Sounds
{
    private readonly record struct ChimeNote(double FreqHz, int StartMs, int DurationMs, double Gain);

    public static void Play(SoundCue cue)
    {
        try
        {
            ChimeNote[] notes = cue switch
            {
                // Gentle rising airy two-tone bell with soft harmonic tail
                SoundCue.Connected => new[]
                {
                    new ChimeNote(587.33, 0,   210, 0.72), // D5
                    new ChimeNote(880.00, 85,  320, 0.88), // A5
                },
                // Soft descending warm two-note drop
                SoundCue.Disconnected => new[]
                {
                    new ChimeNote(659.25, 0,   180, 0.72), // E5
                    new ChimeNote(440.00, 90,  290, 0.65), // A4
                },
                // Clear yet warm two-pulse alert chime
                SoundCue.LowBattery => new[]
                {
                    new ChimeNote(523.25, 0,   190, 0.80), // C5
                    new ChimeNote(392.00, 140, 320, 0.78), // G4
                },
                // Uplifting warm major chord sparkle
                SoundCue.FullCharge => new[]
                {
                    new ChimeNote(523.25, 0,   240, 0.65), // C5
                    new ChimeNote(659.25, 75,  260, 0.72), // E5
                    new ChimeNote(783.99, 150, 340, 0.80), // G5
                },
                _ => new[] { new ChimeNote(659.25, 0, 220, 0.70) },
            };

            byte[] wav = BuildWarmChimeWav(notes, masterVolume: 0.17);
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

    private static byte[] BuildWarmChimeWav(ChimeNote[] notes, double masterVolume)
    {
        const int sampleRate = 44100;
        int totalMs = notes.Max(n => n.StartMs + n.DurationMs) + 30;
        int totalSamples = (int)(sampleRate * (totalMs / 1000.0));
        var mix = new double[totalSamples];

        foreach (var note in notes)
        {
            int startSample = (int)(sampleRate * (note.StartMs / 1000.0));
            int count = (int)(sampleRate * (note.DurationMs / 1000.0));
            double attackSec = 0.012;
            double durSec = note.DurationMs / 1000.0;

            for (int i = 0; i < count && (startSample + i) < totalSamples; i++)
            {
                double t = i / (double)sampleRate;
                double attack = Math.Min(1.0, t / attackSec);
                // Smooth exponential bell decay + gentle tail window to prevent end clicks.
                double decay = Math.Exp(-4.6 * (t / durSec));
                double tailFade = Math.Min(1.0, (count - i) / (sampleRate * 0.025));
                double env = attack * decay * tailFade;

                // Warm fundamental + subtle octave shimmer (2x) + tiny airy 3rd harmonic (decays faster).
                double h1 = Math.Sin(2.0 * Math.PI * note.FreqHz * t);
                double h2 = 0.24 * Math.Sin(2.0 * Math.PI * (note.FreqHz * 2.0) * t) * Math.Exp(-3.0 * t);
                double h3 = 0.06 * Math.Sin(2.0 * Math.PI * (note.FreqHz * 3.0) * t) * Math.Exp(-7.0 * t);

                mix[startSample + i] += (h1 + h2 + h3) * env * note.Gain;
            }
        }

        int dataBytes = totalSamples * 2;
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
        for (int i = 0; i < totalSamples; i++)
        {
            double s = Math.Tanh(mix[i] * masterVolume * 1.15);
            bw.Write((short)(Math.Clamp(s, -1.0, 1.0) * short.MaxValue));
        }
        return wavStream.ToArray();
    }
}
