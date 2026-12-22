using System;
using System.Collections.Generic;
using Godot;
using static NightArtillery.Client.Audio.Synth;

namespace NightArtillery.Client.Audio;

/// <summary>Recipes for every game sound. Built once on first use and cached as Godot streams.</summary>
public static class SoundBank
{
    public const string FireMortar = "fire_mortar", FireHeavy = "fire_heavy", FireHowitzer = "fire_howitzer", Rocket = "rocket_launch", Rifle = "rifle";
    public const string BoomNear = "boom_near", BoomFar = "boom_far", BoomBig = "boom_base";
    public const string Whistle = "whistle_loop", RocketBurn = "rocket_burn_loop";
    public const string Wind = "ambient_wind_loop", Crickets = "ambient_crickets_loop";
    public const string Hammer = "hammer", Ready = "reload_ready", DryClick = "dry_click", Alarm = "incoming_alarm", HitConfirm = "hit_confirm", Splash = "water_splash", Load = "load_round";
    public const string UiClick = "ui_click", UiHover = "ui_hover", UiBuy = "ui_buy", UiDeny = "ui_deny";
    public const string Achievement = "achievement", Horn = "wave_horn", Victory = "victory", Defeat = "defeat", Step = "footstep";

    private static readonly Dictionary<string, Func<(Synth s, int loop)>> Recipes = new()
    {
        [FireMortar] = () => (Gun(1.0, 11), -1),
        [FireHeavy] = () => (Gun(1.45, 12), -1),
        [FireHowitzer] = () => (Gun(2.3, 13), -1),
        [Rocket] = () => (RocketLaunch(), -1),
        [Rifle] = () => (RifleShot(), -1),
        [BoomNear] = () => (Boom(2.8, 21, far: false), -1),
        [BoomFar] = () => (Boom(3.6, 22, far: true), -1),
        [BoomBig] = () => (BaseBlast(), -1),
        [Whistle] = WhistleLoop,
        [RocketBurn] = BurnLoop,
        [Wind] = WindLoop,
        [Crickets] = CricketLoop,
        [Hammer] = () => (HammerTap(), -1),
        [Ready] = () => (ReadyClack(), -1),
        [Splash] = () => (WaterSplash(), -1),
        [Load] = () => (LoadClank(), -1),
        [DryClick] = () => (Click(0.12, 3200, 0.018, 41), -1),
        [Alarm] = () => (AlarmBeep(), -1),
        [HitConfirm] = () => (Ding(), -1),
        [UiClick] = () => (Click(0.09, 1700, 0.012, 51), -1),
        [UiHover] = () => (Click(0.05, 2600, 0.006, 52).Normalize(0.35), -1),
        [UiBuy] = () => (Coin(), -1),
        [UiDeny] = () => (Deny(), -1),
        [Achievement] = () => (Brass(0.11, 91, 784, 988, 1175, 1568), -1),
        [Victory] = () => (Brass(0.22, 92, 392, 523, 659, 784), -1),
        [Defeat] = () => (Brass(0.34, 93, 392, 330, 262, 196), -1),
        [Horn] = () => (Brass(0.45, 94, 147, 196), -1),
        [Step] = () => (Footstep(), -1),
    };

    private static readonly Dictionary<string, AudioStreamWav> Cache = new();

    public static IEnumerable<string> Names => Recipes.Keys;

    public static AudioStreamWav Get(string name)
    {
        if (Cache.TryGetValue(name, out var s)) return s;
        var (synth, loop) = Recipes[name]();
        s = ToStream(synth, loop);
        Cache[name] = s;
        return s;
    }

    private static AudioStreamWav ToStream(Synth s, int loopEnd)
    {
        int n = loopEnd > 0 ? loopEnd : s.Length;
        var bytes = new byte[n * 2];
        for (int i = 0; i < n; i++)
        {
            short v = (short)Math.Clamp(s.Data[i] * 32767f, -32768f, 32767f);
            bytes[2 * i] = (byte)(v & 0xff);
            bytes[2 * i + 1] = (byte)((v >> 8) & 0xff);
        }
        var w = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = Synth.Rate,
            Stereo = false,
            Data = bytes,
        };
        if (loopEnd > 0)
        {
            w.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            w.LoopBegin = 0;
            w.LoopEnd = n;
        }
        return w;
    }

    // ---------------------------------------------------------------- weapons

    /// <summary>Gun report. size 1 = 82 mm mortar "thoomp", bigger = deeper, longer, with a sharper crack.</summary>
    private static Synth Gun(double size, int seed)
    {
        var s = new Synth(0.9 + size * 0.7, seed);
        // pressure wave crack
        s.Noise(0.2 * Math.Pow(size, 1.4), Decay(0.006 + 0.002 * size), lowCut: Const(1000), highCut: Const(7000));
        // body: noise burst with a falling cutoff
        s.Noise(1.0, Decay(0.07 * size, 0.002), highCut: Sweep(3500 / size, 260 / size, 0.05 * size), poles: 2);
        // the hollow "thoomp" of the tube
        s.Tone(1.1, Sweep(150 / Math.Sqrt(size), 48 / Math.Sqrt(size), 0.06 * size), Decay(0.11 * size, 0.003));
        // rolling tail off the hills
        s.Noise(0.35 * size, t => Decay(0.45 * size, 0.05)(t), highCut: Const(220), poles: 2, start: 0.04);
        if (size > 2) s.Crackle(0.25, 0.05, 0.5, 30, Decay(0.25), brightness: 2500);
        return s.Saturate(1.6).Normalize().Fades();
    }

    /// <summary>A rifle: a dry crack and a short echo.</summary>
    private static Synth RifleShot()
    {
        var s = new Synth(0.7, 15);
        s.Noise(1.0, Decay(0.012), lowCut: Const(700), highCut: Const(9000));
        s.Noise(0.7, Decay(0.045, 0.001), highCut: Sweep(4200, 700, 0.03), poles: 2);
        s.Tone(0.4, Sweep(220, 90, 0.02), Decay(0.03, 0.001));
        s.Noise(0.16, Decay(0.18, 0.03), highCut: Const(900), start: 0.05);
        return s.Saturate(1.5).Normalize().Fades();
    }

    /// <summary>One rocket leaving the rail: hiss rising to a roar, then the motor fading downrange.</summary>
    private static Synth RocketLaunch()
    {
        var s = new Synth(1.6, 14);
        s.Noise(0.5, Decay(0.008), lowCut: Const(1500), highCut: Const(8000));
        s.Noise(1.0, t => t < 0.06 ? t / 0.06 : Math.Exp(-(t - 0.06) / 0.35), lowCut: Const(180), highCut: Sweep(3200, 800, 0.4), poles: 3);
        s.Crackle(0.25, 0.0, 0.9, 120, Decay(0.4), brightness: 1500);
        s.Tone(0.5, Sweep(120, 55, 0.1), Decay(0.12, 0.004));
        return s.Saturate(1.4).Normalize().Fades();
    }

    // ---------------------------------------------------------------- explosions

    private static Synth Boom(double seconds, int seed, bool far)
    {
        var s = new Synth(seconds, seed);
        if (!far)
        {
            s.Noise(0.9, Decay(0.01), lowCut: Const(900), highCut: Const(10000));
            s.Noise(1.2, Decay(0.32, 0.002), highCut: Sweep(3000, 180, 0.25), poles: 2);
            s.Tone(1.0, Sweep(75, 30, 0.25), Decay(0.35, 0.004));
            s.Noise(0.5, Decay(1.1, 0.08), highCut: Const(140), poles: 2);
            // stones and dirt coming back down
            s.Crackle(0.3, 0.25, 1.6, 45, Decay(0.7), brightness: 2600);
            return s.Saturate(1.8).Normalize().Fades(0.001, 0.2);
        }
        // Far away only the low end survives: soft attack, long rumble rolling around the valley
        s.Noise(1.0, Decay(0.55, 0.03), highCut: Const(420), poles: 2);
        s.Tone(0.8, Sweep(55, 28, 0.4), Decay(0.6, 0.03));
        s.Noise(0.6, t => Decay(1.4, 0.3)(t), highCut: Const(110), poles: 3, start: 0.12);
        return s.Lowpass(700).Saturate(1.3).Normalize(0.9).Fades(0.002, 0.3);
    }

    /// <summary>Castle going up: a heavy blast, a second ammo cook-off and masonry collapsing.</summary>
    private static Synth BaseBlast()
    {
        var s = new Synth(5.0, 31);
        s.Noise(1.0, Decay(0.012), lowCut: Const(700), highCut: Const(9000));
        s.Noise(1.3, Decay(0.6, 0.003), highCut: Sweep(2500, 120, 0.4), poles: 2);
        s.Tone(1.2, Sweep(60, 24, 0.5), Decay(0.7, 0.005));
        s.Noise(0.9, Decay(0.35, 0.002), highCut: Sweep(2000, 200, 0.2), poles: 2, start: 0.55);
        s.Noise(0.6, Decay(2.0, 0.2), highCut: Const(160), poles: 2, start: 0.1);
        s.Crackle(0.45, 0.4, 3.5, 60, Decay(1.4), brightness: 1600);
        return s.Saturate(2.0).Normalize().Fades(0.001, 0.4);
    }

    /// <summary>A bucket of water thrown on a fire: a slap, then steam.</summary>
    private static Synth WaterSplash()
    {
        var s = new Synth(0.9, 33);
        s.Noise(1.0, Decay(0.08, 0.004), highCut: Sweep(2600, 500, 0.1), poles: 2);
        s.Noise(0.4, Decay(0.3, 0.06), lowCut: Const(2500), highCut: Const(8000));
        return s.Normalize(0.8).Fades();
    }

    /// <summary>A shell sliding home: steel on steel with a short ring.</summary>
    private static Synth LoadClank()
    {
        var s = new Synth(0.5, 34);
        s.Noise(0.8, Decay(0.02, 0.001), lowCut: Const(600), highCut: Const(5000));
        s.Tone(0.5, Const(410), Decay(0.1, 0.001));
        s.Tone(0.35, Const(1130), Decay(0.07, 0.001));
        s.Tone(0.9, Sweep(160, 70, 0.04), Decay(0.06, 0.002));
        return s.Saturate(1.4).Normalize(0.9).Fades();
    }

    // ---------------------------------------------------------------- loops

    /// <summary>Falling-shell whistle. Played as a loop whose pitch the game slides down as the shell drops.</summary>
    private static (Synth, int) WhistleLoop()
    {
        const double f = 900, len = 1.0, fade = 0.1;
        var s = new Synth(len + fade, 61);
        s.Tone(0.7, t => f * (1 + 0.012 * Math.Sin(2 * Math.PI * 7 * t)), Const(1));
        s.Tone(0.15, t => 2 * f * (1 + 0.012 * Math.Sin(2 * Math.PI * 7 * t)), Const(1));
        s.Noise(0.45, Const(1), lowCut: Const(f * 0.7), highCut: Const(f * 1.5), poles: 2);
        s.Noise(0.08, Const(1), lowCut: Const(2000), highCut: Const(4000), poles: 2);
        s.Normalize(0.8);
        return (s, s.MakeLoop(fade));
    }

    private static (Synth, int) BurnLoop()
    {
        var s = new Synth(1.3, 62);
        s.Noise(1.0, Const(1), lowCut: Const(200), highCut: Const(2200), poles: 2);
        s.Crackle(0.5, 0, 1.3, 140, Const(1), brightness: 1800);
        s.Normalize(0.8);
        return (s, s.MakeLoop(0.3));
    }

    /// <summary>Night wind over the hills: slow gusts in a 12 s seamless loop.</summary>
    private static (Synth, int) WindLoop()
    {
        const double len = 12, fade = 2;
        var s = new Synth(len + fade, 71);
        Func<double, double> gust = t => 0.55 + 0.25 * Math.Sin(2 * Math.PI * t / 12) + 0.15 * Math.Sin(2 * Math.PI * t * 3 / 12 + 1) + 0.08 * Math.Sin(2 * Math.PI * t * 7 / 12 + 2);
        s.Noise(1.0, gust, highCut: t => 260 + 220 * gust(t), poles: 2);
        s.Noise(0.12, t => Math.Pow(gust(t), 3), lowCut: Const(500), highCut: t => 800 + 500 * gust(t), poles: 2);
        s.Normalize(0.7);
        return (s, s.MakeLoop(fade));
    }

    /// <summary>Two crickets chirping at different rates and distances.</summary>
    private static (Synth, int) CricketLoop()
    {
        const double len = 8, fade = 0.5;
        var s = new Synth(len + fade, 72);
        void Cricket(double pitch, double gain, double every)
        {
            for (double t = s.NextDouble() * every; t < len + fade - 0.2; t += every * (0.85 + 0.3 * s.NextDouble()))
                for (int p = 0; p < 3; p++)
                    s.Tone(gain, Const(pitch), u => Math.Sin(Math.PI * Math.Min(1, u / 0.016)), start: t + p * 0.045, length: 0.016);
        }
        Cricket(4600, 0.6, 0.9);
        Cricket(4150, 0.3, 1.25);
        s.Normalize(0.5);
        return (s, s.MakeLoop(fade));
    }

    // ---------------------------------------------------------------- small cues

    private static Synth HammerTap()
    {
        var s = new Synth(0.25, 81);
        s.Noise(0.6, Decay(0.003), lowCut: Const(1500), highCut: Const(9000));
        s.Tone(0.6, Const(1150), Decay(0.035));
        s.Tone(0.35, Const(2750), Decay(0.02));
        s.Tone(0.4, Const(180), Decay(0.03));
        return s.Normalize(0.9).Fades();
    }

    /// <summary>Breech/round seated: two metallic clacks.</summary>
    private static Synth ReadyClack()
    {
        var s = new Synth(0.3, 82);
        for (int k = 0; k < 2; k++)
        {
            double t0 = k * 0.075;
            s.Noise(0.5, Decay(0.004), lowCut: Const(800), highCut: Const(7000), start: t0);
            s.Tone(0.45, Const(k == 0 ? 880 : 1320), Decay(0.03), start: t0);
            s.Tone(0.25, Const(k == 0 ? 2210 : 2960), Decay(0.015), start: t0);
        }
        return s.Normalize(0.8).Fades();
    }

    private static Synth Click(double seconds, double freq, double tau, int seed)
    {
        var s = new Synth(seconds, seed);
        s.Noise(0.6, Decay(0.002), lowCut: Const(1200), highCut: Const(9000));
        s.Tone(0.7, Const(freq), Decay(tau));
        return s.Normalize(0.8).Fades();
    }

    /// <summary>Incoming warning: two falling tones, like a field radio alert.</summary>
    private static Synth AlarmBeep()
    {
        var s = new Synth(0.5, 83);
        Func<double, double> env = t => Math.Min(1, t / 0.01) * Math.Min(1, Math.Max(0, 0.16 - t) / 0.02);
        s.Tone(0.6, Const(988), env, start: 0, length: 0.17, harmonics: 0.5);
        s.Tone(0.6, Const(740), env, start: 0.2, length: 0.17, harmonics: 0.5);
        return s.Lowpass(4000).Normalize(0.8).Fades();
    }

    private static Synth Ding()
    {
        var s = new Synth(0.7, 84);
        s.Tone(0.6, Const(1568), Decay(0.25, 0.002));
        s.Tone(0.35, Const(2349), Decay(0.18, 0.002));
        s.Tone(0.2, Const(3136), Decay(0.1, 0.002));
        return s.Normalize(0.8).Fades();
    }

    private static Synth Coin()
    {
        var s = new Synth(0.5, 85);
        s.Tone(0.5, Const(1319), Decay(0.08, 0.002), start: 0, length: 0.09);
        s.Tone(0.5, Const(1976), Decay(0.25, 0.002), start: 0.07);
        s.Tone(0.2, Const(3951), Decay(0.12, 0.002), start: 0.07);
        return s.Normalize(0.8).Fades();
    }

    /// <summary>Bugle-like notes one after another; the last one is held.</summary>
    private static Synth Brass(double step, int seed, params double[] notes)
    {
        var s = new Synth(step * (notes.Length + 2), seed);
        for (int i = 0; i < notes.Length; i++)
            s.Tone(0.5, Const(notes[i]), Decay(i == notes.Length - 1 ? step * 1.2 : step * 0.6, 0.02), start: i * step, harmonics: 0.6);
        return s.Lowpass(3500).Normalize(0.7).Fades(0.005, 0.1);
    }

    /// <summary>A boot on gravel.</summary>
    private static Synth Footstep()
    {
        var s = new Synth(0.16, 95);
        s.Noise(0.8, Decay(0.025, 0.004), highCut: Const(900), poles: 2);
        s.Crackle(0.5, 0, 0.1, 160, Decay(0.04), brightness: 2500);
        return s.Normalize(0.6).Fades();
    }

    private static Synth Deny()
    {
        var s = new Synth(0.22, 86);
        s.Tone(0.7, Const(150), t => Math.Min(1, t / 0.005) * Math.Exp(-t / 0.09), harmonics: 0.8);
        return s.Lowpass(2500).Normalize(0.7).Fades();
    }

    /// <summary>Dev: writes every sound as a WAV file so it can be listened to outside the game.</summary>
    public static void Export(string dir)
    {
        DirAccess.MakeDirRecursiveAbsolute(dir);
        foreach (var name in Names)
        {
            var err = Get(name).SaveToWav($"{dir}/{name}.wav");
            GD.Print(err == Error.Ok ? $"Saved {dir}/{name}.wav" : $"Failed {name}: {err}");
        }
    }
}
