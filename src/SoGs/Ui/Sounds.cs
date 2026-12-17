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
/// Synthesizes cached in-memory 44.1 kHz PCM WAV notification chimes (zero external audio files).
/// LowBattery uses an unmistakable double-pulse descending triangle-harmonic motif that cuts cleanly
/// through game or media audio without harsh square-wave beeping.
/// </summary>
public static class Sounds
{
    private readonly record struct ChimeNote(double FreqHz, int StartMs, int DurationMs, double Gain, bool UseTriangle = false);

    private static readonly object CacheLock = new();
    private static readonly Dictionary<SoundCue, SoundPlayer> Players = new();
    private static int _volumePercent = 70;

    public static int VolumePercent
    {
        get { lock (CacheLock) return _volumePercent; }
        set
        {
            int clamped = Math.Clamp(value, 10, 100);
            lock (CacheLock)
            {
                if (_volumePercent == clamped) return;
                _volumePercent = clamped;
                foreach (var p in Players.Values)
                {
                    try { p.Dispose(); } catch { }
                }
                Players.Clear();
            }
        }
    }

    public static void Play(SoundCue cue)
    {
        // Offload winmm PlaySoundW to a ThreadPool worker so broken/switching audio drivers
        // (common right when a Bluetooth/USB headset connects or disconnects) can NEVER freeze the WPF UI thread.
        _ = Task.Run(() =>
        {
            try
            {
                lock (CacheLock)
                {
                    if (!Players.TryGetValue(cue, out var player))
                    {
                        byte[] wav = BuildCueWav(cue, _volumePercent);
                        var ms = new MemoryStream(wav, writable: false);
                        player = new SoundPlayer(ms);
                        player.Load();
                        Players[cue] = player;
                    }
                    player.Play();
                }
            }
            catch { }
        });
    }

    internal static byte[] BuildCueWav(SoundCue cue, int volumePercent = 70)
    {
        // Perceptual logarithmic power curve (matches real Windows/audio mixers: 10% is whisper-quiet, 100% is bold).
        double vol01 = Math.Clamp(volumePercent, 10, 100) / 100.0;
        double perceptualGain = Math.Pow(vol01, 2.2);

        (ChimeNote[] notes, double maxGain) = cue switch
        {
            // Gentle rising airy two-tone bell with soft harmonic tail
            SoundCue.Connected => (new[]
            {
                new ChimeNote(587.33, 0,  210, 0.72), // D5
                new ChimeNote(880.00, 85, 320, 0.88), // A5
            }, 0.52),

            // Soft descending warm two-note drop
            SoundCue.Disconnected => (new[]
            {
                new ChimeNote(659.25, 0,  180, 0.72), // E5
                new ChimeNote(440.00, 90, 290, 0.65), // A4
            }, 0.52),

            // Unmistakable double-pulse descending minor-third triangle chime (G5 -> D#5, pause, G5 -> D#5)
            SoundCue.LowBattery => (new[]
            {
                new ChimeNote(783.99, 0,   145, 0.92, UseTriangle: true), // G5
                new ChimeNote(622.25, 118, 175, 0.86, UseTriangle: true), // D#5
                new ChimeNote(783.99, 340, 145, 0.92, UseTriangle: true), // G5
                new ChimeNote(622.25, 458, 220, 0.86, UseTriangle: true), // D#5
            }, 0.66),

            // Uplifting warm major chord sparkle
            SoundCue.FullCharge => (new[]
            {
                new ChimeNote(523.25, 0,   240, 0.65), // C5
                new ChimeNote(659.25, 75,  260, 0.72), // E5
                new ChimeNote(783.99, 150, 340, 0.80), // G5
            }, 0.52),

            _ => (new[] { new ChimeNote(659.25, 0, 220, 0.70) }, 0.52),
        };

        return BuildWarmChimeWav(notes, maxGain * perceptualGain);
    }

    private static byte[] BuildWarmChimeWav(ChimeNote[] notes, double masterVolume)
    {
        const int sampleRate = 44100;
        int totalMs = notes.Max(n => n.StartMs + n.DurationMs) + 35;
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
                double decay = Math.Exp((note.UseTriangle ? -4.2 : -4.6) * (t / durSec));
                double tailFade = Math.Min(1.0, (count - i) / (sampleRate * 0.024));
                double env = attack * decay * tailFade;

                double wave;
                if (note.UseTriangle)
                {
                    double phase = 2.0 * Math.PI * note.FreqHz * t;
                    double tri = (2.0 / Math.PI) * Math.Asin(Math.Sin(phase));
                    double sine = Math.Sin(phase);
                    wave = 0.78 * tri + 0.22 * sine;
                }
                else
                {
                    double h1 = Math.Sin(2.0 * Math.PI * note.FreqHz * t);
                    double h2 = 0.24 * Math.Sin(2.0 * Math.PI * (note.FreqHz * 2.0) * t) * Math.Exp(-3.0 * t);
                    double h3 = 0.06 * Math.Sin(2.0 * Math.PI * (note.FreqHz * 3.0) * t) * Math.Exp(-7.0 * t);
                    wave = h1 + h2 + h3;
                }

                mix[startSample + i] += wave * env * note.Gain;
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
            // Shape warmth before applying perceptual output gain so the volume slider scales cleanly across 10..100%.
            double s = Math.Tanh(mix[i] * 0.78) * masterVolume;
            bw.Write((short)(Math.Clamp(s, -1.0, 1.0) * short.MaxValue));
        }
        return wavStream.ToArray();
    }
}
