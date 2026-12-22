using System;
using Godot;

namespace NightArtillery.Client.Audio;

/// <summary>Audio buses, volumes and one-shot helpers. UI sounds play through a node that keeps running while paused.</summary>
public static class Sfx
{
    public const string BusSfx = "Sfx", BusUi = "Ui", BusAmbient = "Ambient", BusVoice = "Voice";
    /// <summary>Sound travels this fast; far guns and explosions are heard late, which also hints how far away they are.</summary>
    public const float SpeedOfSound = 343f;

    private static Node? _uiHost;

    public static void Install(Node uiHost, Settings s)
    {
        _uiHost = uiHost;
        if (AudioServer.GetBusIndex(BusSfx) < 0)
        {
            AddBus(BusSfx);
            AddBus(BusUi);
            AddBus(BusAmbient);
            AddBus(BusVoice);
            // A touch of valley echo on the battlefield, and a limiter so a rocket salvo next door does not clip.
            AudioServer.AddBusEffect(AudioServer.GetBusIndex(BusSfx), new AudioEffectReverb
            {
                RoomSize = 0.9f, Damping = 0.6f, Spread = 1f, Wet = 0.14f, Dry = 1f, PredelayMsec = 80, Hipass = 0.15f,
            });
            AudioServer.AddBusEffect(0, new AudioEffectHardLimiter { CeilingDb = -0.5f });
        }
        ApplyVolumes(s);
    }

    private static void AddBus(string name)
    {
        int i = AudioServer.BusCount;
        AudioServer.AddBus(i);
        AudioServer.SetBusName(i, name);
        AudioServer.SetBusSend(i, "Master");
    }

    public static void ApplyVolumes(Settings s)
    {
        Set("Master", s.MasterVolume);
        Set(BusSfx, s.SfxVolume);
        Set(BusUi, s.UiVolume);
        Set(BusAmbient, s.AmbientVolume);
        Set(BusVoice, s.VoiceVolume);
    }

    private static void Set(string bus, float linear)
    {
        int i = AudioServer.GetBusIndex(bus);
        if (i < 0) return;
        AudioServer.SetBusMute(i, linear <= 0.001f);
        AudioServer.SetBusVolumeDb(i, Mathf.LinearToDb(Mathf.Max(linear, 0.001f)));
    }

    /// <summary>Non-positional interface sound.</summary>
    public static void Ui(string name, float db = 0, float pitch = 1)
    {
        if (_uiHost == null || !GodotObject.IsInstanceValid(_uiHost)) return;
        var p = new AudioStreamPlayer { Stream = SoundBank.Get(name), Bus = BusUi, VolumeDb = db, PitchScale = pitch };
        p.ProcessMode = Node.ProcessModeEnum.Always;
        _uiHost.AddChild(p);
        p.Finished += p.QueueFree;
        p.Play();
    }

    /// <summary>
    /// A sound in the world. <paramref name="unitSize"/> is how far (m) it stays at full loudness; big guns carry further.
    /// With <paramref name="delay"/> it starts later (speed of sound).
    /// </summary>
    public static AudioStreamPlayer3D At(Node parent, string name, Vector3 position, float unitSize, float db = 0, float delay = 0,
        float pitchJitter = 0.06f, float maxDistance = 5000)
    {
        var p = new AudioStreamPlayer3D
        {
            Stream = SoundBank.Get(name),
            Bus = BusSfx,
            UnitSize = unitSize,
            MaxDistance = maxDistance,
            VolumeDb = db,
            MaxDb = 6,
            AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
            PitchScale = 1 + (float)(Random.Shared.NextDouble() * 2 - 1) * pitchJitter,
            AttenuationFilterCutoffHz = 9000,
            AttenuationFilterDb = -18,
        };
        parent.AddChild(p);
        p.GlobalPosition = position;
        p.Finished += p.QueueFree;
        if (delay <= 0.01f) p.Play();
        else
        {
            var timer = parent.GetTree().CreateTimer(delay, processAlways: false);
            timer.Timeout += () => { if (GodotObject.IsInstanceValid(p) && p.IsInsideTree()) p.Play(); };
        }
        return p;
    }

    /// <summary>Plays a click on press and a soft tick on hover for any button.</summary>
    public static void Hook(BaseButton b, bool click = true)
    {
        b.MouseEntered += () => { if (!b.Disabled) Ui(SoundBank.UiHover, -8); };
        if (click) b.Pressed += () => Ui(SoundBank.UiClick, -2);
    }
}
