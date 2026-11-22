using Godot;

namespace CrashCade.Game;

/// <summary>
/// Every sound in the game is synthesised here at startup: no audio files, nothing to license.
/// Samples are mono floats in -1..1 at <see cref="Rate"/>, turned into Godot WAV streams.
/// </summary>
public static class Synth
{
    public const int Rate = 44100;

    public static AudioStreamWav ToWav(float[] samples, bool loop = false)
    {
        var data = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            short v = (short)Math.Clamp(samples[i] * 32767f, -32768f, 32767f);
            data[2 * i] = (byte)v;
            data[2 * i + 1] = (byte)(v >> 8);
        }

        var wav = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = Rate,
            Stereo = false,
            Data = data,
        };

        if (loop)
        {
            wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            wav.LoopBegin = 0;
            wav.LoopEnd = samples.Length;
        }

        return wav;
    }

    // ---------- Sound effects ----------

    public static float[] Beep(float frequency, float duration) => Render(duration, t =>
        Square(frequency * t) * 0.35f * Envelope(t, 0.005f, duration - 0.005f, duration));

    /// <summary>"GO!": a bright rising two-note chord.</summary>
    public static float[] Go() => Render(0.7f, t =>
    {
        float f = t < 0.12f ? 784f : 1175f;
        return (Square(f * t) * 0.25f + Square(f * 1.5f * t) * 0.12f) * Envelope(t, 0.005f, 0.5f, 0.7f);
    });

    /// <summary>A cartoon "bonk": a quick pitch drop with a click.</summary>
    public static float[] Bonk()
    {
        var rng = new Random(1);
        float phase = 0f;
        return Render(0.25f, t =>
        {
            float f = 260f * MathF.Exp(-t * 9f) + 60f;
            phase += f / Rate;
            float click = t < 0.012f ? (rng.NextSingle() * 2f - 1f) * (1f - t / 0.012f) : 0f;
            return (Sine(phase) * 0.6f + click * 0.3f) * Envelope(t, 0.002f, 0.05f, 0.25f);
        });
    }

    /// <summary>A springy "boing" for car-on-car bumps.</summary>
    public static float[] Boing()
    {
        float phase = 0f;
        return Render(0.5f, t =>
        {
            float f = 260f + 160f * MathF.Sin(t * 45f) * MathF.Exp(-t * 6f) + 120f * t;
            phase += f / Rate;
            return Sine(phase) * 0.55f * Envelope(t, 0.005f, 0.1f, 0.5f);
        });
    }

    /// <summary>A crunchy crash: filtered noise burst over a low thump.</summary>
    public static float[] Crash()
    {
        var rng = new Random(2);
        float low = 0f;
        float phase = 0f;
        return Render(0.45f, t =>
        {
            float noise = rng.NextSingle() * 2f - 1f;
            low += (noise - low) * 0.25f;
            float f = 90f * MathF.Exp(-t * 6f) + 40f;
            phase += f / Rate;
            return (low * 0.6f + Sine(phase) * 0.4f) * Envelope(t, 0.002f, 0.08f, 0.45f);
        });
    }

    /// <summary>Boost whoosh: noise swept upwards.</summary>
    public static float[] Whoosh()
    {
        var rng = new Random(3);
        float lp = 0f, lp2 = 0f;
        return Render(0.75f, t =>
        {
            float noise = rng.NextSingle() * 2f - 1f;
            float cutoff = 0.03f + 0.25f * (t / 0.75f);
            lp += (noise - lp) * cutoff;
            lp2 += (lp - lp2) * cutoff;
            return (lp - lp2) * 2.2f * Envelope(t, 0.15f, 0.2f, 0.75f);
        });
    }

    /// <summary>Tyre squeal, made to loop seamlessly.</summary>
    public static float[] SkidLoop()
    {
        var rng = new Random(4);
        float lp = 0f, lp2 = 0f, phase = 0f;
        float[] samples = Render(1f, t =>
        {
            float noise = rng.NextSingle() * 2f - 1f;
            lp += (noise - lp) * 0.35f;
            lp2 += (lp - lp2) * 0.12f;
            phase += (1400f + 60f * MathF.Sin(t * Mathf.Tau * 7f)) / Rate;
            return ((lp - lp2) * 0.6f + Sine(phase) * 0.12f) * (0.8f + 0.2f * MathF.Sin(t * Mathf.Tau * 18f));
        });
        return Crossfade(samples, Rate / 20);
    }

    public static float[] Click() => Render(0.04f, t => Square(1800f * t) * 0.25f * (1f - t / 0.04f));

    /// <summary>One strike of a level-crossing bell.</summary>
    public static float[] Bell() => Render(0.35f, t =>
        (Sine(1046.5f * t) * 0.4f + Sine(2349f * t) * 0.18f + Sine(3520f * t) * 0.08f) * MathF.Exp(-t * 11f));

    /// <summary>A toy train's two-tone toot.</summary>
    public static float[] Horn() => Render(0.9f, t =>
    {
        float env = Envelope(t, 0.03f, 0.75f, 0.9f);
        float chord = Square(392f * t) * 0.18f + Square(494f * t) * 0.14f + Saw(196f * t) * 0.12f;
        return chord * env * (1f + 0.08f * MathF.Sin(t * 30f));
    });

    /// <summary>How many car horns there are (<see cref="CarHorn"/>).</summary>
    public const int CarHornCount = 9;

    /// <summary>
    /// A toy car's horn. Each hat has its own: 0 beep-beep, 1 clown honk, 2 low truck horn, 3 cowboy jingle,
    /// 4 bicycle bell, 5 duck quack, 6 royal fanfare, 7 viking lur, 8 party blower.
    /// </summary>
    public static float[] CarHorn(int variant)
    {
        switch (variant)
        {
            case 1:
            {
                // A squeezed rubber bulb: a nasal note that bends up and back down.
                float phase = 0f;
                return Render(0.42f, t =>
                {
                    float f = 330f + 140f * MathF.Sin(MathF.Min(t / 0.42f, 1f) * MathF.PI);
                    phase += f / Rate;
                    float nasal = Saw(phase) * 0.5f + Square(phase * 2f) * 0.18f;
                    return nasal * 0.42f * Envelope(t, 0.02f, 0.3f, 0.42f);
                });
            }
            case 2:
                return Render(0.75f, t =>
                    (Saw(110f * t) * 0.3f + Saw(138.6f * t) * 0.25f + Square(55f * t) * 0.12f) * Envelope(t, 0.04f, 0.6f, 0.75f));
            case 3:
                return Render(0.6f, t =>
                {
                    float[] notes = [523.25f, 659.25f, 784f];
                    int i = Math.Min((int)(t / 0.2f), 2);
                    float local = t - i * 0.2f;
                    return (Square(notes[i] * t) * 0.18f + Sine(notes[i] * 2f * t) * 0.1f) * Envelope(local, 0.005f, 0.13f, 0.19f);
                });
            case 4:
                return Render(0.7f, t =>
                {
                    float local = t < 0.22f ? t : t - 0.22f;
                    return (Sine(2093f * t) * 0.3f + Sine(4186f * t) * 0.12f + Sine(3136f * t) * 0.1f) * MathF.Exp(-local * 9f);
                });
            case 5:
            {
                // "Kvakk!": a falling buzzy note with a nasal filter.
                float phase = 0f, low = 0f;
                return Render(0.3f, t =>
                {
                    float f = 620f - 900f * t;
                    phase += f / Rate;
                    low += (Saw(phase) - low) * 0.3f;
                    return (low * 0.7f + Square(phase) * 0.12f) * 0.55f * Envelope(t, 0.01f, 0.18f, 0.3f);
                });
            }
            case 6:
                return Render(0.75f, t =>
                {
                    float f = t < 0.12f ? 523.25f : t < 0.24f ? 659.25f : 784f;
                    float local = t < 0.12f ? t : t < 0.24f ? t - 0.12f : t - 0.24f;
                    float brass = Saw(f * t) * 0.22f + Square(f * 0.5f * t) * 0.1f;
                    return brass * Envelope(local, 0.01f, t < 0.24f ? 0.09f : 0.4f, t < 0.24f ? 0.12f : 0.51f);
                });
            case 7:
                return Render(1.0f, t =>
                {
                    float f = 98f + 6f * MathF.Sin(t * 5f);
                    return (Saw(f * t) * 0.32f + Sine(f * 2f * t) * 0.18f) * Envelope(t, 0.12f, 0.75f, 1.0f);
                });
            case 8:
            {
                // A party blower: a reedy buzz rising as it unrolls.
                var rng = new Random(8);
                float phase = 0f;
                return Render(0.55f, t =>
                {
                    float f = 280f + 260f * MathF.Min(t / 0.3f, 1f);
                    phase += f / Rate;
                    return (Square(phase) * 0.22f + (rng.NextSingle() - 0.5f) * 0.1f) * Envelope(t, 0.02f, 0.4f, 0.55f);
                });
            }
            default:
                return Render(0.42f, t =>
                {
                    float local = t < 0.18f ? t : t - 0.22f;
                    if (local < 0f) return 0f;
                    return (Square(440f * t) * 0.16f + Square(554f * t) * 0.13f) * Envelope(local, 0.005f, 0.14f, 0.18f);
                });
        }
    }

    /// <summary>A running shower: soft hissing noise, made to loop.</summary>
    public static float[] ShowerLoop()
    {
        var rng = new Random(11);
        float lp = 0f, lp2 = 0f;
        float[] samples = Render(2f, t =>
        {
            float noise = rng.NextSingle() * 2f - 1f;
            lp += (noise - lp) * 0.55f;
            lp2 += (lp - lp2) * 0.06f;
            float spatter = rng.NextSingle() < 0.002f ? (rng.NextSingle() - 0.5f) * 0.8f : 0f;
            return ((lp - lp2) * 0.5f + spatter) * (0.85f + 0.15f * MathF.Sin(t * Mathf.Tau * 3f));
        });
        return Crossfade(samples, Rate / 10);
    }

    /// <summary>One drop of water: a short falling "plink".</summary>
    public static float[] Drip() => Render(0.12f, t => Sine((1400f - 5000f * t) * t) * MathF.Exp(-t * 45f) * 0.5f);

    /// <summary>A drain gurgling: low bubbles popping now and then, made to loop.</summary>
    public static float[] Gurgle()
    {
        var rng = new Random(12);
        var bubbles = new List<(float Start, float Freq, float Length)>();
        for (float s = 0f; s < 2.6f; s += 0.06f + rng.NextSingle() * 0.22f) bubbles.Add((s, 140f + rng.NextSingle() * 220f, 0.05f + rng.NextSingle() * 0.08f));
        float[] samples = Render(3f, t =>
        {
            float sum = 0f;
            foreach ((float start, float freq, float length) in bubbles)
            {
                float dt = t - start;
                if (dt < 0f || dt > length) continue;
                sum += Sine((freq + 900f * dt) * dt) * MathF.Sin(dt / length * MathF.PI);
            }

            return sum * 0.35f;
        });
        return Crossfade(samples, Rate / 5);
    }

    /// <summary>A shrink ray: a falling sci-fi warble.</summary>
    public static float[] Zap()
    {
        float phase = 0f;
        return Render(0.6f, t =>
        {
            float f = 1600f * MathF.Exp(-t * 4f) + 120f + 80f * MathF.Sin(t * 70f);
            phase += f / Rate;
            return (Square(phase) * 0.18f + Sine(phase * 0.5f) * 0.2f) * Envelope(t, 0.005f, 0.4f, 0.6f);
        });
    }

    /// <summary>A magnet switching on: a rising electric hum.</summary>
    public static float[] Magnet()
    {
        float phase = 0f;
        return Render(0.7f, t =>
        {
            float f = 80f + 160f * t;
            phase += f / Rate;
            return (Saw(phase) * 0.25f + Sine(phase * 3f) * 0.12f) * (0.7f + 0.3f * MathF.Sin(t * 60f)) * Envelope(t, 0.05f, 0.5f, 0.7f);
        });
    }

    /// <summary>Marbles spilling onto the floor: a burst of small clicks.</summary>
    public static float[] Rattle()
    {
        var rng = new Random(5);
        var clicks = new List<(float Time, float Freq)>();
        for (int i = 0; i < 22; i++) clicks.Add((rng.NextSingle() * 0.5f * rng.NextSingle(), 2200f + rng.NextSingle() * 2600f));
        return Render(0.6f, t =>
        {
            float sum = 0f;
            foreach ((float start, float freq) in clicks)
            {
                float dt = t - start;
                if (dt >= 0f && dt < 0.03f) sum += Sine(freq * dt) * MathF.Exp(-dt * 160f);
            }

            return sum * 0.35f;
        });
    }

    /// <summary>A wet "plopp": a falling bloop over a short gush of noise, for a car landing in the food.</summary>
    public static float[] Splash()
    {
        var rng = new Random(9);
        float lowpass = 0f;
        return Render(0.7f, t =>
        {
            float bloop = Sine((620f - 900f * MathF.Min(t, 0.4f)) * t) * MathF.Exp(-t * 9f) * 0.45f;
            lowpass += ((rng.NextSingle() * 2f - 1f) - lowpass) * 0.18f;
            float gush = lowpass * Envelope(t, 0.01f, 0.08f, 0.6f) * 0.9f;
            return bloop + gush;
        });
    }

    /// <summary>A soap bubble popping: a quick upward bloop with a tiny click.</summary>
    public static float[] Pop() => Render(0.18f, t =>
    {
        float bloop = Sine((380f + 5200f * t) * t) * MathF.Exp(-t * 30f) * 0.5f;
        float click = t < 0.004f ? (1f - t / 0.004f) * 0.4f : 0f;
        return bloop + click;
    });

    /// <summary>A bright rising arpeggio for picking up a gift.</summary>
    public static float[] Pickup() => Render(0.35f, t =>
    {
        float f = t < 0.08f ? 784f : t < 0.16f ? 988f : 1318.5f;
        return (Square(f * t) * 0.12f + Sine(f * 2f * t) * 0.12f) * Envelope(t, 0.005f, 0.2f, 0.35f);
    });

    public static float[] Ding() => Render(0.6f, t =>
        (Sine(1318.5f * t) * 0.35f + Sine(1975.5f * t) * 0.15f) * MathF.Exp(-t * 6f));

    /// <summary>Victory fanfare: a quick major arpeggio and a held chord.</summary>
    public static float[] Fanfare() => Render(1.3f, t =>
    {
        float[] notes = [523.25f, 659.25f, 783.99f, 1046.5f];
        int i = Math.Min((int)(t / 0.11f), 3);
        float local = t - i * 0.11f;
        float tone = Square(notes[i] * t) * 0.22f + (i == 3 ? Square(notes[1] * t) * 0.1f + Square(notes[2] * t) * 0.1f : 0f);
        return tone * (i < 3 ? Envelope(local, 0.004f, 0.09f, 0.11f) : Envelope(local, 0.004f, 0.8f, 1.3f - 0.33f));
    });

    /// <summary>A small crowd cheering: many noisy "voices" with wobbling pitch.</summary>
    public static float[] Cheer()
    {
        var rng = new Random(5);
        var voices = Enumerable.Range(0, 10).Select(_ => (f: 300f + rng.NextSingle() * 500f, rate: 3f + rng.NextSingle() * 4f, phase: 0f)).ToArray();
        float lp = 0f;
        return Render(1.6f, t =>
        {
            float sum = 0f;
            for (int v = 0; v < voices.Length; v++)
            {
                voices[v].phase += voices[v].f * (1f + 0.08f * MathF.Sin(t * voices[v].rate * Mathf.Tau)) / Rate;
                sum += Saw(voices[v].phase) * (0.5f + 0.5f * MathF.Sin(t * voices[v].rate * 2.3f + v));
            }

            float noise = rng.NextSingle() * 2f - 1f;
            lp += (sum * 0.08f + noise * 0.15f - lp) * 0.2f;
            return lp * 1.6f * Envelope(t, 0.15f, 0.6f, 1.6f);
        });
    }

    // ---------- Music ----------

    /// <summary>
    /// A cheerful 16-bar loop at 132 BPM in C major: I–V–vi–IV with bass, a seeded melody, arpeggios and drums.
    /// Notes near the end wrap around to the start, so the loop is seamless.
    /// </summary>
    public static float[] Music()
    {
        const float bpm = 132f;
        const int bars = 16;
        float beat = 60f / bpm;
        int total = (int)(bars * 4 * beat * Rate);
        var mix = new float[total];
        var rng = new Random(2026);

        int[][] chords = [[0, 4, 7], [7, 11, 14], [9, 12, 16], [5, 9, 12]]; // C, G, Am, F (semitones from C)
        int[] scale = [0, 2, 4, 7, 9, 12, 14, 16]; // C major pentatonic

        // A two-bar melody motif, reused with small changes.
        var motif = new int?[16];
        for (int i = 0; i < 16; i++) motif[i] = rng.NextSingle() < 0.3f ? null : scale[rng.Next(scale.Length)];

        for (int bar = 0; bar < bars; bar++)
        {
            int[] chord = chords[bar % 4];
            float barStart = bar * 4 * beat;

            for (int eighth = 0; eighth < 8; eighth++)
            {
                float time = barStart + eighth * beat / 2f;

                // Bass: root and octave, bouncing on eighths.
                int bassNote = chord[0] + (eighth % 2 == 1 ? 12 : 0);
                AddNote(mix, time, beat * 0.45f, Freq(bassNote - 24), Waveform.Square, 0.16f);

                // Hi-hat on every eighth, kick on 1 and 3, snare on 2 and 4.
                AddDrum(mix, time, Drum.Hat, 0.06f, rng);
                if (eighth % 4 == 0) AddDrum(mix, time, Drum.Kick, 0.5f, rng);
                if (eighth % 4 == 2) AddDrum(mix, time, Drum.Snare, 0.22f, rng);

                // Melody (from bar 4 on), varied in the second half.
                if (bar >= 4)
                {
                    int index = (bar % 2) * 8 + eighth;
                    int? note = motif[index];
                    if (bar >= 12 && rng.NextSingle() < 0.25f) note = chord[rng.Next(3)] + 12;
                    if (note is { } n) AddNote(mix, time, beat * 0.42f, Freq(n + 12), Waveform.Pulse, 0.1f);
                }
            }

            // Sparkly arpeggio on sixteenths.
            for (int s = 0; s < 16; s++)
            {
                int note = chord[s % 3] + (s % 6 >= 3 ? 12 : 0);
                AddNote(mix, barStart + s * beat / 4f, beat * 0.2f, Freq(note + 12), Waveform.Triangle, 0.045f);
            }
        }

        for (int i = 0; i < mix.Length; i++) mix[i] = MathF.Tanh(mix[i] * 1.2f) * 0.8f;
        return mix;
    }

    private enum Waveform
    {
        Square,
        Pulse,
        Triangle,
    }

    private enum Drum
    {
        Kick,
        Snare,
        Hat,
    }

    private static float Freq(int semitonesFromC4) => 261.63f * MathF.Pow(2f, semitonesFromC4 / 12f);

    private static void AddNote(float[] mix, float start, float duration, float frequency, Waveform wave, float gain)
    {
        int first = (int)(start * Rate);
        int count = (int)(duration * Rate);
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / Rate;
            float p = frequency * t;
            float v = wave switch
            {
                Waveform.Square => Square(p),
                Waveform.Pulse => (p - MathF.Floor(p)) < 0.25f ? 1f : -1f,
                _ => 1f - 4f * MathF.Abs((p - MathF.Floor(p)) - 0.5f),
            };
            mix[(first + i) % mix.Length] += v * gain * Envelope(t, 0.004f, duration * 0.7f, duration);
        }
    }

    private static void AddDrum(float[] mix, float start, Drum drum, float gain, Random rng)
    {
        int first = (int)(start * Rate);
        float duration = drum switch { Drum.Kick => 0.18f, Drum.Snare => 0.14f, _ => 0.035f };
        int count = (int)(duration * Rate);
        float phase = 0f, hp = 0f, last = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / Rate;
            float noise = rng.NextSingle() * 2f - 1f;
            float v;
            switch (drum)
            {
                case Drum.Kick:
                    phase += (45f + 100f * MathF.Exp(-t * 30f)) / Rate;
                    v = Sine(phase) * MathF.Exp(-t * 18f);
                    break;
                case Drum.Snare:
                    phase += 190f / Rate;
                    v = (noise * 0.8f + Sine(phase) * 0.4f) * MathF.Exp(-t * 25f);
                    break;
                default:
                    hp = 0.8f * (hp + noise - last);
                    last = noise;
                    v = hp * MathF.Exp(-t * 90f);
                    break;
            }

            mix[(first + i) % mix.Length] += v * gain;
        }
    }

    // ---------- Building blocks ----------

    private static float[] Render(float seconds, Func<float, float> sample)
    {
        var samples = new float[(int)(seconds * Rate)];
        for (int i = 0; i < samples.Length; i++) samples[i] = sample((float)i / Rate);
        return samples;
    }

    private static float Sine(float phase) => MathF.Sin(phase * Mathf.Tau);

    private static float Square(float phase) => (phase - MathF.Floor(phase)) < 0.5f ? 1f : -1f;

    private static float Saw(float phase) => 2f * (phase - MathF.Floor(phase)) - 1f;

    /// <summary>Attack, hold, then fade to zero at <paramref name="end"/>.</summary>
    private static float Envelope(float t, float attack, float decayStart, float end)
    {
        if (t < attack) return t / attack;
        if (t < decayStart) return 1f;
        return MathF.Max(0f, 1f - (t - decayStart) / MathF.Max(end - decayStart, 1e-4f));
    }

    /// <summary>Blends the end of a buffer into its start and drops the end, so it loops without a click.</summary>
    private static float[] Crossfade(float[] samples, int length)
    {
        for (int i = 0; i < length; i++)
        {
            float k = (float)i / length;
            samples[i] = samples[i] * k + samples[samples.Length - length + i] * (1f - k);
        }

        return samples[..^length];
    }
}
