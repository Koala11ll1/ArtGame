using System;

namespace NightArtillery.Client.Audio;

/// <summary>
/// Tiny offline synthesizer: every sound in the game is built from noise, sines, filters and envelopes
/// at startup, so there are no audio files to ship. Mono float buffers at <see cref="Rate"/>.
/// </summary>
public sealed class Synth
{
    public const int Rate = 44100;
    public readonly float[] Data;
    private readonly Random _rng;

    public Synth(double seconds, int seed)
    {
        Data = new float[(int)(seconds * Rate)];
        _rng = new Random(seed);
    }

    public int Length => Data.Length;
    public double Seconds => (double)Data.Length / Rate;
    public static double TimeOf(int i) => (double)i / Rate;
    public float NextNoise() => (float)(_rng.NextDouble() * 2 - 1);
    public double NextDouble() => _rng.NextDouble();

    /// <summary>White noise through a one-pole lowpass whose cutoff (Hz) can follow time, then shaped by an envelope.</summary>
    public Synth Noise(double gain, Func<double, double> envelope, Func<double, double>? lowCut = null, Func<double, double>? highCut = null,
        double start = 0, double length = double.MaxValue, int poles = 1)
    {
        int from = (int)(start * Rate), to = (int)Math.Min(Data.Length, (start + Math.Min(length, 1e6)) * Rate);
        var lp = new double[poles];
        var hp = new double[poles];
        for (int i = from; i < to; i++)
        {
            double t = TimeOf(i - from);
            double x = NextNoise();
            if (highCut != null)
            {
                double a = Coef(highCut(t));
                for (int p = 0; p < poles; p++) { lp[p] += a * (x - lp[p]); x = lp[p]; }
            }
            if (lowCut != null)
            {
                double a = Coef(lowCut(t));
                for (int p = 0; p < poles; p++) { hp[p] += a * (x - hp[p]); x -= hp[p]; }
            }
            Data[i] += (float)(x * gain * envelope(t));
        }
        return this;
    }

    /// <summary>A sine whose frequency (Hz) follows time; <paramref name="harmonics"/> adds odd overtones for a harder tone.</summary>
    public Synth Tone(double gain, Func<double, double> freq, Func<double, double> envelope, double start = 0, double length = double.MaxValue,
        double harmonics = 0, double phase0 = 0)
    {
        int from = (int)(start * Rate), to = (int)Math.Min(Data.Length, (start + Math.Min(length, 1e6)) * Rate);
        double ph = phase0;
        for (int i = from; i < to; i++)
        {
            double t = TimeOf(i - from);
            ph += 2 * Math.PI * freq(t) / Rate;
            double s = Math.Sin(ph);
            if (harmonics > 0) s += harmonics * (Math.Sin(3 * ph) / 3 + Math.Sin(5 * ph) / 5 * 0.6);
            Data[i] += (float)(s * gain * envelope(t));
        }
        return this;
    }

    /// <summary>Sparse random clicks: debris, crackle, gravel.</summary>
    public Synth Crackle(double gain, double start, double length, double perSecond, Func<double, double> envelope, double brightness = 3000)
    {
        int n = (int)(perSecond * length);
        for (int k = 0; k < n; k++)
        {
            double t = start + NextDouble() * length;
            double amp = gain * (0.3 + 0.7 * NextDouble()) * envelope(t - start);
            Noise(amp, u => Math.Exp(-u / 0.004), lowCut: _ => brightness * 0.5, highCut: _ => brightness * 2, start: t, length: 0.03);
        }
        return this;
    }

    public Synth Lowpass(double hz, int poles = 1)
    {
        double a = Coef(hz);
        for (int p = 0; p < poles; p++)
        {
            double y = 0;
            for (int i = 0; i < Data.Length; i++) { y += a * (Data[i] - y); Data[i] = (float)y; }
        }
        return this;
    }

    /// <summary>Soft saturation, gives booms their weight without hard clipping.</summary>
    public Synth Saturate(double drive)
    {
        for (int i = 0; i < Data.Length; i++) Data[i] = (float)Math.Tanh(Data[i] * drive);
        return this;
    }

    public Synth Normalize(double peak = 0.95)
    {
        float max = 1e-6f;
        foreach (var v in Data) max = Math.Max(max, Math.Abs(v));
        float k = (float)(peak / max);
        for (int i = 0; i < Data.Length; i++) Data[i] *= k;
        return this;
    }

    /// <summary>Short fade at both ends so no sample starts or stops with a click.</summary>
    public Synth Fades(double inSec = 0.001, double outSec = 0.02)
    {
        int a = Math.Min(Data.Length, (int)(inSec * Rate)), b = Math.Min(Data.Length, (int)(outSec * Rate));
        for (int i = 0; i < a; i++) Data[i] *= (float)i / a;
        for (int i = 0; i < b; i++) Data[Data.Length - 1 - i] *= (float)i / b;
        return this;
    }

    /// <summary>Makes the buffer loop seamlessly by crossfading its tail into its head; returns the loop length in samples.</summary>
    public int MakeLoop(double crossfadeSec)
    {
        int f = (int)(crossfadeSec * Rate);
        int loop = Data.Length - f;
        for (int i = 0; i < f; i++)
        {
            double w = (double)i / f;
            Data[i] = (float)(Data[i] * w + Data[loop + i] * (1 - w));
        }
        return loop;
    }

    public static double Coef(double hz) => 1 - Math.Exp(-2 * Math.PI * Math.Clamp(hz, 1, Rate * 0.45) / Rate);

    // Envelope helpers
    public static Func<double, double> Decay(double tau, double attack = 0.001) =>
        t => (t < attack ? t / attack : 1) * Math.Exp(-Math.Max(0, t - attack) / tau);
    public static Func<double, double> Sweep(double from, double to, double tau) => t => to + (from - to) * Math.Exp(-t / tau);
    public static Func<double, double> Const(double v) => _ => v;
}
